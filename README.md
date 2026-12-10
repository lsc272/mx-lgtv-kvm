# MX Keys S + MX Master 3S + LG OLED 42C4 Windows 一键软件 KVM 切换指南

在 Windows 端实现按 **罗技 MX Keys S** 键盘上的 Easy-Switch 按键（`设备1` / `设备2`），同步切换 **MX Master 3S 鼠标通道** 与 **LG OLED 42C4 电视 HDMI 输入源（HDMI 1 / HDMI 2）**，无需购买昂贵且容易影响 4K 144Hz / VRR / HDR 的硬件 KVM。

> 本仓库整理自真实环境实测经验，聚焦 **Windows 端配置、脚本优化与踩坑记录**（同样适用于 LG C2 / C3 / C4 / G3 / G4 等 webOS OLED 电视）。

---

## 工作原理

LG OLED 电视不支持传统显示器的 DDC/CI 切信号源，因此通过 **本地局域网 webOS WebSocket** 切 HDMI，并由 **CleverSwitch** 接管键鼠同步切换：

```mermaid
flowchart LR
    A["MX Keys S<br/>按 Easy-Switch 1 / 2"] --> B["单个 Logi Bolt 接收器<br/>(VID 046D / PID C548)"]
    B --> C["CleverSwitch (v2.2.13+)<br/>HID++ 0x1814 监听"]
    C --> D["HID++ CHANGE_HOST<br/>同步切换 MX Master 3S"]
    C --> E["异步触发 SWITCH Hook<br/>on_switch.bat"]
    E --> F["LGTVcli.exe (原生 C++)<br/>局域网 WebSocket (~160ms)"]
    F --> G["LG OLED 42C4<br/>切换 HDMI 1 / HDMI 2"]
```

* **在 Windows（设备 1）按「设备2」**：Windows 端 CleverSwitch 把键盘和鼠标同时切到通道 2，并触发 `on_switch.bat` 将 LG 42C4 切到 **HDMI 2**。
* **在 Windows 下误切电视信号源后按「设备1」**：触发 `on_switch.bat` 将 LG 42C4 拉回 **HDMI 1**（从另一台主机切回设备 1 时由另一台主机负责切回 HDMI 1，不会重复冲突）。

---

## 目录结构

```text
mx-lgtv-kvm/
├── README.md                     # 本指南（完整步骤 + 踩坑清单）
└── windows/
    ├── config.yaml               # CleverSwitch Hook 配置（含 timeout: 10）
    ├── on_switch.bat             # 推荐：原生 LGTVcli.exe 切换 + JSON 校验 + 自动重试 + 错误日志
    ├── on_switch_lgtv.bat        # 备选：使用 Python lgtv CLI (lgtvremote) 切换 HDMI
    └── run_cleverswitch.vbs      # 开机隐藏后台启动脚本（展开环境变量 + WMI 防多开）
```

---

## 前置准备（Windows）

