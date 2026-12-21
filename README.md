# GearDock

GearDock 是一个基于 C#、.NET 10 和 WPF 开发的 Windows 桌面助手，**主要用于个人自用**。

最初的需求是在桌面上统一查看鼠标、耳机和手柄的剩余电量。后来加了每日游戏提醒，后续也会根据日常需要整合其他便捷功能。设备适配以我手头的硬件为主，具体支持情况见下方的设备表。

## 当前功能

- **外设状态**　在「设置 → 显示设备」勾选设备。默认显示毒蝰 V3 Pro。每 60 秒自动检测，也可以手动刷新。已选设备断开后仍保留。
- **桌面组件**　默认锁定在主屏右上角。右键取消「锁定位置」后可以拖动。没有选中设备且没有待启动游戏时，组件自动隐藏。
- **系统托盘**　单击图标让组件前置 6 秒，组件隐藏时会打开设置。右键可以刷新、打开设置、重置到主屏或退出。关闭设置窗口后程序继续运行。
- **游戏提醒**　默认关闭。在「设置 → 游戏提醒 → 管理游戏提醒」中启用，选择游戏 EXE 或从运行中的程序添加。支持改名、暂停、移除和手动标记完成。无需选中外设就能使用。

## 界面预览

以下截图由 GearDock 的 WPF 窗口渲染，设备读数和游戏记录使用演示数据。桌面组件下方的渐变背景用于展示透明效果。

<img src="docs/images/widget.png" width="320" alt="桌面组件显示三台设备的电量和今日待启动的游戏">

<details>
<summary>显示设备与游戏提醒设置</summary>

<img src="docs/images/settings.png" width="420" alt="按品牌选择要显示的设备">
<img src="docs/images/games.png" width="420" alt="设置每日重置时间、提醒时间和游戏列表">

</details>

## 构建与运行

开发环境为 Windows 11 和 .NET 10 SDK。在仓库根目录执行以下命令，首次构建需要还原 NuGet 依赖。

> **首次启动会修改当前用户的开机启动项。** 全新安装默认开启「随 Windows 启动」。如果只需要编译和测试，可以跳过 `dotnet run`。从旧版升级时，请先退出旧程序，直接从准备长期使用的目录启动新版。

```powershell
dotnet build GearDock.slnx
dotnet test GearDock.slnx
dotnet run --project src/GearDock
```

在根目录执行以下命令生成本地发布目录。

```powershell
dotnet publish src/GearDock -c Release -o artifacts/GearDock
```

在 Windows x64 上运行发布版需要安装 x64 版 .NET 10 Windows Desktop Runtime。启动 `artifacts/GearDock/GearDock.exe`，移动时保留同目录下的 DLL 和 JSON 文件。更换路径后，在「设置 → 常规」检查「随 Windows 启动」，必要时重新开启以更新路径。

## 项目结构与技术栈

应用使用 WPF/XAML 构建界面，CommunityToolkit.Mvvm 负责属性通知和命令，HidSharp 用于 HID 设备枚举和通信。托盘使用 Windows Forms 的 `NotifyIcon`，测试使用 xUnit。

| 入口 | 职责 |
| --- | --- |
| [App.xaml.cs](src/GearDock/App.xaml.cs) | 单实例、配置初始化、窗口生命周期、定时刷新和托盘联动 |
| [DeviceDiscovery.cs](src/GearDock/DeviceDiscovery.cs) / [DeviceCatalog.cs](src/GearDock/DeviceCatalog.cs) | 发现设备、合并接口、保存选择、分配电量读取器 |
| [Razer](src/GearDock/Razer) / [SteelSeries](src/GearDock/SteelSeries) / [Sony](src/GearDock/Sony) | 各品牌的设备通信与报文解析 |
| [BatteryReading.cs](src/GearDock/BatteryReading.cs) / [BatteryViewModel.cs](src/GearDock/BatteryViewModel.cs) | 统一读数、连接状态、提示文字和颜色 |
| [MainWindow.xaml.cs](src/GearDock/MainWindow.xaml.cs) / [DesktopHost.cs](src/GearDock/DesktopHost.cs) | 组件渲染、拖动、桌面层级和窗口恢复 |
| [SettingsWindow.xaml](src/GearDock/SettingsWindow.xaml) / [GameSettingsWindow.xaml](src/GearDock/GameSettingsWindow.xaml) | 常规、设备选择和游戏提醒设置 |
| [Games](src/GearDock/Games) | 进程检测、周期计算、完成记录和提醒去重 |
| [SettingsMigration.cs](src/GearDock/SettingsMigration.cs) / [StartupSettings.cs](src/GearDock/StartupSettings.cs) | 旧配置导入、开机启动偏好和注册表读写 |
| [GearDock.Tests](tests/GearDock.Tests) | 协议、设备合并、桌面行为、配置迁移和游戏提醒测试 |

### 启动与桌面组件

`App.OnStartup` 先通过会话内命名事件 `Local\GearDock.ShowWidget` 判断是否已有实例。再次启动会通知已有实例显示组件，然后退出。首个实例先导入旧配置，再创建设备与游戏服务、托盘、组件和定时器。

组件使用独立工具窗口。切换虚拟桌面后，如果 Windows 持续隐藏窗口，[VisibilityGuard](src/GearDock/VisibilityGuard.cs) 会限制重建频率。重建时保留设备、游戏服务和托盘。设置窗口独立于组件，避免随旧组件一起关闭。

### 设备检测与读数

