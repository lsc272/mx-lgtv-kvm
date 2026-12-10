/*
 * bolt_slot_tool.c — macOS IOKit Logi Bolt Receiver (046D:C548) 槽位查看与清理工具
 *
 * 适用场景：
 *   重复配对同一台键盘/鼠标到 Bolt 接收器时，OpenLogi 会因去重策略隐藏离线重复槽位，
 *   导致重新配对一路顺延到槽位 3 / 4 / 5。本工具直接读取接收器 1~6 号全部槽位，
 *   并可按槽位号执行 HID++ 1.0 BOLT_PAIRING (0x2C1, action=0x03) 解绑。
 *
 * 编译：
 *   clang -O2 bolt_slot_tool.c -framework IOKit -framework CoreFoundation -o bolt_slot_tool
 *
 * 用法：
 *   ./bolt_slot_tool             # 只读查看 1~6 号槽位真实状态
 *   ./bolt_slot_tool unpair 3    # 解绑 3 号槽位（切勿误解绑当前唯一的键鼠）
 */

#include <CoreFoundation/CoreFoundation.h>
#include <IOKit/hid/IOHIDManager.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static uint8_t last_report[64];
static CFIndex last_len = 0;
static int got_reply = 0;
static uint8_t expect_reg = 0;

static void input_cb(void *context, IOReturn result, void *sender, IOHIDReportType type,
                     uint32_t reportID, uint8_t *report, CFIndex reportLength) {
    (void)context;
    (void)result;
    (void)sender;
    (void)type;
    (void)reportID;

    if (reportLength >= 4 && (report[0] == 0x10 || report[0] == 0x11)) {
        if (report[1] == 0xFF && (report[2] == 0x83 || report[2] == 0x82 || report[2] == 0x8F)) {
            if (report[2] == 0x8F || report[3] == expect_reg) {
                CFIndex copy_len = reportLength < 64 ? reportLength : 64;
                memcpy(last_report, report, (size_t)copy_len);
                last_len = copy_len;
                got_reply = 1;
                CFRunLoopStop(CFRunLoopGetCurrent());
            }
        }
    }
}

static int send_and_wait(IOHIDDeviceRef dev, uint8_t *buf, CFIndex len, uint8_t reg) {
    got_reply = 0;
    last_len = 0;
    expect_reg = reg;
    IOReturn kr = IOHIDDeviceSetReport(dev, kIOHIDReportTypeOutput, buf[0], buf, len);
    if (kr != kIOReturnSuccess) {
        fprintf(stderr, "SetReport failed: 0x%x\n", kr);
        return -1;
    }
    CFRunLoopRunInMode(kCFRunLoopDefaultMode, 1.0, false);
    return got_reply ? 0 : -2;
}

