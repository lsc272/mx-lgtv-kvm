/*
 * send_voice_toggle.c
 *
 * macOS 原生轻量级快捷键发键工具：逐键发送 左Control + 左Option + V
 * 专门用于绕过 OpenLogi v0.9.0 在 macOS 27.3 上 CustomShortcut 零延迟
 * 连发 4 帧虚拟 HID 报告导致微信输入法（WeType）短按吞帧的问题。
 *
 * 实测延迟边界（macOS 27.3 + WeType 3.0.3 + LG 42C4 120Hz）：
 *   - 0ms / 0ms : 偶发漏触发（触及下限）
 *   - 0ms / 1ms : 10+ 次全中（实测极限，总耗时 1ms）
 *   - 1ms / 2ms : 10+ 次全中（当前固化推荐值，按下到弹框 2ms，总耗时 6ms < 120Hz 单帧 8.3ms，留有高负载抖动余量）
 *
 * 编译部署：
 *   clang -O2 -Wall -Wextra -framework CoreGraphics -framework CoreFoundation \
 *     macos/send_voice_toggle.c -o ~/.config/openlogi/send_voice_toggle
 *   chmod 755 ~/.config/openlogi/send_voice_toggle
 */

#include <CoreGraphics/CoreGraphics.h>
#include <unistd.h>

static void post_flags(CGEventSourceRef src, CGKeyCode keycode, CGEventFlags flags) {
    CGEventRef ev = CGEventCreateKeyboardEvent(src, keycode, true);
    if (!ev) return;
    CGEventSetType(ev, kCGEventFlagsChanged);
    CGEventSetFlags(ev, flags);
    CGEventPost(kCGHIDEventTap, ev);
    CFRelease(ev);
}

static void post_key(CGEventSourceRef src, CGKeyCode keycode, bool down, CGEventFlags flags) {
    CGEventRef ev = CGEventCreateKeyboardEvent(src, keycode, down);
    if (!ev) return;
    CGEventSetFlags(ev, flags);
    CGEventPost(kCGHIDEventTap, ev);
    CFRelease(ev);
}

int main(void) {
    const CGKeyCode kLeftControl = 59; // 0x3B
    const CGKeyCode kLeftOption  = 58; // 0x3A
    const CGKeyCode kKeyV        = 9;  // 0x09

    const CGEventFlags kFlagLCtrl = kCGEventFlagMaskControl | 0x00000001ULL;
    const CGEventFlags kFlagLAlt  = kCGEventFlagMaskAlternate | 0x00000020ULL;
    const CGEventFlags kFlagBoth  = kFlagLCtrl | kFlagLAlt;

    const useconds_t kModDelayUs  = 1000; // 1ms
    const useconds_t kHoldDelayUs = 2000; // 2ms

    CGEventSourceRef src = CGEventSourceCreate(kCGEventSourceStateHIDSystemState);
    if (!src) return 1;

    post_flags(src, kLeftControl, kFlagLCtrl);
    usleep(kModDelayUs);

    post_flags(src, kLeftOption, kFlagBoth);
    usleep(kModDelayUs);

    post_key(src, kKeyV, true, kFlagBoth);
    usleep(kHoldDelayUs);

    post_key(src, kKeyV, false, kFlagBoth);
    usleep(kModDelayUs);

    post_flags(src, kLeftOption, kFlagLCtrl);
    usleep(kModDelayUs);

    post_flags(src, kLeftControl, 0);

    CFRelease(src);
    return 0;
}