1. **[Logi Options+](https://www.logitech.com/software/logi-options-plus.html)**：用于将 MX Keys S 和 MX Master 3S 合并配对到**同一个** Logi Bolt 接收器。
2. **[CleverSwitch](https://github.com/MikalaiBarysevich/CleverSwitch)（必须 `v2.2.13` 及以上）**：监听 Easy-Switch 按键并联动鼠标、触发 Hook。
   * 安装路径默认：`%LOCALAPPDATA%\Programs\CleverSwitch\cleverswitch.exe`
3. **[LGTV Companion](https://github.com/JPersson77/LGTVCompanion)**（推荐）：原生 C++ 电视控制工具，附带 `LGTVcli.exe`，不依赖 Python 环境，单次指令响应仅约 `160ms`。
   * LG 42C4 电视端需开启：**设置 → 常规 → 外部设备 → 电视通过手机开启（TV On With Mobile）**。
   * 在 LGTV Companion 界面中添加并完成与电视的首次配对（默认设备 ID 为 `Device1`）。

---

## 分步配置教程

### Step 1：将键鼠的「设备1」合并到同一个 Logi Bolt 接收器

单个 Logi Bolt 接收器最多可同时连接 6 台设备，**Windows 上只能插 1 个 Bolt 接收器**（详见下方「踩坑 #1」）：

1. 拔掉 Windows 上多余的 Logi Bolt 接收器，只保留 **1 个**（拔下的那枚可以插到另一台电脑给「设备2」用）。
2. 打开 **Logi Options+** → 点击 **添加设备** → 选择 **Logi Bolt 接收器**。
3. 长按对应设备的「设备1」切换键 3 秒至快闪，完成配对。
4. 确认 **MX Keys S** 和 **MX Master 3S** 的通道 1 都挂载在**同一个** Bolt 接收器下。

### Step 2：验证 `LGTVcli.exe` 连通性

打开终端运行只读测试（不会切换屏幕）：

```cmd
"C:\Program Files\LGTV Companion\LGTVcli.exe" -request audio/getStatus Device1
```

如果返回包含 `"returnValue":true` 的 JSON，说明配对与局域网控制正常。
*(如果你的设备名不是 `Device1`，请同步修改 `on_switch.bat` 中的 `Device1`。)*

### Step 3：部署 CleverSwitch 配置与切换脚本

1. 将本仓库的以下两个文件复制到 `%USERPROFILE%\.config\cleverswitch\`：
   * [`windows/config.yaml`](windows/config.yaml)
   * [`windows/on_switch.bat`](windows/on_switch.bat)
   > ⚠️ 配置文件后缀必须为 `.yaml`，不要写成 `.yml`。
2. 如果你此前用过旧键盘或双接收器，建议先删除 `%USERPROFILE%\.config\cleverswitch\device_cache.json`，让 CleverSwitch 重新干净发现设备。

### Step 4：配置开机无黑框自启（防多开）

1. 按 `Win + R` 输入 `shell:startup` 打开启动目录（`%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\`）。
2. 将 [`windows/run_cleverswitch.vbs`](windows/run_cleverswitch.vbs) 复制进去。
3. 双击 `run_cleverswitch.vbs` 立即后台启动（无黑框；若已在运行则自动退出，防止多开）。

### Step 5：通过日志确认运行状态

查看日志 `%LOCALAPPDATA%\CleverSwitch\Logs\cleverswitch.log`：

```text
INFO ... CleverSwitch 2.2.13 starting
INFO ... Device fully discovered: 'MX Master 3S': transport=receiver, pid=0xc548, wpid=0xb034
INFO ... Device fully discovered: 'MX KEYS S': transport=receiver, pid=0xc548, wpid=0xb378
```

按键盘「设备2」测试时，日志应立即出现：

```text
INFO ... 'MX KEYS S' switched to host 2
INFO ... Sending host change to 'MX KEYS S' -> host 2
INFO ... Sending host change to 'MX Master 3S' -> host 2
```

同时鼠标切到通道 2、LG 42C4 自动切到 HDMI 2，即大功告成。

---

## 实测踩坑与优化总结

### 坑 1：Windows 同时插两个 Logi Bolt 接收器导致联动完全失效
* **现象**：以前老款 MX Keys（Unifying `0xC52B`）+ MX Master 3S（Bolt `0xC548`）一切正常；换成 MX Keys S 后，把新送的 Bolt 接收器也插上了 Windows，结果按切换键毫无反应。
* **原因**：两枚 Bolt 接收器 PID 都是 `0xC548`。CleverSwitch 每个 PID 只支持接管 1 个接收器，日志会报：
  ```text
  WARNING ... More than one device with pid=0xC548 is connected; CleverSwitch supports one per product id and uses only the last one listed.
  ```
* **解决**：将键鼠合并配对到**同一个** Bolt 接收器，拔掉多余接收器，删除 `device_cache.json` 后重启 CleverSwitch。

### 坑 2：MX Keys S 必须使用 CleverSwitch `v2.2.13` 及以上
* **原因**：老款 MX Keys 通过 HID++ `0x1B04` 上报切换事件，而 MX Keys S 改为通过 `0x1814` 上报（CleverSwitch [Issue #102](https://github.com/MikalaiBarysevich/CleverSwitch/issues/102)）。
* **解决**：升级至 `v2.2.13` 及以上即可原生支持。

### 坑 3：`LGTVcli.exe` 失败时退出码依然是 `0`
* **现象**：实测即使传入不存在的设备名或电视返回报错，`LGTVcli.exe` 的 `%ERRORLEVEL%` 依然是 `0`，直接用 `if errorlevel 1` 永远检测不到失败。
* **解决**：[`windows/on_switch.bat`](windows/on_switch.bat) 将输出写入临时文件，通过 `findstr /C:"\"returnValue\":true"` 校验电视返回的 JSON，未命中时自动等待 1 秒重试一次；若仍失败，才将时间戳与原始报错记录到同目录 `on_switch_error.log`，并返回退出码 `1` 让 CleverSwitch 日志同步告警。

### 坑 4：后台 Hook 中不能用 `timeout /t 1` 做重试等待
* **原因**：CleverSwitch 后台异步调用 Hook 时没有交互式标准输入，Windows 自带的 `timeout` 命令会直接报错 `ERROR: Input redirection is not supported` 并跳过等待。
* **解决**：改用 `ping -n 2 127.0.0.1 >nul` 稳定延时 1 秒，不依赖交互终端。

### 坑 5：不要在 `.bat` 中覆盖 `%TMP%` 变量，也无需 `chcp 65001`
* 临时输出路径使用独立变量名（如 `OUTFILE`），避免覆盖系统 `%TMP%` 影响子进程。
* 脚本参数均为纯 ASCII，省略 `chcp 65001` 可减少一次 `chcp.exe` 子进程开销。
* CleverSwitch 由 `run_cleverswitch.vbs` 以隐藏窗口启动，`on_switch.bat` 与 `LGTVcli.exe` 会继承其隐藏控制台，**不会闪黑框**。

### 坑 6：开机自启脚本展开环境变量 + 防多开
* 原始简单的 VBS 启动脚本直接拼接 `%localappdata%` 且不检查重复进程，在非标准调用环境下可能找不到路径或起多个实例争抢 HID 句柄。
* [`windows/run_cleverswitch.vbs`](windows/run_cleverswitch.vbs) 通过 `ExpandEnvironmentStrings` 显式展开路径、校验文件存在，并用 WMI 检查 `cleverswitch.exe` 是否已在运行。

### 坑 7：Hook 类型只绑定 `SWITCH`，不要绑定 `CONNECT`
* 罗技无线键鼠闲置数分钟后会自动休眠断连，唤醒时频繁触发 `CONNECT`。若把切 HDMI 绑到 `CONNECT`，你在另一台设备办公或看电视时会被误抢切回 Windows。

---

## 备选与进阶

* **使用 Python `lgtv` CLI 替代 LGTV Companion**：如果你更习惯使用 `lgtvremote`（`lgtv.exe`），可将 [`windows/on_switch_lgtv.bat`](windows/on_switch_lgtv.bat) 重命名为 `on_switch.bat` 使用（脚本直接调用 `PATH` 中的 `lgtv`，不硬编码 Python 版本目录）。
* **免按键边缘切换（Edge Switch）**：CleverSwitch `v2.2.13` 原生支持在 `config.yaml` 中开启 `edge_switch`（按住修饰键将鼠标推到屏幕边缘触发切换，并同样会触发 `on_switch.bat`），可按需参考官方 `config.example.yaml` 启用。