int main(int argc, char **argv) {
    int unpair_slot = 0;
    if (argc == 3 && strcmp(argv[1], "unpair") == 0) {
        unpair_slot = atoi(argv[2]);
        if (unpair_slot < 1 || unpair_slot > 6) {
            fprintf(stderr, "Invalid slot: %d (must be 1..6)\n", unpair_slot);
            return 1;
        }
    } else if (argc != 1) {
        fprintf(stderr, "Usage: %s [unpair <1-6>]\n", argv[0]);
        return 1;
    }

    IOHIDManagerRef mgr = IOHIDManagerCreate(kCFAllocatorDefault, kIOHIDOptionsTypeNone);
    CFMutableDictionaryRef match = CFDictionaryCreateMutable(
        kCFAllocatorDefault, 0, &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
    int vid = 0x046d, pid = 0xc548, up = 0xFF00;
    CFNumberRef cfVid = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &vid);
    CFNumberRef cfPid = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &pid);
    CFNumberRef cfUp = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &up);
    CFDictionarySetValue(match, CFSTR(kIOHIDVendorIDKey), cfVid);
    CFDictionarySetValue(match, CFSTR(kIOHIDProductIDKey), cfPid);
    CFDictionarySetValue(match, CFSTR(kIOHIDPrimaryUsagePageKey), cfUp);
    IOHIDManagerSetDeviceMatching(mgr, match);

    IOReturn kr = IOHIDManagerOpen(mgr, kIOHIDOptionsTypeNone);
    if (kr != kIOReturnSuccess) {
        fprintf(stderr, "IOHIDManagerOpen failed: 0x%x (check Input Monitoring permission)\n", kr);
        return 1;
    }
    CFSetRef devSet = IOHIDManagerCopyDevices(mgr);
    if (!devSet || CFSetGetCount(devSet) == 0) {
        fprintf(stderr, "No Logi Bolt Receiver (046D:C548) HID++ interface found\n");
        return 1;
    }

    CFIndex count = CFSetGetCount(devSet);
    IOHIDDeviceRef *devs = calloc((size_t)count, sizeof(IOHIDDeviceRef));
    CFSetGetValues(devSet, (const void **)devs);

    IOHIDDeviceRef target = NULL;
    for (CFIndex i = 0; i < count; i++) {
        CFNumberRef usageRef = IOHIDDeviceGetProperty(devs[i], CFSTR(kIOHIDPrimaryUsageKey));
        int usage = 0;
        if (usageRef) CFNumberGetValue(usageRef, kCFNumberIntType, &usage);
        if (usage == 0x0002 || (!target && usage == 0x0001)) {
            target = devs[i];
        }
    }
    if (!target) target = devs[0];

    uint8_t inbuf[64];
    IOHIDDeviceRegisterInputReportCallback(target, inbuf, sizeof(inbuf), input_cb, NULL);
    IOHIDDeviceScheduleWithRunLoop(target, CFRunLoopGetCurrent(), kCFRunLoopDefaultMode);

    if (unpair_slot > 0) {
        uint8_t req[20] = {0};
        req[0] = 0x11;
        req[1] = 0xFF;
        req[2] = 0x82;
        req[3] = 0xC1;
        req[4] = 0x03;
        req[5] = (uint8_t)unpair_slot;
        int rc = send_and_wait(target, req, 20, 0xC1);
        printf("Unpair slot %d rc=%d reply:", unpair_slot, rc);
        for (CFIndex j = 0; j < last_len; j++) printf(" %02x", last_report[j]);
        printf("\n");
    } else {
        for (int slot = 1; slot <= 6; slot++) {
            uint8_t req[7] = {0x10, 0xFF, 0x83, 0xB5, (uint8_t)(0x50 + slot), 0x00, 0x00};
            int rc = send_and_wait(target, req, 7, 0xB5);
            if (rc != 0 || last_report[2] == 0x8F) {
                printf("Slot %d: EMPTY\n", slot);
                continue;
            }
            uint8_t kind = last_report[5] & 0x0F;
            uint16_t wpid = ((uint16_t)last_report[7] << 8) | last_report[6];
            uint32_t serial = ((uint32_t)last_report[8] << 24) | ((uint32_t)last_report[9] << 16) |
                              ((uint32_t)last_report[10] << 8) | last_report[11];

            char name[32] = "(unknown)";
            uint8_t nreq[7] = {0x10, 0xFF, 0x83, 0xB5, (uint8_t)(0x60 + slot), 0x01, 0x00};
            if (send_and_wait(target, nreq, 7, 0xB5) == 0 && last_report[2] != 0x8F && last_len >= 7) {
                int nlen = last_report[6];
                if (nlen > 14) nlen = 14;
                if (nlen > 0 && 7 + nlen <= last_len) {
                    memcpy(name, &last_report[7], (size_t)nlen);
                    name[nlen] = '\0';
                }
            }
            printf("Slot %d: OCCUPIED  name=\"%s\"  wpid=%04x  kind=%d  unit_id=%08x\n",
                   slot, name, wpid, kind, serial);
        }
    }

    free(devs);
    CFRelease(devSet);
    CFRelease(match);
    CFRelease(cfVid);
    CFRelease(cfPid);
    CFRelease(cfUp);
    CFRelease(mgr);
    return 0;
}
