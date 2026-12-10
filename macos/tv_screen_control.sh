#!/bin/bash
# macOS LG OLED 屏幕与电源控制脚本（单进程单 WebSocket 会话复用，~140-160ms）
# 用法：
#   tv_screen_control.sh screen [--no-lock]   # 短按：关屏(+锁屏) <-> 亮屏(+唤醒显示信号)，待机时自动 WOL 开机
#   tv_screen_control.sh power  [--no-lock]   # 长按：真待机关机(触发 OLED 像素清理)(+锁屏) <-> WOL 开机
#   tv_screen_control.sh status               # 只读探测电视实时电源与面板状态
set -u

export PATH="/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin"

LGTV="${LGTV_BIN:-$HOME/.local/bin/lgtv}"

# 自动定位安装 lgtvremote-cli 的 Python 解释器（兼容 pipx / venv / 系统 Python）
resolve_lgtv_python() {
  local pipx_py="$HOME/Library/Application Support/pipx/venvs/lgtvremote-cli/bin/python"
  if [ -x "$pipx_py" ]; then
    printf '%s\n' "$pipx_py"
    return 0
  fi
  if [ -f "$LGTV" ]; then
    local line1 line2 candidate
    line1="$(sed -n '1p' "$LGTV" 2>/dev/null || true)"
    case "$line1" in
      '#!'*python*)
        candidate="${line1#\#!}"
        candidate="${candidate# }"
        if [ -x "$candidate" ]; then
          printf '%s\n' "$candidate"
          return 0
        fi
        ;;
    esac
    line2="$(sed -n '2p' "$LGTV" 2>/dev/null || true)"
    if [[ "$line2" == *"exec'"*'"'*'"'* ]]; then
      candidate="${line2#*\"}"
      candidate="${candidate%%\"*}"
      if [ -x "$candidate" ]; then
        printf '%s\n' "$candidate"
        return 0
      fi
    fi
  fi
  return 1
}

LGTV_PY="$(resolve_lgtv_python || true)"
if [ -z "$LGTV_PY" ]; then
  echo "[ERROR] Cannot locate Python runtime for lgtvremote-cli (expected $LGTV)" >&2
  exit 1
fi

exec "$LGTV_PY" - "$@" << 'PYEOF'
import ctypes
import fcntl
import json
import os
import subprocess
import sys
import time
from pathlib import Path

t_start = time.monotonic()

LOG_DIR = Path.home() / "Library" / "Logs" / "CleverSwitch"
LOG_FILE = LOG_DIR / "tv_screen_control.log"
LOCK_FILE = LOG_DIR / ".tv_screen_control.lock"
MAX_LOG_BYTES = 524288
CONNECT_TIMEOUT_SEC = 1.0
REG_TIMEOUT_SEC = 3.0

LOG_DIR.mkdir(parents=True, exist_ok=True)


def log_msg(msg: str) -> None:
    ts = time.strftime("%Y-%m-%d %H:%M:%S")
    elapsed_ms = int((time.monotonic() - t_start) * 1000)
    try:
        with open(LOG_FILE, "a", encoding="utf-8") as f:
            f.write(f"{ts} ({elapsed_ms}ms) {msg}\n")
    except OSError:
        pass


def rotate_log_if_needed() -> None:
    try:
        if LOG_FILE.exists() and LOG_FILE.stat().st_size > MAX_LOG_BYTES:
            lines = LOG_FILE.read_text(encoding="utf-8", errors="replace").splitlines()
            LOG_FILE.write_text("\n".join(lines[-200:]) + "\n", encoding="utf-8")
    except OSError:
        pass


def lock_macos_screen() -> tuple[bool, str]:
    try:
        lib = ctypes.CDLL("/System/Library/PrivateFrameworks/login.framework/Versions/Current/login")
        lib.SACLockScreenImmediate()
        return True, ""
    except Exception as e:
        return False, str(e)