打开设置、手动刷新或定时刷新都会触发检测。雷蛇和赛睿设备通过 Windows PnP 枚举，按物理设备合并复合接口。DualSense 通过 HID 枚举，按配对标识摘要合并 USB 与蓝牙连接，优先使用 USB。

下表中的实机记录来自项目此前的验证。协议解析测试只能覆盖给定报文。

| 设备 | VID / PID | 实现与实机记录 |
| --- | --- | --- |
| Razer Viper V3 Pro | `1532` / `00C0`、`00C1` | 有线优先，读取失败后尝试无线接收器。无线接收器已实测。 |
| SteelSeries Arctis Nova Pro Wireless | `1038` / `12E0`、`12E5` | 通过基站查询耳机。已验证 `12E0` 的耳机离线报文，`12E5` 未实机验证。 |
| Sony DualSense / DualSense Edge | `054C` / `0CE6`、`0DF2` | 普通版 USB 已实测，蓝牙和 Edge 未实机验证。 |
| 其他可识别的雷蛇、赛睿设备 | `1532`、`1038` | 仅显示系统接入状态。接收器或基站接入不代表无线设备在线。 |

- 毒蝰通过 Windows HID 功能报告分别查询电量和充电状态。鼠标休眠时可先移动鼠标，再手动刷新。只读到电量时会保留百分比。
- Nova 基站使用 `06 B0` 查询。状态字节为 1 表示耳机离线，2 或 8 表示充电或在线。读数按 0 到 8 档换算，不包含基站的备用电池。
- DualSense 读取 USB 或蓝牙输入报告，按电量分档中值估算，满电显示 100%。设备仅配对、被独占或配对信息不可读时可能无法检测。
- 托盘按毒蝰、Nova、DualSense 的顺序选取已勾选且支持电量的设备。没有符合条件的设备时，仍尝试读取毒蝰。组件在电量不高于 20% 时显示橙色，充电时优先显示蓝色。

### 游戏提醒的判定规则

[GameMonitor](src/GearDock/Games/GameMonitor.cs) 每 15 秒检查当前 Windows 会话中的游戏进程。[GameReminderService](src/GearDock/Games/GameReminderService.cs) 按本地时间计算周期，默认 04:00 重置、20:00 汇总提醒。提醒时间早于重置时间时，安排在次日凌晨。

- 优先匹配完整 EXE 路径。无法读取进程路径或仅保存了文件名时，只对配置中唯一的同名 EXE 按名称匹配，其他目录下的同名程序也可能触发。
- 检测到运行就记为完成。跨重置时间持续运行的游戏会计入新周期。程序无法判断账号登录、签到或任务进度，短暂启动或组件未运行期间已退出的游戏可能漏记。
- 每个周期最多发送一次汇总通知。错过提醒时间后，在同周期再次运行时会补发仍未完成的项目。Windows 通知设置会影响实际显示。

## 数据存储与升级

配置位于当前用户的 `%LOCALAPPDATA%\GearDock\`。其中包含本机设备标识和游戏路径，请勿将个人配置提交到仓库。

| 文件 | 内容 |
| --- | --- |
| `devices.json` | 已选设备的标识和名称 |
| `placement.json` | 桌面组件位置和锁定状态 |
| `game-reminders.json` | 游戏名称、路径、开关、重置与提醒时间、完成与通知记录 |

从 `DeviceControlCenter` 升级时，程序从同级旧目录复制上述文件，保留原件，已有的 GearDock 文件优先。单个文件复制失败不会阻止其他文件导入，下次启动会重试缺失项。导入完成后用 `.settings-imported` 标记，之后删除单个配置文件不会重新导入旧数据。

开机启动使用 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `GearDock` 值。初始化标记为 `HKCU\Software\GearDock\StartupInitialized`。旧版在应用内关闭过自启动时，新版保留关闭状态。识别到原版 EXE 的启动项时，先写入新路径，再移除旧项。无法识别的命令保留原样。

如果曾在 Windows「启动应用」中单独禁用旧程序，升级后请检查 GearDock 的系统开关。应用内的设置只控制注册表启动项。

## 开发与维护

1. 接手前先读 [AGENTS.md](AGENTS.md)。修改界面时参考[界面设计规范](docs/design-style.md)。
2. 新增外设时，先确定稳定的设备标识和连接方式，再接入发现、分组和读数逻辑。将报文解析与硬件访问分开，补充有效、截断、离线及异常报文测试。记录具体实测型号和连接方式。
3. 新增独立功能时，可参考游戏提醒模块，分开处理状态、持久化和界面，在应用入口管理启动与停止。无需依赖设备选择的功能，应覆盖未选择外设的场景。
4. 提交前运行构建和测试。涉及窗口、托盘或 HID 的改动，还需在 Windows 上验证相应行为，并注明未实测的部分。

## 参考资料

- 雷蛇协议参考 [OpenRazer](https://github.com/openrazer/openrazer) 和 [viper-tray](https://github.com/damianyoko/viper-tray)。
- 赛睿协议参考 [HeadsetControl 的 Nova Pro Wireless 实现](https://github.com/Sapd/HeadsetControl/blob/master/lib/devices/steelseries_arctis_nova_pro_wireless.hpp) 和 [steelseries-battery](https://github.com/lucas-v-s/steelseries-battery)。
- 手柄电量换算参考 [Linux hid-playstation 驱动](https://codebrowser.dev/linux/linux/drivers/hid/hid-playstation.c.html)。
- 品牌标志来自 Simple Icons，具体来源见[品牌标志](docs/design-style.md#品牌标志)。
