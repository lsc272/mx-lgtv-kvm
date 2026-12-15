<div align="center">

<img src="assets/hero-banner.jpg" alt="MX × LG OLED KVM — Windows & macOS 双端一键切屏 · 150ms 单连接 OLED 护屏" width="100%" />

<br />

# MX × LG OLED KVM

**MX Keys S + MX Master 3S + LG OLED 42C4 双端（Windows + macOS）一键软件 KVM 与 OLED 护屏指南**

[![Windows 11](https://img.shields.io/badge/Windows_11-Device_1_%7C_HDMI_1-0078D4?style=flat-square&logo=windows&logoColor=white)](#一windows-端配置教程设备-1--hdmi-1)
[![macOS](https://img.shields.io/badge/macOS-Device_2_%7C_HDMI_2-7C3AED?style=flat-square&logo=apple&logoColor=white)](#二macos-端配置教程设备-2--hdmi-2--openlogi-护屏控制)
[![LG OLED 42C4](https://img.shields.io/badge/LG_OLED_42C4-webOS_24_WSS-10B981?style=flat-square&logo=lg&logoColor=white)](#系统拓扑与工作原理)
[![Latency](https://img.shields.io/badge/单连接实测-~150ms-0EA5E9?style=flat-square)](#双端实测延迟对比)
[![Zero Hardware KVM](https://img.shields.io/badge/硬件_KVM-零额外开销_4K_144Hz_VRR_HDR-F59E0B?style=flat-square)](#核心特性一览)
[![License: MIT](https://img.shields.io/badge/License-MIT-64748B?style=flat-square)](LICENSE)

<p>
  <a href="#核心特性一览">核心特性</a> ·
  <a href="#系统拓扑与工作原理">系统拓扑</a> ·
  <a href="#双端实测延迟对比">实测延迟</a> ·
  <a href="#目录结构">目录结构</a> ·
  <a href="#一windows-端配置教程设备-1--hdmi-1">Windows 教程</a> ·
  <a href="#二macos-端配置教程设备-2--hdmi-2--openlogi-护屏控制">macOS 教程</a> ·
  <a href="#三实测踩坑与优化总结共-22-条">22 条踩坑手册</a>
</p>

</div>

---

在 **Windows + macOS** 双机环境下，按 **罗技 MX Keys S** 键盘上的 Easy-Switch 按键（`设备1` / `设备2`），同步切换 **MX Master 3S 鼠标通道** 与 **LG OLED 42C4 电视 HDMI 输入源（HDMI 1 / HDMI 2）**，无需购买昂贵且容易破坏 **4K 144Hz / VRR / HDR** 直通信号的硬件 KVM。

同时在 **Windows 与 macOS 双端** 结合 **OpenLogi**，将键盘右上角 **锁屏键（`KeyLock`）** 改造为 LG OLED 42C4 的专属护屏遥控器：**短按一键「关屏 + 系统锁屏 ↔ 锁屏黑屏下直接亮屏唤醒」**、**长按一键「真待机关机触发 OLED 像素清理 + 系统锁屏 ↔ Wake-on-LAN 开机」**。

> [!NOTE]
> 本仓库整理自真实双机桌面环境实测经验，覆盖 **Windows（HDMI 1 / 设备 1）** 与 **macOS（HDMI 2 / 设备 2）** 完整配置、源码与踩坑记录，同样适用于 **LG C2 / C3 / C4 / G3 / G4** 等 webOS OLED 电视。

---

## 核心特性一览

| 能力维度 | 实现效果 | 核心技术栈 |
| :--- | :--- | :--- |
| **一键全联动切机** | 按键盘 `设备1` / `设备2`，键鼠通道与电视 `HDMI 1 / 2` 同步切换，零硬件 KVM 损耗 | `CleverSwitch`（HID++ `0x1814`）+ 单机单枚 `Logi Bolt` |
| **短按 OLED 护屏** | **关屏不断 HDMI 信号与音频** + 立即系统锁屏；**锁屏黑屏下再按一次直接亮屏并拉起显示输出** | `OpenLogi`（HID++ `0x1B04` 底层拦截）+ `turnOffScreen` / `turnOnScreen` |
| **长按待机与像素清理** | 真待机关机（满 4 小时自动跑 OLED 像素清理）+ 系统锁屏；随时一键 **免管理员双 MAC WOL 开机** | `ssap://system/turnOff` + 原生 UDP 广播魔术包（有线 + Wi-Fi 双 MAC） |
| **双端 ~150ms 极速响应** | Windows 零外部依赖原生 `winhttp.dll` 37 KB 可执行文件；macOS 单连接复用 + 防抖防竞态 | Windows `csc.exe` 原生编译 / macOS 单会话 WebSocket + 原子锁 |

---

## 系统拓扑与工作原理

LG OLED 电视不支持传统显示器的 DDC/CI 切信号源，因此通过 **本地局域网 webOS WebSocket（`WSS :3001`）** 完成切 HDMI 与面板开关，由 **CleverSwitch** 接管键鼠 Easy-Switch 联动，并由 **OpenLogi** 通过 Bolt 底层 HID++ `0x1B04` 接管锁屏键：

<div align="center">
  <img src="assets/architecture-topology.png" alt="MX Keys S + MX Master 3S + LG OLED 42C4 双端软件 KVM 与 OLED 护屏拓扑" width="100%" />
</div>

* **在 Windows（设备 1）按「设备2」**：Windows 端 CleverSwitch 把键盘和鼠标同时切到通道 2，并触发 `tv_screen_control.exe switch` 通过原生 WinHTTP WebSocket 将 LG 42C4 切到 **HDMI 2**。
* **在 macOS（设备 2）按「设备1」**：macOS 端 CleverSwitch 把键盘和鼠标同时切到通道 1，并触发 `on_switch.sh`（带防抖与竞态保护）将 LG 42C4 切到 **HDMI 1**。
* **Windows 关机/休眠时切回 macOS**：macOS 端启用了 `SWITCH + CONNECT`，键盘切回 Mac 重连 Bolt 时可由 Mac 端直接拉回 **HDMI 2**，不依赖 Windows 端在线。
* **锁屏黑屏下直接唤醒**：`OpenLogi` 走 Logi Bolt 接收器底层 HID++ `0x1B04` Divert 通道，绕过 Windows Secure Desktop 与 macOS 安全输入拦截，锁屏黑屏后再次短按即可亮屏并拉起主机显示信号，全程无需电视遥控器。

<details>
<summary>查看 / 复制可编辑 Mermaid 拓扑源码</summary>

```mermaid
flowchart LR
    A["MX Keys S<br/>按 Easy-Switch 1 / 2"] --> B["单机单枚 Logi Bolt 接收器<br/>(VID 046D / PID C548)"]
    B --> C["CleverSwitch<br/>HID++ 0x1814 监听"]
    C --> D["HID++ CHANGE_HOST<br/>同步切换 MX Master 3S"]
    C --> E1["Windows Hook<br/>tv_screen_control.exe switch (原生 WinHTTP WSS ~175ms)"]
    C --> E2["macOS Hook<br/>on_switch.sh -> lgtv CLI (防抖+防乱序+重试)"]
    E1 --> G["LG OLED 42C4<br/>切换 HDMI 1 (Win) / HDMI 2 (Mac)"]
    E2 --> G
    K1["Windows 锁屏键 (KeyLock)<br/>OpenLogi HID++ Divert"] --> T1["tv_screen_control.exe (原生 WinHTTP 单连接 ~150ms)<br/>短按: 关屏+锁屏/亮屏+唤醒显示信号<br/>长按: 真待机+锁屏/WOL开机"]
    K2["macOS 锁屏键 (KeyLock)<br/>OpenLogi HID++ Divert"] --> T2["tv_screen_control.sh (单连接 ~150ms)<br/>短按: 关屏+锁屏/亮屏+唤醒显示信号<br/>长按: 真待机+锁屏/WOL开机"]
    T1 --> G
    T2 --> G
```

</details>

---

## 双端实测延迟对比

同机同局域网环境（LG OLED 42C4 Wi-Fi）四代方案实测耗时演进：

| 平台与方案演进 | 实测耗时 | 关键瓶颈与优化手段 |
| :--- | :---: | :--- |
| Windows · PowerShell + 2× `LGTVcli.exe` | ~1,450 ms | PowerShell 5.1 冷启动 ~1,150 ms（Python 3.14 亦需 ~1,198 ms） |
| Windows · C# `.exe` + 2× `LGTVcli.exe` | ~420–480 ms | 需启动 2 次外部子进程并做 2 次 TLS/SSAP 握手 |
| Windows · C# + `.NET TcpClient + SslStream` 单连接 | ~269–337 ms | `.NET 4.0` 首次碰 `System.Net` 解析 `machine.config` 约 115 ms + `RegexOptions.Compiled` 约 130 ms |
| **Windows · C# + 原生 `winhttp.dll` 单连接 + 零 `Regex`（当前）** | **`status` 116–161 ms**<br/>**`switch` 175–189 ms**<br/>**屏控 ~150–180 ms** | 绕过 `.NET System.Net` 与 `Regex`，常态路径零外部子进程；同连接第二条 SSAP 指令仅 `+8–10 ms`；WOL 隔离在独立类中按需加载 |
| **macOS · `tv_screen_control.sh` 单连接会话（当前）** | **~140–160 ms** | 单进程复用同一条 WebSocket 会话 + `SACLockScreenImmediate()` 原生锁屏 + `caffeinate -u` 唤醒 |

---

## 目录结构

```text
mx-lgtv-kvm/
├── README.md                              # 本指南（Windows + macOS 完整步骤 + 22 条踩坑清单）
├── LICENSE                                # MIT 开源协议
├── assets/
│   ├── hero-banner.jpg                    # 仓库顶部主题横幅
│   └── architecture-topology.png          # 双端软件 KVM 与 OLED 护屏拓扑图
├── windows/
│   ├── config.yaml                        # Windows CleverSwitch Hook 配置（指向 tv_screen_control.exe switch，纯 ASCII，timeout: 10）
│   ├── tv_screen_control.cs               # Windows 原生 WinHTTP 单连接 WSS/SSAP 控屏与切 HDMI 源码（~116-189ms，零外部依赖）
│   ├── build_tv_screen_control.bat        # 一键调用系统自带 csc.exe 编译 tv_screen_control.exe 并自测
│   ├── openlogi_bindings.example.toml     # Windows OpenLogi 锁屏键长短按配置示例（含小写序列号与无引号说明）
│   ├── on_switch.bat                      # 备选：使用 LGTVcli.exe 批处理切 HDMI（JSON 校验 + 自动重试 + 错误日志）
│   ├── on_switch_lgtv.bat                 # 备选：使用 Python lgtv CLI (lgtvremote) 切换 HDMI
│   └── run_cleverswitch.vbs               # 开机隐藏后台启动脚本（展开环境变量 + WMI 防多开）
└── macos/
    ├── config.yaml                        # macOS CleverSwitch Hook 配置（SWITCH + CONNECT，timeout: 12）
    ├── on_switch.sh                       # macOS HDMI 切换脚本（防抖 + 原子锁防乱序 + 失败重试 + 日志轮转）
    ├── tv_screen_control.sh               # LG OLED 屏控脚本（短按: 关屏+锁屏↔亮屏；长按: 待机↔WOL开机）
    ├── openlogi_bindings.example.toml     # OpenLogi 键位示例（计算器键、截屏/录屏、听写键/鼠标语音输入、锁屏键控电视）
    ├── send_voice_toggle.c                # macOS 27.3 专用轻量原生 C 发键工具（1ms/2ms 逐键 CGEvent，防 CustomShortcut 吞帧）
    └── bolt_slot_tool.c                   # macOS IOKit Logi Bolt 1~6 号槽位查看与僵尸重复槽位解绑工具
```

---

## 一、Windows 端配置教程（设备 1 / HDMI 1）

### 前置准备（Windows）

1. **[OpenLogi](https://github.com/AprilNEA/OpenLogi)（推荐，`v0.9.0+` Windows x64 MSI）** 或 [Logi Options+](https://www.logitech.com/software/logi-options-plus.html)：用于管理 Logi Bolt 配对；若想实现下方 Step 6 的**锁屏键关屏+锁屏与锁屏下唤醒**，需使用 **OpenLogi** 并卸载/停用 Logi Options+（二者不能同时运行）。
2. **[CleverSwitch](https://github.com/MikalaiBarysevich/CleverSwitch)（必须 `v2.2.13` 及以上）**：监听 Easy-Switch 按键并联动鼠标、触发 Hook。
   * 安装路径默认：`%LOCALAPPDATA%\Programs\CleverSwitch\cleverswitch.exe`
3. **LG 电视首次配对凭证（二选一，或双存自动互补）**：
   * LG 42C4 电视端先开启：**设置 → 常规 → 外部设备 → 电视通过手机开启（TV On With Mobile）**。
   * 使用 **[LGTV Companion](https://github.com/JPersson77/LGTVCompanion)**（写入 `C:\ProgramData\LGTV Companion\config.json`）或 **`lgtvremote-cli`**（写入 `%USERPROFILE%\.config\lgtvremote\devices.json`，运行 `lgtv enrich` 可同时获取有线 + Wi-Fi 双 MAC）完成首次免密配对；编译后的 `tv_screen_control.exe` 会直接通过 Windows 原生 `winhttp.dll` 复用这些凭证走单连接 WSS/SSAP，运行时**不再启动任何外部子进程**。

### Step 1：将键鼠的「设备1」合并到同一个 Logi Bolt 接收器

单个 Logi Bolt 接收器最多可同时连接 6 台设备，**Windows 上只能插 1 个 Bolt 接收器**（详见下方「[坑 1](#坑-1windows-同时插两个-logi-bolt-接收器导致联动完全失效)」）：

1. 拔掉 Windows 上多余的 Logi Bolt 接收器，只保留 **1 个**（拔下的那枚插到 Mac 给「设备2」用）。
2. 打开 **OpenLogi**（或 **Logi Options+**）→ 点击 **添加设备** → 选择 **Logi Bolt 接收器**。
3. 长按对应设备的「设备1」切换键 3 秒至快闪，完成配对。
4. 确认 **MX Keys S** 和 **MX Master 3S** 的通道 1 都挂载在**同一个** Bolt 接收器下。

### Step 2：一键编译原生 `tv_screen_control.exe` 并验证连通性

只需 Windows 自带 `.NET Framework 4.0` 的 `csc.exe`（零外部依赖，编译产物仅约 37 KB）：

```cmd
windows\build_tv_screen_control.bat
```

脚本会自动编译并部署到 `%USERPROFILE%\.config\lgtvremote\tv_screen_control.exe`，随即执行一次只读 `status` 测试：

```text
power=on state=active elapsed=147ms ip=192.168.x.x macs=... raw={"type":"response","id":"req_1","payload":{"state":"Active","returnValue":true}}
```

同时支持手动测试切 HDMI：`%USERPROFILE%\.config\lgtvremote\tv_screen_control.exe switch 1`（或 `2`）。

### Step 3：部署 CleverSwitch 配置

1. 将 [`windows/config.yaml`](windows/config.yaml) 复制到 `%USERPROFILE%\.config\cleverswitch\config.yaml`（默认直接调用 `%USERPROFILE%\.config\lgtvremote\tv_screen_control.exe switch`，自动读取 `CLEVERSWITCH_TARGET_HOST` 环境变量，内置 1 次失败重试与毫秒级耗时日志；如需回退批处理方案也可改指 [`windows/on_switch.bat`](windows/on_switch.bat)）。
2. 如果此前用过旧键盘或双接收器，建议先删除 `%USERPROFILE%\.config\cleverswitch\device_cache.json`，让 CleverSwitch 重新干净发现设备。

> [!WARNING]
> 配置文件后缀必须为 `.yaml`（不要写成 `.yml`），且在中文 Windows 下 **文件内不能含任何非 ASCII / 中文字符**，否则 CleverSwitch `v2.2.13` 会以 GBK 解码崩溃（详见「[坑 12](#坑-12cleverswitch-v2213-在中文-windows-上读取含中文注释的-configyaml-会崩溃)」）。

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

同时鼠标切到通道 2、LG 42C4 自动切到 HDMI 2，Windows 端基础 KVM 配置完成。

### Step 6（进阶）：用 OpenLogi 把右上角「锁屏键」设为 LG 42C4 护屏 + 锁屏全能键

和 macOS 端一致，利用 Windows 版 **OpenLogi（v0.9.0+）** 的 HID++ `0x1B04` 底层 Divert 接管 `KeyLock`（`0x006F`）长短按双动作，直接调用 Step 2 编译好的原生单连接 WSS/SSAP 工具 `tv_screen_control.exe`：

* **短按锁屏键（< 0.5s）**：在**同一条 WinHTTP TLS/WebSocket 连接**内连续完成 `getPowerState` → `turnOffScreen`（兼容旧固件自动回退 `energySaving=screen_off`，**不断 HDMI 信号与音频**）+ 直接 Win32 `LockWorkStation()` 锁屏；**在 Windows 锁屏 + 黑屏状态下再次短按锁屏键**，由于 OpenLogi 走 Bolt 接收器底层 Vendor HID++ 通道（不受锁屏 Secure Desktop 拦截），仍可直接触发 `turnOnScreen` 并通过 `SetThreadExecutionState(ES_DISPLAY_REQUIRED)` 同步唤醒 Windows 显卡输出信号（全流程实测 **~150–180 ms**）；若电视已待机则自动调用免管理员原生 UDP 广播 Wake-on-LAN 开机。
* **长按锁屏键（≥ 0.5s）**：在同连接内发送 `ssap://system/turnOff` 真正待机关机（触发 LG 42C4 累计满 4 小时自动运行 **OLED 像素清理**）+ 同步 Windows 锁屏 ↔ 再次短按或长按锁屏键，通过免管理员原生 UDP 广播 Wake-on-LAN 开机并唤醒显示信号。

部署步骤：

1. **卸载或停用 Logi Options+**（OpenLogi 与 Logi Options+ 不能同时运行，否则会争抢 Bolt 接收器控制权；可在「Windows 设置 → 应用」卸载，或用管理员终端停用并禁用 `OptionsPlusUpdaterService`）。
2. **安装 OpenLogi Windows 版**：下载并安装官方 `OpenLogi-v0.9.0-windows-x86_64.msi`（当前用户级安装至 `%LOCALAPPDATA%\Programs\OpenLogi\`，无需管理员权限；后台 `openlogi-agent.exe` 会自动在 `HKCU\...\Run\OpenLogiAgent` 注册开机自启）。
3. **确认 `tv_screen_control.exe` 已就绪**（若 Step 2 已跑过 `windows\build_tv_screen_control.bat` 可跳过）。
4. **配置 `KeyLock` 长短按双动作**：先启动一次 OpenLogi 生成初始 `%USERPROFILE%\.config\openlogi\config.toml`，然后参考 [`windows/openlogi_bindings.example.toml`](windows/openlogi_bindings.example.toml) 将 `[devices."serial:<全小写序列号>".bindings.KeyLock]` 段落合并进去（**序列号必须全小写、命令中不要带双引号**，详见下方「[坑 8](#坑-8windows-openlogi-openlogi-list-输出大写序列号但-configtoml-键名必须是全小写)」「[坑 9](#坑-9openlogi-v090-在-windows-下执行含双引号的-runshellcommand-会报错-0xfffd0000)」）。
5. **重启 `openlogi-agent.exe` 并核对日志**：
   查看 `%USERPROFILE%\.local\state\openlogi\agent.YYYY-MM-DD.log`，确认出现以下记录即接管成功：

   ```text
   INFO openlogi_device::session::keyboard: keyboard key capture active index=1 keys=1 grid_keys=0 wake_rearm=true
   ```

   屏控与切 HDMI 日志统一位于 `%LOCALAPPDATA%\CleverSwitch\Logs\tv_screen_control.log`（带毫秒耗时记录、命名 `Mutex` 防连按并发、超 512KB 自动轮转）。

> [!TIP]
> 若需要在后台挂机跑 **GUI 自动化 / 截屏类任务**，可在命令末尾加 `--no-lock` 或设置环境变量 `LOCK_ON_SCREEN_OFF=0` 实现「仅关屏不锁屏」。

> [!IMPORTANT]
> 和 macOS 端一样，`short/long` 双动作需在 `config.toml` 中维护，**不要再去 OpenLogi 图形界面重选锁屏键**，否则会覆盖回单动作。

---

## 二、macOS 端配置教程（设备 2 / HDMI 2 + OpenLogi 护屏控制）

### 前置准备（macOS）

1. **[OpenLogi](https://github.com/AprilNEA/OpenLogi)**（推荐替代臃肿的 Logi Options+）：轻量级开源 Rust 工具，支持直接管理 Logi Bolt 接收器配对、键位重映射与 `short/long` 长短按双动作，可与 CleverSwitch 和谐共存。
   * 需在 **系统设置 → 隐私与安全性** 中授予 **输入监控** 与 **辅助功能** 权限（**macOS 27.3+** 中原「辅助功能 / 设备控制和数据访问」已改名并收紧为 **「系统与App保护覆盖」**，添加时务必选择 **「覆盖系统保护」**，并确保把后台代理 `/Applications/OpenLogi.app/Contents/Library/LoginItems/OpenLogi Agent.app` 也加入列表，详见「[坑 21](#坑-21macos-273-权限收紧为系统与app保护覆盖且-openlogi-customshortcut-零延迟连发吞帧)」）。
2. **[CleverSwitch](https://github.com/MikalaiBarysevich/CleverSwitch)**：通过 Homebrew 安装并设为后台服务：

   ```bash
   brew install cleverswitch
   brew services start cleverswitch
   ```

   * 同样需要给终端 / `cleverswitch` 授予 **输入监控（Input Monitoring）** 权限。
3. **`lgtvremote-cli`（`lgtv` 命令）**：用于局域网控制 LG webOS 电视（切 HDMI、开关面板 `screen-off`/`screen-on`、查询 `power-status`、Wake-on-LAN 开机）：

   ```bash
   pipx install lgtvremote-cli
   lgtv scan                  # 扫描局域网 LG 电视
   lgtv add <TV_IP>           # 添加电视 IP
   lgtv pair                  # 按电视屏幕提示输入 PIN 完成免密配对
   lgtv enrich                # 拉取有线/无线 MAC 地址，供 Wake-on-LAN 开机使用
   lgtv power-status          # 验证返回 {"power": "on", ..., "state": "Active"}
   ```

### Step 1：将键鼠的「设备2」合并到 Mac 端同一枚 Logi Bolt 接收器

相比蓝牙直连，将 MX Keys S 和 MX Master 3S 的通道 2 统一配对到插在 Mac 上的那枚 Logi Bolt 接收器，切换更快更稳，且 CleverSwitch 与 OpenLogi 共存体验更好：

1. 打开 **OpenLogi** → 点击右上角 **「+ 添加设备」** → 选择 **Bolt 接收器**（或使用免安装网页工具 [logiwebconnect.com](https://logiwebconnect.com)）。
2. 分别长按 **MX Keys S** 与 **MX Master 3S** 的「设备2」切换键 3 秒至快闪，按提示完成配对（鼠标按左右键确认，键盘输入 6 位数字配对码并回车）。
3. 配对完成后，到 **macOS 系统设置 → 蓝牙** 中「忽略」原有的蓝牙直连记录，避免蓝牙与 Bolt 串扰。
4. 用 OpenLogi CLI 核对槽位状态：

   ```bash
   /Applications/OpenLogi.app/Contents/MacOS/openlogi list
   ```

   正常应看到 `MX Keys S`（如 `slot 1`）与 `MX Master 3S`（如 `slot 2`）都在同一个 `Logi Bolt Receiver (vid=046d pid=c548)` 下。

### Step 2：部署 macOS CleverSwitch 配置与切换脚本

1. 将以下文件复制到 `~/.config/cleverswitch/` 并赋予执行权限：

   ```bash
   mkdir -p ~/.config/cleverswitch
   cp macos/config.yaml ~/.config/cleverswitch/config.yaml
   cp macos/on_switch.sh ~/.config/cleverswitch/on_switch.sh
   chmod +x ~/.config/cleverswitch/on_switch.sh
   ```

2. **刷新设备缓存并重启服务**（如果你刚从蓝牙切换到 Bolt，这一步必不可少）：

   ```bash
   rm -f ~/.config/cleverswitch/device_cache.json
   brew services restart cleverswitch
   ```

3. 查看真实日志确认两台设备已被 Bolt 模式识别：

   ```bash
   tail -n 30 ~/Library/Logs/CleverSwitch/cleverswitch.log
   ```

   看到 `Device fully discovered: 'MX Master 3S': transport=receiver, pid=0xc548` 和 `'MX KEYS S': transport=receiver, pid=0xc548` 即成功。脚本自身执行日志位于 `~/Library/Logs/CleverSwitch/on_switch.log`（自动防抖、原子锁防乱序、失败自动重试、超 512KB 自动轮转）。

### Step 3（进阶）：把右上角「锁屏键」设为 LG 42C4 护屏 + 锁屏全能键

利用 OpenLogi 的 `LongPressBinding`（短按 < 500ms / 长按 ≥ 500ms）与 [`macos/tv_screen_control.sh`](macos/tv_screen_control.sh)：

* **短按锁屏键**：单进程复用同一条 WebSocket 会话（耗时 ~`150ms`），关闭 LG 42C4 OLED 面板（`turnOffScreen`，**不断 HDMI 信号与音频**，同时兼容电视 `screen saver` 屏保状态）+ 调用 macOS 原生 `SACLockScreenImmediate()` 立即锁屏；**在锁屏状态下再次短按锁屏键**，直接触发 `turnOnScreen` 并调用 `caffeinate -u` 拉起 macOS 显示输出信号，秒亮回到密码输入界面（完全无需遥控器！）；若电视已待机/离线则在 1 秒内快检超时并自动发 Wake-on-LAN 开机。
* **长按锁屏键（≥ 0.5s）**：真正进入待机关机（`turnOff`，让 LG 42C4 累计满 4 小时后自动运行 **OLED 像素清理**）+ 同步锁定 macOS ↔ 再次长按（或短按）Wake-on-LAN 开机并拉起显示输出。

部署步骤：

1. 复制控制脚本并验证状态探测：

   ```bash
   mkdir -p ~/.config/lgtvremote
   cp macos/tv_screen_control.sh ~/.config/lgtvremote/tv_screen_control.sh
   chmod +x ~/.config/lgtvremote/tv_screen_control.sh
   ~/.config/lgtvremote/tv_screen_control.sh status
   ```

2. 参考 [`macos/openlogi_bindings.example.toml`](macos/openlogi_bindings.example.toml)，将 `KeyCalculator`、`KeyDictation`、`KeyLock`（以及可选的 `KeyScreenCapture` / 鼠标 `DpiToggle`）段落合并进 `~/.config/openlogi/config.toml` 中你对应的设备节（替换设备全小写 `serial` 和 `/Users/YOUR_USER`）。
3. 重载 OpenLogi 后台服务生效：

   ```bash
   launchctl kickstart -k "gui/$(id -u)/org.openlogi.agent.service"
   ```

> [!TIP]
> 若需要在后台挂机跑 **Computer Use / 屏幕截图类 GUI 自动化任务**（macOS 锁屏会屏蔽截屏与 GUI 注入），可在脚本顶部或命令里加 `LOCK_ON_SCREEN_OFF=0` 实现「仅关屏不锁屏」。

> [!IMPORTANT]
> `short/long` 双动作需在 `config.toml` 中维护，不要再去 OpenLogi 图形界面重选该键，否则会覆盖回单动作。

### Step 4（进阶）：macOS 后台跑 AI Agent + LG 42C4 OLED 防烧屏电源设置

如果你在 Mac Studio / Mac mini 上长期后台运行智能体（如 Mira / Orca 等）同时使用 LG 42C4 作为主屏，建议采用 **「主机永不睡眠，只快速关屏」** 策略：

```bash
# 主机与磁盘永不睡眠，无操作 3 分钟自动熄屏
sudo pmset -a sleep 0 disksleep 0 displaysleep 3
```

同时配合以下 OLED 护屏习惯：

* **macOS 端**：使用纯黑壁纸（`#000000`）、开启深色模式、自动隐藏菜单栏与程序坞（Dock），并设一个「触发角 → 将显示器置于睡眠状态」。
* **LG 42C4 电视端**：关闭「无信号背景画廊」、开启「OLED 面板保养（屏幕移动 + 调整徽标亮度：高）」；**平时不要拔电视电源**，让电视在待机期间自动完成像素清理（Pixel Cleaning）。

### Step 5（进阶）：将 MX Keys S「F5 听写键」与鼠标按键绑定到微信输入法语音输入

如果平时使用 **微信输入法（WeType）** 做语音输入（例如配合桌面外置麦克风或 DJI Mic Mini），可以用 OpenLogi 的 `short / long` 嵌套 `HoldShortcut` 把键盘 **F5 听写键（`KeyDictation`）** 做成单键双模，同时把 **MX Master 3S 滚轮下方「灵敏度切换键（`DpiToggle`）」** 也绑成一键免提说话：

1. **确认系统权限**：在 **系统设置 → 隐私与安全性 → 系统与App保护覆盖**（旧版 macOS 为「设备控制和数据访问 / 辅助功能」）中，确认已同时添加并授权 **微信输入法**（`/Library/Input Methods/WeType.app`）与 **OpenLogi Agent**（`/Applications/OpenLogi.app/Contents/Library/LoginItems/OpenLogi Agent.app`），保护级别选 **「覆盖系统保护」**；同时确认「输入监控」已开启 `OpenLogi Agent`、「麦克风」已开启微信输入法。
2. **在微信输入法中自定义非 `Fn` 组合键**：打开 **微信输入法设置 → 语音输入**，开启 **「快捷键全局生效」**，并用**左手边修饰键**录入不冲突组合键：
   * **启动语音输入**（按一下开说，按任意键结束）→ **`左⌃ 左⌥ V`**
   * **按住说话**（按住说，松手结束）→ **`左⌃ 左⌥ B`**
3. **编译原生防吞帧发键工具（macOS 27.3 必需，仅 ~33 KB）**：

   ```bash
   clang -O2 -Wall -Wextra -framework CoreGraphics -framework CoreFoundation \
     macos/send_voice_toggle.c -o ~/.config/openlogi/send_voice_toggle
   chmod 755 ~/.config/openlogi/send_voice_toggle
   ```

4. **写入 OpenLogi 配置并重载**：参考 [`macos/openlogi_bindings.example.toml`](macos/openlogi_bindings.example.toml) 合并 `KeyDictation`（短按调用 `send_voice_toggle`，长按 `HoldShortcut = "Ctrl+Alt+B"`）与鼠标 `DpiToggle`（直接原生 **`HoldShortcut = "Ctrl+Alt+V"`**，按下即触发零脚本开销），然后重载 OpenLogi 后台服务（若存在独立拉起的 `openlogi-agent` 占锁，先退出再拉起，见「[坑 21](#坑-21macos-273-权限收紧为系统与app保护覆盖且-openlogi-customshortcut-零延迟连发吞帧)」）：
   * **短按 F5 听写键（< 0.5s）** / **单击鼠标 `DpiToggle`** → 启动免提语音输入（实测按下到弹框仅 `2ms` / `0ms`）；
   * **长按住 F5 听写键（≥ 0.5s）** → 按住说话，松手即刻结束上屏。

---

## 三、实测踩坑与优化总结（共 22 条）

### 常见故障速查索引

| 遇到的问题 / 症状 | 平台 | 对应条目 |
| :--- | :---: | :--- |
| 插了两枚 Bolt 接收器后按切换键完全没反应 | Windows | [坑 1](#坑-1windows-同时插两个-logi-bolt-接收器导致联动完全失效) |
| 中文 Windows 下 CleverSwitch 启动瞬间闪退（`UnicodeDecodeError`） | Windows | [坑 12](#坑-12cleverswitch-v2213-在中文-windows-上读取含中文注释的-configyaml-会崩溃) |
| OpenLogi 界面里锁屏键仍是原生功能 / 配置不生效 | Windows | [坑 8](#坑-8windows-openlogi-openlogi-list-输出大写序列号但-configtoml-键名必须是全小写) |
| OpenLogi 执行脚本报错 `exit code: 0xfffd0000` | Windows | [坑 9](#坑-9openlogi-v090-在-windows-下执行含双引号的-runshellcommand-会报错-0xfffd0000) |
| 长按真待机关机后无法 WOL 唤醒，日志卡 `busy` 40 秒 | Windows | [坑 11](#坑-11windows-普通用户下-lgtvcliexe--poweron-无法-wol-唤醒电视且卡死-40-秒) |
| 屏控延迟高达 ~1.4 秒，或锁屏 1 分钟后唤醒显示「无信号」 | Windows | [坑 10](#坑-10windows-屏控延迟演进实测从-14s-压到-150ms且防唤醒无信号) |
| 从 macOS 切到 Windows 后，几秒钟又自动跳回 HDMI 2 | macOS | [坑 19](#坑-19macosconfigyaml-同时启用-switch--connect-时切去-windows-后几秒被拉回-hdmi-2) |
| 重复配对 Bolt 槽位一路跳到 3/4 号且界面删不掉 | macOS | [坑 14](#坑-14重复添加-bolt-设备一路跳到槽位-3--4且界面里看不到旧槽位) |
| LG Quick Start+ 待机下误判开机状态导致无法 WOL | macOS | [坑 16](#坑-16lg-quick-start-待机下-lgtv-power-可能误判而无法-wol-开机) |
| OpenLogi 听写键绑定微信输入法语音输入不生效 / 长按无反应 | macOS | [坑 20](#坑-20openlogi-听写键绑定微信输入法语音输入时外接-fn-无效与左右-option-区分陷阱) |
| 升级 macOS 27.3 后听写键长按有效、单按失效、鼠标双击偶发 | macOS | [坑 21](#坑-21macos-273-权限收紧为系统与app保护覆盖且-openlogi-customshortcut-零延迟连发吞帧) |
| 更换同型号新键盘后 OpenLogi 配置全丢、顶部键变 F1–F12 | macOS / 双端 | [坑 22](#坑-22更换同型号新键盘后-openlogi-配置全丢且新键盘默认开启-fn-锁) |

<details open>
<summary><strong>Windows 端踩坑（坑 1 ～ 坑 12）</strong></summary>

#### 坑 1：Windows 同时插两个 Logi Bolt 接收器导致联动完全失效

* **现象**：以前老款 MX Keys（Unifying `0xC52B`）+ MX Master 3S（Bolt `0xC548`）一切正常；换成 MX Keys S 后，把新送的 Bolt 接收器也插上了 Windows，结果按切换键毫无反应。
* **原因**：两枚 Bolt 接收器 PID 都是 `0xC548`。CleverSwitch 每个 PID 只支持接管 1 个接收器，日志会报：

  ```text
  WARNING ... More than one device with pid=0xC548 is connected; CleverSwitch supports one per product id and uses only the last one listed.
  ```

* **解决**：将键鼠合并配对到**同一个** Bolt 接收器，拔掉多余接收器，删除 `device_cache.json` 后重启 CleverSwitch。

#### 坑 2：MX Keys S 必须使用支持 `0x1814` 的 CleverSwitch 新版本

* **原因**：老款 MX Keys 通过 HID++ `0x1B04` 上报切换事件，而 MX Keys S 改为通过 `0x1814` 上报（CleverSwitch [Issue #102](https://github.com/MikalaiBarysevich/CleverSwitch/issues/102)）。
* **解决**：Windows 端升级至 `v2.2.13` 及以上，macOS 端使用 Homebrew 最新版本（实测 `v2.1.6+` 通过 Bolt 接收器已可正常捕获 MX Keys S 切换事件）。

#### 坑 3：`LGTVcli.exe` 失败时退出码依然是 `0`

* **现象**：实测即使传入不存在的设备名或电视返回报错，`LGTVcli.exe` 的 `%ERRORLEVEL%` 依然是 `0`，直接用 `if errorlevel 1` 永远检测不到失败。
* **解决**：[`windows/on_switch.bat`](windows/on_switch.bat) 将输出写入临时文件，通过 `findstr /C:"\"returnValue\":true"` 校验电视返回的 JSON，未命中时自动等待 1 秒重试一次；若仍失败，才将时间戳与原始报错记录到同目录 `on_switch_error.log`，并返回退出码 `1` 让 CleverSwitch 日志同步告警。

#### 坑 4：后台 Hook 中不能用 `timeout /t 1` 做重试等待

* **原因**：CleverSwitch 后台异步调用 Hook 时没有交互式标准输入，Windows 自带的 `timeout` 命令会直接报错 `ERROR: Input redirection is not supported` 并跳过等待。
* **解决**：改用 `ping -n 2 127.0.0.1 >nul` 稳定延时 1 秒，不依赖交互终端。

#### 坑 5：不要在 `.bat` 中覆盖 `%TMP%` 变量，也无需 `chcp 65001`

* 临时输出路径使用独立变量名（如 `OUTFILE`），避免覆盖系统 `%TMP%` 影响子进程。
* 脚本参数均为纯 ASCII，省略 `chcp 65001` 可减少一次 `chcp.exe` 子进程开销。
* CleverSwitch 由 `run_cleverswitch.vbs` 以隐藏窗口启动，`on_switch.bat` 与 `LGTVcli.exe` 会继承其隐藏控制台，**不会闪黑框**。

#### 坑 6：开机自启脚本展开环境变量 + 防多开

* 原始简单的 VBS 启动脚本直接拼接 `%localappdata%` 且不检查重复进程，在非标准调用环境下可能找不到路径或起多个实例争抢 HID 句柄。
* [`windows/run_cleverswitch.vbs`](windows/run_cleverswitch.vbs) 通过 `ExpandEnvironmentStrings` 显式展开路径、校验文件存在，并用 WMI 检查 `cleverswitch.exe` 是否已在运行。

#### 坑 7：关于 Hook 绑定 `SWITCH` 还是 `[SWITCH, CONNECT]` 的取舍

* 罗技无线键鼠闲置数分钟后可能休眠断连，唤醒时触发 `CONNECT`。
* **双端常开场景**（推荐 Windows 端仅 `SWITCH`）：由各自切出端发指令，不会在看其他信号源时被唤醒抢画面。
* **单端关机也能切回场景**（[`macos/config.yaml`](macos/config.yaml) 默认 `[SWITCH, CONNECT]` + [`macos/on_switch.sh`](macos/on_switch.sh) 2 秒防抖）：当 Windows 关机后从设备 1 切回 Mac，Mac 端仍可自动切回 HDMI 2；若你经常在 Mac 连着键盘的同时用电视看 HDMI 3/4，可把 `macos/config.yaml` 的 `CONNECT` 去掉，仅保留 `SWITCH`。

#### 坑 8：Windows OpenLogi `openlogi list` 输出大写序列号，但 `config.toml` 键名必须是全小写

* **现象**：照着 `openlogi list` 打印的大写序列号写了 `[devices."serial:2621ABCDEF12".bindings.KeyLock]`，结果 OpenLogi 界面里锁屏键仍是「原生功能」，按下去只进 Windows 锁屏不关电视。
* **原因**：OpenLogi 内部将物理设备序列号统一规范化为**全小写**（如 `"serial:2621abcdef12"`），而 Rust `BTreeMap` 键名区分大小写，导致大小写不一致的段落被当成两台不同设备。
* **解决**：先启动一次 OpenLogi 让它自动写入设备节，直接把 `bindings.KeyLock` 放到已生成的全小写 `"serial:xxxxxxxxxxxx"` 节下，重启 `openlogi-agent.exe` 后日志出现 `keyboard key capture active index=1 keys=1` 才算真正生效。

#### 坑 9：OpenLogi `v0.9.0` 在 Windows 下执行含双引号的 `RunShellCommand` 会报错 `0xfffd0000`

* **现象**：`agent.log` 已记录 `keyboard key → handling binding button=Lock Key action=Run Command`，但紧接着报 `script exited with an error kind="shell command" status=exit code: 0xfffd0000`。
* **原因**：OpenLogi `v0.9.0` 的 Windows 实现调用了 Rust 的 `Command::new("cmd").args(["/C", cmd])`（后续 `master` 才改成 `raw_arg`），会把 `cmd` 中所有 `"` 转义为 `\"`，导致传给 `powershell.exe -File` 的路径非法直接崩出 `-196608`（`0xfffd0000`）。
* **解决**：在 `config.toml` 的 `RunShellCommand` 中直接写**不含任何双引号**的无空格路径，如 `'C:\Users\YOUR_USER\.config\lgtvremote\tv_screen_control.exe screen'`（若用户名含空格，可把 `.exe` 放到 `C:\Tools\` 等无空格目录）。

#### 坑 10：Windows 屏控延迟演进实测（从 ~1.4s 压到 ~150ms，且防唤醒无信号）

* **四代方案同机实测耗时对比（LG 42C4 Wi-Fi）**：详见上方「[双端实测延迟对比](#双端实测延迟对比)」。
* **核心优化细节**：[`windows/tv_screen_control.cs`](windows/tv_screen_control.cs) 使用原生 `winhttp.dll` 单连接 WSS/SSAP + 零 `Regex` 字符串解析，绕过 `.NET Framework 4.0` 首次接触 `System.Net` 的 `machine.config` 开销与 `RegexOptions.Compiled` 编译开销，将 `status` 压到 **116–161 ms**、`switch` 压到 **175–189 ms**、屏控压到 **~150–180 ms**；同连接连续发送第二条 SSAP 指令仅增加 `+8–10 ms`。
* **防锁屏 1 分钟后唤醒无信号**：Windows 锁屏界面默认闲置 1 分钟会关闭显卡显示器输出信号；如果在唤醒时只给电视发 `turnOnScreen` / WOL，LG 42C4 亮屏后可能显示「无信号」。`tv_screen_control.exe` 在唤醒分支中直接 P/Invoke 调用 `kernel32.dll!SetThreadExecutionState(ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED)`（在锁屏会话中依然有效），亮屏同时立刻拉起显卡输出。

#### 坑 11：Windows 普通用户下 `LGTVcli.exe -powerOn` 无法 WOL 唤醒电视且卡死 40 秒

* **现象**：长按锁屏键将 LG 42C4 真正待机关机后，再按锁屏键无法唤醒，且日志里持续出现 `[SKIP] reason=busy` 长达 40 秒。
* **原因**：`LGTV Companion` 默认配置 `"WOL": 4`（`WOL_TYPE_AUTO`），`LGTVcli.exe` 在发送单播 WOL 前会调用 `CreateIpNetEntry2` 写临时 ARP 表——这需要**管理员权限**。在 OpenLogi 启动的普通用户进程中该调用静默失败，魔术包发不出去，且 `LGTVcli.exe` 会空等到 `PowerOnTimeOut`（40 秒）才退出；同时 `LGTV Companion` 通常只存了 Wi-Fi MAC，漏了有线 MAC。
* **解决**：最新版 [`windows/tv_screen_control.cs`](windows/tv_screen_control.cs) 使用 WinHTTP 1.1 秒连接超时快速判定离线/待机，然后通过独立的 `WolSender` 自动汇总 `LGTV Companion` 与 `lgtvremote` 中的**全部 MAC（有线 + Wi-Fi）**，绑定到电视所在子网的本地网卡，免管理员权限向子网广播、全局广播及电视 IP 的 9/7 端口连发 3 轮共 36 个 UDP 魔术包（实测 **666 ms** 发完即释放锁），秒级 WOL 唤醒。

#### 坑 12：CleverSwitch `v2.2.13` 在中文 Windows 上读取含中文注释的 `config.yaml` 会崩溃

* **现象**：修改 `%USERPROFILE%\.config\cleverswitch\config.yaml` 写入 UTF-8 中文注释后，CleverSwitch 启动瞬间退出，前台运行报错：

  ```text
  UnicodeDecodeError: 'gbk' codec can't decode byte ... in position ...: illegal multibyte sequence
  ```

* **原因**：CleverSwitch `v2.2.13` 加载 `config.yaml` 时未显式指定 `encoding="utf-8"`，在中文 Windows 上默认用 `GBK` 解码。
* **解决**：Windows 端 [`windows/config.yaml`](windows/config.yaml) 保持**纯 ASCII（仅使用英文注释）**即可。

</details>

<details open>
<summary><strong>macOS 端踩坑（坑 13 ～ 坑 22）</strong></summary>

#### 坑 13：从蓝牙切换到 Bolt 后 CleverSwitch 仍滞留旧缓存

* **现象**：键鼠改走 Bolt 接收器后，`~/.config/cleverswitch/device_cache.json` 中依然记录旧的 `slot: 255`（蓝牙）甚至已淘汰的旧款键盘，导致每次切换白发多余指令或联动不稳。
* **解决**：删除 `~/.config/cleverswitch/device_cache.json` 并执行 `brew services restart cleverswitch`，让它重新发现 Bolt 下的真实槽位。

#### 坑 14：重复添加 Bolt 设备一路跳到槽位 3 / 4，且界面里看不到旧槽位

* **原因**：重复配对同一台键盘时，旧槽位仍残留在接收器硬件里；OpenLogi 的去重逻辑（`duplicate Bolt pairing identity — keeping online slot`）会隐藏离线重复槽位，导致界面看不到也删不掉，再次配对只能继续顺延到下一个空槽位。
* **解决**：编译并运行仓库附带的 [`macos/bolt_slot_tool.c`](macos/bolt_slot_tool.c) 查看 1～6 号全部硬件槽位，按槽位号解绑僵尸记录，再重启 OpenLogi 后台服务并重新配对即可干净回到槽位 1：

  ```bash
  clang -O2 macos/bolt_slot_tool.c -framework IOKit -framework CoreFoundation -o macos/bolt_slot_tool
  ./macos/bolt_slot_tool              # 查看 1~6 号槽位真实占用
  ./macos/bolt_slot_tool unpair 3     # 解绑指定冗余槽位
  launchctl kickstart -k "gui/$(id -u)/org.openlogi.agent.service"
  ```

#### 坑 15：为什么锁屏后，短按锁屏键依然能唤醒 LG 电视？（macOS 与 Windows 共通）

* macOS 锁屏时会开启 **安全输入（Secure Event Input）**，普通系统级键盘钩子（`CGEventTap`）会被系统暂停；
* 但 OpenLogi 接管 `KeyLock`（`0x006f`）走的是 **Logi Bolt 接收器底层 HID++ `0x1B04` Divert 通道**，直接由后台持续运行的 `openlogi-agent` 读取并执行 `RunShellCommand`，因此**实测在 macOS 锁屏 + 关屏状态下再次短按锁屏键仍可直接点亮屏幕**，并停留在密码解锁界面。
* 锁屏动作直接调用 macOS 原生 `login.framework` 的 `SACLockScreenImmediate()`，比模拟 `Ctrl+Cmd+Q` 快捷键更稳、无焦点依赖。

#### 坑 16：LG Quick Start+ 待机下 `lgtv power` 可能误判而无法 WOL 开机

* **原因**：LG OLED 开启 Quick Start+ 后，电视待机期间 WebSocket 端口有时仍接受连接，`lgtv power` 会误以为电视还开着而再发一次 `turnOff`。
* **解决**：[`macos/tv_screen_control.sh`](macos/tv_screen_control.sh) 统一先调 `lgtv power-status` 读取 `getPowerState` 真实状态（精准区分 `Active` / `Screen Off` / `Standby` / `off`），再决定发 `screen-off`、`screen-on`、`off` 或 `on`（Wake-on-LAN）。

#### 坑 17：OpenLogi 中 MX Keys S 计算器键设「原生功能」在 macOS 毫无反应

* **原因**：选择「原生功能」时键盘发送标准 HID Consumer 键值 `AL Calculator`，Windows 原生响应但 **macOS 原生会直接忽略**。
* **解决**：在 OpenLogi 中将该键改绑为 **打开应用 → `/System/Applications/Calculator.app`**（或 `RunShellCommand` 执行 `open -a Calculator`）。

#### 坑 18：CleverSwitch 默认 Hook 超时（5s）小于 `lgtv` WebSocket 超时（10s），且日志位置不同

* **超时**：`cleverswitch` 默认 5 秒强制杀掉 Hook；电视刚唤醒或 Wi-Fi 抖动时 `lgtv` 可能超过 5 秒，需在 `config.yaml` 中将 `timeout` 设为 `12`。
* **日志路径**：macOS 上 Homebrew plist 指向的 `/opt/homebrew/var/log/cleverswitch.log` 通常为空，真实主日志在 `~/Library/Logs/CleverSwitch/cleverswitch.log`；切换脚本与屏控脚本日志分别在同目录的 `on_switch.log` 与 `tv_screen_control.log`。

#### 坑 19：`macos/config.yaml` 同时启用 `SWITCH + CONNECT` 时，切去 Windows 后几秒被拉回 HDMI 2

* **现象**：从 macOS 按「设备1」切到 Windows 后，键鼠已留在设备 1，LG 42C4 先切到了 HDMI 1，但隔 1~2 秒又莫名自动跳回 HDMI 2。
* **原因**：CleverSwitch 内部用 2 线程 `ThreadPoolExecutor` 并发执行 Hook。当键盘在 Mac 端刚唤醒并按下「设备1」或快速来回切换时，`CONNECT (HDMI 2)` 与 `SWITCH (HDMI 1)` 并发触发；只要 `CONNECT` 晚几毫秒写入 `latest_token` 或排在锁后执行，就会在 `HDMI 1` 完成后再补发一次 `HDMI 2`。
* **解决（二选一）**：
  1. **保留 `CONNECT` 但消除竞态（已内置于最新版 [`macos/on_switch.sh`](macos/on_switch.sh)）**：`switch -> 1` 立即记录 `last_switch_out` 时间戳；`connect` 触发后先让步 `0.15s` 并在拿锁前后两次校验，只要 3 秒内刚发生过 `switch -> 1` 就直接跳过（既堵住并发竞态，又不影响快速反悔切回，且比原 `0.5s` 让步提速 350ms）。
  2. **最彻底极简方案**：若 Windows 与 Mac 通常都开机，可直接从 `~/.config/cleverswitch/config.yaml` 删掉 `- CONNECT`，仅保留 `SWITCH`（与 Windows 端对称，彻底零重连干扰），再运行 `brew services restart cleverswitch`。

#### 坑 20：OpenLogi 听写键绑定微信输入法语音输入时，外接 `Fn` 无效与左右 `Option` 区分陷阱

* **现象 1（默认 `Fn` / `Fn + Space` 无效）**：微信输入法默认语音快捷键为 `Fn` 与 `Fn + Space`（macOS keyCode `63`），但 MX Keys S 的 `Fn` 为键盘本地硬件修饰键，不向 macOS 发送 keyCode `63`，OpenLogi 也无法模拟苹果 `Fn` 键。
* **现象 2（录成 `右⌥ B` 后长按听写键无反应）**：微信输入法底层按精确物理 `keyCode` 数组匹配快捷键，**严格区分左 `Option`（`58`）与右 `Option`（`61`）**；而 OpenLogi 的 `CustomShortcut` / `HoldShortcut` 中的 `Ctrl` / `Alt` 统一发送左 `Ctrl`（`59`）与左 `Option`（`58`）。若在微信输入法中误用右手按出 `右⌥ B`，OpenLogi 发送 `Alt+B` 将无法命中。
* **现象 3（找不到辅助功能或 `WeType.app`）**：微信输入法全局语音快捷键需开启辅助功能权限；macOS 26/27 已陆续将该项改名为 **「设备控制和数据访问」** / **「系统与App保护覆盖」**，且输入法本体位于 `/Library/Input Methods/WeType.app`（不在 `/Applications`）。
* **解决**：在微信输入法语音设置中开启「快捷键全局生效」，统一用**左手边**修饰键录入 **`左⌃ 左⌥ V`**（启动语音输入）和 **`左⌃ 左⌥ B`**（按住说话），即可与 OpenLogi 完美匹配（macOS 27.3 下短按与鼠标防吞帧写法见下方「[坑 21](#坑-21macos-273-权限收紧为系统与app保护覆盖且-openlogi-customshortcut-零延迟连发吞帧)」）。*(注：MX Master 3S 滚轮下方 `DpiToggle` 原厂为防误触硬微动，按压克数偏重属正常物理手感，追求轻脆手感可改绑至侧键 `Forward` 的 `long` 动作。)*

#### 坑 21：macOS 27.3 权限收紧为「系统与App保护覆盖」，且 OpenLogi `CustomShortcut` 零延迟连发吞帧

* **现象**：升级 **macOS 27.3** 后，OpenLogi 触发脚本的锁屏键/背光键与打开计算器键仍正常，但绑定到微信输入法语音输入的键盘听写键与鼠标 `DpiToggle` 全部失灵；重授权限后出现极反直觉的现象——**长按听写键（`HoldShortcut = "Ctrl+Alt+B"`）每次都能弹框，单按听写键与单击鼠标 `DpiToggle`（`CustomShortcut = "Ctrl+Alt+V"`）却没反应，双击鼠标反而偶尔能弹**。
* **两层根因**：
  1. **macOS 27.3 权限拆分与老进程未刷新**：macOS 27.3 将原「设备控制和数据访问 / 辅助功能」拆分为 **「系统与App保护覆盖」**（`ACCESSIBILITY`），需给实际发键的嵌套代理 `/Applications/OpenLogi.app/Contents/Library/LoginItems/OpenLogi Agent.app` 与 `/Library/Input Methods/WeType.app` 明确移除重加并选择 **「覆盖系统保护」**，随后**必须重启仍停留在授权前的旧 `WeType` 进程**（以及若存在 GUI 独立拉起的 `openlogi-agent` 占着 `agent.lock`，直接 `launchctl kickstart` 会撞锁退出，需先 `kill` 旧进程再拉起）。
  2. **`virtual_keyboard.rs` 零延迟 4 帧连发被吞**：核对 OpenLogi `v0.9.0` 源码发现，`CustomShortcut` 调用 `Keyboard::tap()` 在**几十微秒内（0ms 间隔）**连续发送 4 帧虚拟 HID 报告（同时按修饰键 → 按 `V` → 松 `V` → 同时松修饰键），在 macOS 27.3 的 DriverKit 键盘驱动（`BatchInterval = 1ms`）与微信输入法 `ShortcutKeyMonitor` 中极易被合并丢帧；而 `HoldShortcut` 调用 `hold_keys()` 逐键独立上报且随物理按压天然保持几十～几百毫秒，因此 100% 稳定。
* **解决与实测延迟边界**：
  1. **鼠标 `DpiToggle`**：直接将 `CustomShortcut = "Ctrl+Alt+V"` 改为原生 **`HoldShortcut = "Ctrl+Alt+V"`**（按下瞬间 `0ms` 逐键触发、手指自然松开即释放，零脚本开销）。
  2. **键盘听写键短按 `KeyDictation.short`**：编译仓库附带的 [`macos/send_voice_toggle.c`](macos/send_voice_toggle.c) 至 `~/.config/openlogi/send_voice_toggle`，以标准 `CGEventPost(kCGHIDEventTap)` 逐键发送 `左⌃(59)` → `左⌥(58)` → `V(9)`（按下与松开独立带毫秒间隔）。
  3. **4 轮实测最低稳定边界（LG 42C4 120Hz，单帧 8.3ms）**：

     | 档位 (`mod_ms` / `hold_ms`) | 按下到弹框延迟 | 总执行耗时 | 实测结果 |
     | :--- | :---: | :---: | :--- |
     | `0ms / 0ms` | `0ms` | `< 1ms` | 大部分成功，偶发漏 1 次（触及下限） |
     | `0ms / 1ms` | `0ms` | `1ms` | **10+ 次全中**（实测物理极限，只要 `V Down/Up` 有 `1ms` 间隔即不撞车） |
     | **`1ms / 2ms`（固化默认）** | **`2ms`** | **`6ms`** | **10+ 次全中**（小于 120Hz 单帧 `8.3ms`，兼顾 CPU 高负载抖动余量） |
     | `2ms / 5ms` | `4ms` | `13ms` | **10/10 全中** |

#### 坑 22：更换同型号新键盘后 OpenLogi 配置“全丢”，且新键盘默认开启 Fn 锁

* **现象**：更换了一把全新的同型号 MX Keys S 后，重新配对到 Bolt 接收器发现原先所有按键绑定全部消失，且部分顶部功能键按下去没反应。
* **原因与解决**：
  1. **按序列号隔离配置**：OpenLogi 按硬件全小写序列号（`serial:xxxxxxxxxxxx`）索引绑定，换新键盘后旧绑定仍完整保存在 `~/.config/openlogi/config.toml.backup.1` 中；只需把旧序列号下的 `[devices."serial:<旧序列号>".bindings.*]` 段落迁到新全小写序列号下并重载服务即可无损恢复（**Windows 端若同步换绑新键盘，也需同样替换序列号**）。
  2. **刷新 CleverSwitch 缓存**：同型号新旧键盘固件特性索引可能存在细微差异，换新键盘后建议删除 `~/.config/cleverswitch/device_cache.json` 并重启 CleverSwitch 重新完整发现设备。
  3. **检查新键盘 Fn 锁状态**：可用 `openlogi api fn-lock --device "<设备ID>"` 检查；若新键盘处于 `fn_lock = true`（顶部行默认输出标准 `F1–F12`），按一下键盘上的 **`Fn + Esc`** 关闭 Fn 锁即可恢复听写/背光/截屏等功能键直出。

</details>

---

## 备选与进阶

* **Windows 使用 Python `lgtv` CLI 替代 LGTV Companion**：如果你更习惯使用 `lgtvremote`（`lgtv.exe`），可将 [`windows/on_switch_lgtv.bat`](windows/on_switch_lgtv.bat) 重命名为 `on_switch.bat` 使用（脚本直接调用 `PATH` 中的 `lgtv`，不硬编码 Python 版本目录）。
* **macOS 截屏键绑定 Snapzy 区域截屏 + 长按录屏**：OpenLogi 图形界面不支持按键录制 `Shift + 数字键`，可直接在自定义快捷键输入框手动键入 `Cmd+Shift+4`，或在 `config.toml` 中参考 [`macos/openlogi_bindings.example.toml`](macos/openlogi_bindings.example.toml) 配置 `short`（`Cmd+Shift+4`）+ `long`（`Cmd+Shift+5`）实现短按截屏、长按录屏。
* **免按键边缘切换（Edge Switch）**：CleverSwitch `v2.2.13+` 原生支持在 `config.yaml` 中开启 `edge_switch`（按住修饰键将鼠标推到屏幕边缘触发切换，并同样会触发 Hook 脚本），可按需参考官方 `config.example.yaml` 启用。

---

<div align="center">

**致谢开源社区**：[CleverSwitch](https://github.com/MikalaiBarysevich/CleverSwitch) · [OpenLogi](https://github.com/AprilNEA/OpenLogi) · [LGTV Companion](https://github.com/JPersson77/LGTVCompanion) · [lgtvremote-cli](https://pypi.org/project/lgtvremote-cli/)

基于 [MIT License](LICENSE) 开源 · 欢迎 Star 与提 Issue 交流双端桌面与 OLED 护屏经验

</div>