def wake_macos_display() -> None:
    try:
        subprocess.Popen(
            ["/usr/bin/caffeinate", "-u", "-t", "2"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            start_new_session=True,
        )
    except OSError:
        pass


def send_wol_bursts(lgtv_mod, device: dict, ip: str) -> tuple[bool, str]:
    macs = []
    for k in ("mac", "wifi_mac"):
        v = device.get(k)
        if v and v not in macs:
            macs.append(v)
    if not macs:
        return False, "no MAC address stored in devices.json (run 'lgtv enrich')"
    any_ok = False
    for burst in range(2):
        for mac in macs:
            try:
                if lgtv_mod._send_wol(mac, ip):
                    any_ok = True
            except Exception:
                pass
        if burst == 0:
            time.sleep(0.2)
    return any_ok, f"WOL sent to {','.join(macs)} (ip={ip})"


def parse_args(argv: list[str]) -> tuple[str, bool]:
    mode = "screen"
    no_lock = False
    for arg in argv:
        if arg in ("--no-lock", "-NoLock"):
            no_lock = True
        elif not arg.startswith("-"):
            mode = arg.strip().lower()
    return mode, no_lock


def query_power_state(lgtv_mod, ip: str, client_key: str, cfg: dict):
    """Open one WebSocket session and query getPowerState. Returns (ws_or_None, power, state, raw)."""
    try:
        ws, _ = lgtv_mod._ws_connect(
            ip,
            client_key,
            timeout=REG_TIMEOUT_SEC,
            cfg=cfg,
            socket_timeout=CONNECT_TIMEOUT_SEC,
        )
    except (ConnectionError, OSError, TimeoutError) as e:
        return None, "off", "", str(e)

    try:
        resp = lgtv_mod._send_request(ws, "ssap://com.webos.service.tvpower/power/getPowerState")
    except Exception as e:
        try:
            ws.close()
        except Exception:
            pass
        return None, "off", "", str(e)

    state_raw = (resp or {}).get("state", "")
    state = state_raw.strip().lower()
    if state in ("standby", "active standby", "suspend") or (
        ("standby" in state or "suspend" in state or "off" in state) and state != "screen off"
    ):
        power = "standby"
    elif resp is None:
        power = "off"
    else:
        power = "on"
    return ws, power, state, json.dumps(resp or {}, ensure_ascii=False)


def turn_off_screen_on_ws(lgtv_mod, ws, ip: str, cfg: dict) -> tuple[bool, str]:
    resp = lgtv_mod._send_request(ws, "ssap://com.webos.service.tvpower/power/turnOffScreen")
    if resp and resp.get("returnValue"):
        return True, "turnOffScreen ok"
    # Fallback for older webOS firmware
    try:
        resp2 = lgtv_mod._send_request(
            ws,
            "ssap://settings/setSystemSettings",
            {"category": "picture", "settings": {"energySaving": "screen_off"}},
        )
        if resp2 and resp2.get("returnValue"):
            return True, "energySaving=screen_off ok"
    except Exception:
        pass
    return False, f"turnOffScreen rejected: {resp}"


def main() -> int:
    mode, no_lock = parse_args(sys.argv[1:])
    lock_enabled = (not no_lock) and (os.environ.get("LOCK_ON_SCREEN_OFF", "1") != "0")

    try:
        import lgtvremote_cli as lgtv_mod
    except Exception as e:
        log_msg(f"[ERROR] import lgtvremote_cli failed: {e}")
        print(f"[ERROR] import lgtvremote_cli failed: {e}", file=sys.stderr)
        return 1

    cfg = lgtv_mod._load_config()
    ip = lgtv_mod._get_device_ip(cfg, None)
    if not ip:
        msg = "No default TV configured in ~/.config/lgtvremote/devices.json"
        log_msg(f"[ERROR] {msg}")
        print(msg, file=sys.stderr)
        return 1

    device = cfg.get("devices", {}).get(ip, {})
    client_key = device.get("client_key")

    if mode == "status":
        ws, power, state, raw = query_power_state(lgtv_mod, ip, client_key, cfg)
        if ws is not None:
            try:
                ws.close()
            except Exception:
                pass
        elapsed_ms = int((time.monotonic() - t_start) * 1000)
        print(f"power={power} state={state} elapsed={elapsed_ms}ms raw={raw}")
        return 0

    if mode not in ("screen", "power"):
        log_msg(f"[ERROR] unknown mode: {mode}")
        return 2

    rotate_log_if_needed()

    # POSIX 非阻塞文件锁：防连按并发，进程退出由内核自动释放，永不残留死锁
    lock_fd = open(LOCK_FILE, "w", encoding="utf-8")
    try:
        fcntl.flock(lock_fd.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError:
        log_msg(f"[SKIP] mode={mode} reason=busy")
        lock_fd.close()
        return 0

    ws = None
    try:
        ws, power, state, raw = query_power_state(lgtv_mod, ip, client_key, cfg)
        tag = f"({power}/{state})"

        if mode == "screen":
            if power != "on":
                ok, detail = send_wol_bursts(lgtv_mod, device, ip)
                wake_macos_display()
                if ok:
                    log_msg(f"[OK] mode=screen status={tag} -> WOL + wake display: {detail}")
                    return 0
                log_msg(f"[ERROR] mode=screen status={tag} -> WOL failed: {detail}")
                return 1

            if state in ("active", "screen saver"):
                ok, detail = turn_off_screen_on_ws(lgtv_mod, ws, ip, cfg)
                if ok:
                    if lock_enabled:
                        l_ok, l_err = lock_macos_screen()
                        if l_ok:
                            log_msg(f"[OK] mode=screen status={tag} -> screen-off + macOS lock: {detail}")
                        else:
                            log_msg(f"[WARN] mode=screen status={tag} -> screen-off ok, macOS lock failed: {l_err}")
                    else:
                        log_msg(f"[OK] mode=screen status={tag} -> screen-off (no lock): {detail}")
                    return 0
                log_msg(f"[ERROR] mode=screen status={tag} -> {detail}")
                return 1
            else:
                resp = lgtv_mod._send_request(ws, "ssap://com.webos.service.tvpower/power/turnOnScreen")
                wake_macos_display()
                if resp is None or resp.get("returnValue", True):
                    log_msg(f"[OK] mode=screen status={tag} -> screen-on + wake display")
                    return 0
                log_msg(f"[ERROR] mode=screen status={tag} -> screen-on failed: {resp}")
                return 1

        else:  # mode == "power"
            if power == "on":
                lgtv_mod._send_button(ws, "ssap://system/turnOff")
                if lock_enabled:
                    l_ok, l_err = lock_macos_screen()
                    if l_ok:
                        log_msg(f"[OK] mode=power status={tag} -> power-off + macOS lock")
                    else:
                        log_msg(f"[WARN] mode=power status={tag} -> power-off ok, macOS lock failed: {l_err}")
                else:
                    log_msg(f"[OK] mode=power status={tag} -> power-off (no lock)")
                return 0
            else:
                ok, detail = send_wol_bursts(lgtv_mod, device, ip)
                wake_macos_display()
                if ok:
                    log_msg(f"[OK] mode=power status={tag} -> WOL + wake display: {detail}")
                    return 0
                log_msg(f"[ERROR] mode=power status={tag} -> WOL failed: {detail}")
                return 1
    except Exception as e:
        log_msg(f"[ERROR] mode={mode} exception: {e}")
        return 1
    finally:
        if ws is not None:
            try:
                ws.close()
            except Exception:
                pass
        try:
            fcntl.flock(lock_fd.fileno(), fcntl.LOCK_UN)
            lock_fd.close()
        except OSError:
            pass


if __name__ == "__main__":
    sys.exit(main())
PYEOF
