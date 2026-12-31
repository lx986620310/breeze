# Breeze

> 安静、从容地散热 —— 面向 Windows 的极简风扇与水泵控制软件。

Breeze 以 Apple 人机界面指南为设计基准：清晰的层级、克制的色彩、柔和的圆角与半透明质感，把复杂的温控曲线收进一个不打扰人的窗口里。底层基于开源的 [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)，直接读写主板 Super I/O / EC 的风扇与水泵接口。

![Breeze 主界面](docs/preview.png)

## 功能

- **一目了然的总览**：CPU 温度大字号读数、温度走势、每个通道的实时占空比与 RPM。
- **四种模式**：静音 / 自动 / 性能 / 手动；拖动任意通道滑块即可无缝切入手动微调。
- **可拖拽温控曲线**：温度（30–100°C）→ 占空比（0–100%），平滑贝塞尔曲线，支持静音、均衡、性能预设，并可为风扇与水泵分别设置。
- **水泵与高温安全兜底**（不可绕过）：
  - 水泵最低转速默认 60%，手动设为 0% 也会被拉回下限；
  - 达到临界温度（默认 85°C）时全部通道立即 100%，并带 5°C 回差；
  - 温度达到 75°C 时自动提升水泵转速；
  - 传感器失联超过 8 秒立即全速保护；
  - 退出程序、点击「立即恢复」或发生异常时自动交还主板 / BIOS 默认控制。
- **浅色 / 深色 / 跟随系统**主题，自定义窗口标题栏与 macOS 风格窗口控制。
- **演示模式**：没有硬件或不想改动真实风扇时，可用内置热模型体验全部功能。

## 快速开始

### 直接运行（需要 Windows 10/11）

1. 安装 [.NET 9 桌面运行时](https://dotnet.microsoft.com/download/dotnet/9.0)（若尚未安装）。
2. 下载或克隆本仓库，执行：

```powershell
dotnet run --project src/Breeze -c Release
```

3. 首次控制真实硬件时，点击窗口内「**以管理员身份启用硬件**」——WinRing0 驱动需要管理员权限才能加载。

> 若系统提示缺少 `WinRing0x64.sys` 或被安全软件拦截，请以管理员身份运行，并允许该驱动加载。这与 FanControl、HWiNFO 等工具的要求一致。

### 从源码构建

```powershell
dotnet build Breeze.sln -c Release
dotnet run --project tests/Breeze.SelfCheck -c Release   # 运行曲线与安全策略自检
```

## 支持的硬件

LibreHardwareMonitor 支持大多数台式机主板的 Super I/O（Nuvoton / ITE / Fintek）与嵌入式控制器风扇接口，包括华硕、微星、技嘉、华擎等常见主板，以及部分 USB 风扇控制器。水泵接口通常标记为 `AIO_PUMP`、`W_PUMP` 或 `Water Pump`，Breeze 会自动识别并施加安全下限。

笔记本、部分品牌机以及仅支持厂商私有协议的 RGB/风扇集线器可能无法通过标准 Super I/O 控制；此时 Breeze 会自动回退到演示模式并给出说明。

## 设计说明

| 原则 | 体现 |
| --- | --- |
| 清晰 (Clarity) | 大字号温度与占空比、精确 RPM、状态文案直白 |
| 顺从 (Deference) | 无多余边框与装饰，设置隐藏在侧边栏，内容优先 |
| 层次 (Depth) | 柔和投影、圆角卡片、系统配色动态切换 |
| 安全 (Safety) | 所有保护策略在控制引擎层强制执行，UI 无法越过 |

## 目录结构

```
src/Breeze/
├── Controls/       CurveEditor（可拖拽曲线）、Sparkline（温度走势）
├── Converters/     WPF 值转换器
├── Hardware/       IHardwareBridge、LibreHardwareBridge、SimulationBridge
├── Models/         FanCurve、SafetyPolicy、AppSettings、ChannelInfo
├── Services/       ControlEngine（温控与安全循环）、SettingsStore、StartupHelper
├── Themes/         Light.xaml、Dark.xaml、Controls.xaml
└── ViewModels/     MainViewModel、ChannelViewModel
tests/Breeze.SelfCheck/   曲线与安全策略自检
```

## 安全提示

风扇与水泵控制直接影响散热。**不要将水泵下限设为 30% 后长期高负载运行**，也不建议关闭高温全速保护。Breeze 在每次控制周期内都会重新校验安全策略；如果你发现温度异常升高，请立即点击「安全保护 → 立即恢复」或直接退出程序，控制权会立刻交还主板。

设置保存在 `%LOCALAPPDATA%\Breeze\settings.json`。

## 许可证

MIT © [lx986620310](https://github.com/lx986620310)
