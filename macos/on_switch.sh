#!/bin/bash
set -u

export PATH="/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin"

LGTV="${LGTV_BIN:-$HOME/.local/bin/lgtv}"
LOG_DIR="$HOME/Library/Logs/CleverSwitch"
LOG_FILE="$LOG_DIR/on_switch.log"
STATE_DIR="$LOG_DIR/.on_switch_state"
LOCK_DIR="$STATE_DIR/lock"
LATEST_FILE="$STATE_DIR/latest_token"
LAST_SENT_FILE="$STATE_DIR/last_sent"
LAST_SWITCH_OUT_FILE="$STATE_DIR/last_switch_out"

DEBOUNCE_SEC=2
SWITCH_OUT_GUARD_SEC=3
CONNECT_YIELD_SEC=0.15
MAX_ATTEMPTS=2
RETRY_DELAY_SEC=0.5

mkdir -p "$LOG_DIR" "$STATE_DIR"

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

EVENT="${CLEVERSWITCH_EVENT:-}"
DEVICE="${CLEVERSWITCH_DEVICE:-keyboard}"
TARGET_HOST="${CLEVERSWITCH_TARGET_HOST:-}"

# 仅处理键盘事件
if [ "$DEVICE" != "keyboard" ]; then
  exit 0
fi

# 映射规则（按你的实际 HDMI 接线调整）：
#   1 = HDMI_1 (Windows，键盘设备 1)
#   2 = HDMI_2 (macOS，键盘设备 2)
TARGET_INPUT=""
case "$EVENT" in
  switch)
    case "$TARGET_HOST" in
      1) TARGET_INPUT="1" ;;
      *) exit 0 ;;
    esac
    ;;
  connect)
    TARGET_INPUT="2"
    ;;
  *)
    exit 0
    ;;
esac

if [ ! -x "$LGTV" ]; then
  log_msg "[ERROR] lgtv not found or not executable: $LGTV"
  exit 1
fi

rotate_log_if_needed

is_recent_switch_out() {
  if [ -f "$LAST_SWITCH_OUT_FILE" ]; then
    local last_sw now_sw
    last_sw="$(cat "$LAST_SWITCH_OUT_FILE" 2>/dev/null || echo 0)"
    now_sw="$(date +%s)"
    if [ -n "$last_sw" ] && [ "$last_sw" -gt 0 ] && [ $((now_sw - last_sw)) -lt "$SWITCH_OUT_GUARD_SEC" ]; then
      return 0
    fi
  fi
  return 1
}

# 防止并发竞态：
#   1) 按设备 1 切出到 Windows 时立即记录切出时间戳
#   2) 收到 CONNECT 时先让步 0.15s，若 3s 内刚发生过 switch -> 1 则直接忽略，避免把电视拉回 HDMI 2
if [ "$EVENT" = "switch" ] && [ "$TARGET_INPUT" = "1" ]; then
  printf '%s\n' "$(date +%s)" > "${LAST_SWITCH_OUT_FILE}.$$" && mv "${LAST_SWITCH_OUT_FILE}.$$" "$LAST_SWITCH_OUT_FILE"
elif [ "$EVENT" = "connect" ]; then
  sleep "$CONNECT_YIELD_SEC"
  if is_recent_switch_out; then
    log_msg "[SKIP] event=$EVENT host=mac input=$TARGET_INPUT reason=recent_switch_out(${SWITCH_OUT_GUARD_SEC}s)"
    exit 0
  fi
fi

# 标记最新一次触发，防止快速连按设备 1/2 时旧任务覆盖新任务
MY_TOKEN="$(date +%s)-$$-$RANDOM"
printf '%s\n' "$MY_TOKEN" > "${LATEST_FILE}.$$" && mv "${LATEST_FILE}.$$" "$LATEST_FILE"

is_superseded() {
  local current
  current="$(cat "$LATEST_FILE" 2>/dev/null || true)"
  [ -n "$current" ] && [ "$current" != "$MY_TOKEN" ]
}

