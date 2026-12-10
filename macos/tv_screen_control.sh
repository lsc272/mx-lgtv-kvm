#!/bin/bash
set -u

export PATH="/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin"

LGTV="${LGTV_BIN:-$HOME/.local/bin/lgtv}"
LOG_DIR="$HOME/Library/Logs/CleverSwitch"
LOG_FILE="$LOG_DIR/tv_screen_control.log"
LOCK_DIR="$LOG_DIR/.tv_screen_control.lock"

# 设为 0 可关闭“关屏/关机同时锁屏”，仅控制电视（适合后台挂机运行 GUI / 截屏类自动化任务）
LOCK_ON_SCREEN_OFF="${LOCK_ON_SCREEN_OFF:-1}"

mkdir -p "$LOG_DIR"

log_msg() {
  local ts
  ts="$(date '+%Y-%m-%d %H:%M:%S')"
  printf '%s %s\n' "$ts" "$*" >> "$LOG_FILE"
}

rotate_log_if_needed() {
  if [ -f "$LOG_FILE" ]; then
    local size
    size="$(stat -f%z "$LOG_FILE" 2>/dev/null || echo 0)"
    if [ "$size" -gt 524288 ]; then
      tail -n 200 "$LOG_FILE" > "${LOG_FILE}.tmp" 2>/dev/null && mv "${LOG_FILE}.tmp" "$LOG_FILE"
    fi
  fi
}

lock_macos_screen() {
  /usr/bin/python3 -c 'import ctypes; ctypes.CDLL("/System/Library/PrivateFrameworks/login.framework/Versions/Current/login").SACLockScreenImmediate()'
}

MODE="${1:-screen}"

if [ ! -x "$LGTV" ]; then
  log_msg "[ERROR] lgtv not found: $LGTV"
  exit 1
fi

rotate_log_if_needed

# 轻量原子锁，防止连按并发触发冲突
LOCK_ACQUIRED=0
cleanup() {
  if [ "$LOCK_ACQUIRED" -eq 1 ]; then
    rmdir "$LOCK_DIR" 2>/dev/null || true
  fi
}
trap cleanup EXIT

if ! mkdir "$LOCK_DIR" 2>/dev/null; then
  lock_mtime="$(stat -f%m "$LOCK_DIR" 2>/dev/null || echo 0)"
  now_ts="$(date +%s)"
  if [ "$lock_mtime" -gt 0 ] && [ $((now_ts - lock_mtime)) -gt 15 ]; then
    rmdir "$LOCK_DIR" 2>/dev/null || true
    mkdir "$LOCK_DIR" 2>/dev/null || exit 0
  else
    log_msg "[SKIP] mode=$MODE reason=busy"
    exit 0
  fi
fi
LOCK_ACQUIRED=1

# 查询 LG OLED 电视真实电源与面板状态（区分 Active / Screen Off / Standby / Off）
# 可避免 LG Quick Start+ 待机状态下 WebSocket 仍在线导致 lgtv power 误判
STATUS_JSON="$("$LGTV" power-status 2>/dev/null || true)"
PARSED="$(/usr/bin/python3 -c '
import json, sys
raw = sys.stdin.read().strip()
try:
    d = json.loads(raw)
    print(d.get("power", "off").lower(), "|", d.get("state", "").strip().lower())
except Exception:
    print("off |")
' <<< "$STATUS_JSON")"

POWER="${PARSED%% |*}"
STATE="${PARSED#*| }"

case "$MODE" in
  screen)
    # 短按：关屏(+锁屏) <-> 亮屏（若电视已待机/关机则直接 WOL 开机）
    if [ "$POWER" != "on" ]; then
      if out="$("$LGTV" on 2>&1)"; then
        log_msg "[OK] mode=screen status=($POWER/$STATE) -> lgtv on: ${out//$'\n'/ }"
      else
        log_msg "[ERROR] mode=screen status=($POWER/$STATE) -> lgtv on failed: ${out//$'\n'/ }"
        exit 1
      fi
    elif [ "$STATE" = "active" ]; then
      if out="$("$LGTV" screen-off 2>&1)"; then
        if [ "$LOCK_ON_SCREEN_OFF" = "1" ]; then
          if lock_out="$(lock_macos_screen 2>&1)"; then
            log_msg "[OK] mode=screen status=($POWER/$STATE) -> lgtv screen-off + macOS lock: ${out//$'\n'/ }"
          else
            log_msg "[WARN] mode=screen status=($POWER/$STATE) -> lgtv screen-off ok, macOS lock failed: ${lock_out//$'\n'/ }"
          fi
        else
          log_msg "[OK] mode=screen status=($POWER/$STATE) -> lgtv screen-off: ${out//$'\n'/ }"
        fi
      else
        log_msg "[ERROR] mode=screen status=($POWER/$STATE) -> lgtv screen-off failed: ${out//$'\n'/ }"
        exit 1
      fi
    else
      if out="$("$LGTV" screen-on 2>&1)"; then
        log_msg "[OK] mode=screen status=($POWER/$STATE) -> lgtv screen-on: ${out//$'\n'/ }"
      else
        log_msg "[ERROR] mode=screen status=($POWER/$STATE) -> lgtv screen-on failed: ${out//$'\n'/ }"
        exit 1
      fi
    fi
    ;;

  power)
    # 长按：真正待机关机（触发 OLED 像素清理）(+锁屏) <-> WOL 开机
    if [ "$POWER" = "on" ]; then
      if out="$("$LGTV" off 2>&1)"; then
        if [ "$LOCK_ON_SCREEN_OFF" = "1" ]; then
          if lock_out="$(lock_macos_screen 2>&1)"; then
            log_msg "[OK] mode=power status=($POWER/$STATE) -> lgtv off + macOS lock: ${out//$'\n'/ }"
          else
            log_msg "[WARN] mode=power status=($POWER/$STATE) -> lgtv off ok, macOS lock failed: ${lock_out//$'\n'/ }"
          fi
        else
          log_msg "[OK] mode=power status=($POWER/$STATE) -> lgtv off: ${out//$'\n'/ }"
        fi
      else
        log_msg "[ERROR] mode=power status=($POWER/$STATE) -> lgtv off failed: ${out//$'\n'/ }"
        exit 1
      fi
    else
      if out="$("$LGTV" on 2>&1)"; then
        log_msg "[OK] mode=power status=($POWER/$STATE) -> lgtv on: ${out//$'\n'/ }"
      else
        log_msg "[ERROR] mode=power status=($POWER/$STATE) -> lgtv on failed: ${out//$'\n'/ }"
        exit 1
      fi
    fi
    ;;

  status)
    echo "power=$POWER state=$STATE raw=$STATUS_JSON"
    ;;

  *)
    log_msg "[ERROR] unknown mode: $MODE"
    exit 2
    ;;
esac