# 获取原子锁（带超时和异常残留锁回收）
LOCK_ACQUIRED=0
cleanup() {
  if [ "$LOCK_ACQUIRED" -eq 1 ]; then
    rmdir "$LOCK_DIR" 2>/dev/null || true
  fi
}
trap cleanup EXIT

waited=0
while ! mkdir "$LOCK_DIR" 2>/dev/null; do
  if is_superseded; then
    log_msg "[SKIP] event=$EVENT host=$TARGET_HOST input=$TARGET_INPUT reason=superseded_waiting"
    exit 0
  fi
  if [ -d "$LOCK_DIR" ]; then
    lock_mtime="$(stat -f%m "$LOCK_DIR" 2>/dev/null || echo 0)"
    now_ts="$(date +%s)"
    if [ "$lock_mtime" -gt 0 ] && [ $((now_ts - lock_mtime)) -gt 15 ]; then
      rmdir "$LOCK_DIR" 2>/dev/null || true
      continue
    fi
  fi
  if [ "$waited" -ge 50 ]; then
    log_msg "[WARN] event=$EVENT host=$TARGET_HOST input=$TARGET_INPUT reason=lock_timeout"
    exit 0
  fi
  sleep 0.1
  waited=$((waited + 1))
done
LOCK_ACQUIRED=1

if is_superseded; then
  log_msg "[SKIP] event=$EVENT host=$TARGET_HOST input=$TARGET_INPUT reason=superseded"
  exit 0
fi

if [ "$EVENT" = "connect" ] && is_recent_switch_out; then
  log_msg "[SKIP] event=$EVENT host=mac input=$TARGET_INPUT reason=recent_switch_out_after_lock(${SWITCH_OUT_GUARD_SEC}s)"
  exit 0
fi

# 同目标防抖（过滤键盘瞬断重连或重复触发）
NOW_TS="$(date +%s)"
if [ -f "$LAST_SENT_FILE" ]; then
  read -r LAST_TS LAST_INPUT < "$LAST_SENT_FILE" 2>/dev/null || true
  if [ "${LAST_INPUT:-}" = "$TARGET_INPUT" ] && [ -n "${LAST_TS:-}" ] && [ $((NOW_TS - LAST_TS)) -lt "$DEBOUNCE_SEC" ]; then
    log_msg "[SKIP] event=$EVENT host=$TARGET_HOST input=$TARGET_INPUT reason=debounced(${DEBOUNCE_SEC}s)"
    exit 0
  fi
fi

# 执行切换并支持失败自动重试
attempt=1
err_out=""
while [ "$attempt" -le "$MAX_ATTEMPTS" ]; do
  if is_superseded; then
    log_msg "[SKIP] event=$EVENT host=$TARGET_HOST input=$TARGET_INPUT reason=superseded_before_attempt_$attempt"
    exit 0
  fi

  if err_out="$("$LGTV" input "$TARGET_INPUT" 2>&1)"; then
    printf '%s %s\n' "$(date +%s)" "$TARGET_INPUT" > "${LAST_SENT_FILE}.$$" && mv "${LAST_SENT_FILE}.$$" "$LAST_SENT_FILE"
    log_msg "[OK] event=$EVENT host=${TARGET_HOST:-mac} -> HDMI_$TARGET_INPUT (attempt=$attempt)"
    exit 0
  fi

  log_msg "[WARN] event=$EVENT host=${TARGET_HOST:-mac} -> HDMI_$TARGET_INPUT attempt=$attempt failed: ${err_out//$'\n'/ }"
  if [ "$attempt" -lt "$MAX_ATTEMPTS" ]; then
    sleep "$RETRY_DELAY_SEC"
  fi
  attempt=$((attempt + 1))
done

log_msg "[ERROR] event=$EVENT host=${TARGET_HOST:-mac} -> HDMI_$TARGET_INPUT failed after $MAX_ATTEMPTS attempts"
printf '%s\n' "$err_out" >&2
exit 1
