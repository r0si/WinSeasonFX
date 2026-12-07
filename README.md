# WinSeasonFX v2.0

Lightweight native **Windows 10/11** desktop seasonal, weather & cursor skin tray app (.NET 9 WPF, 60 FPS hardware-accelerated, click-through overlay, independent 11-state system cursor engine).

轻量级原生 **Windows 桌面季节/天气特效与高级鼠标指针皮肤**托盘小工具（.NET 9 WPF 硬件加速，完全鼠标穿透不抢焦点，光标皮肤与桌面特效完全解耦，可独立开关）。

## What's New in v2.0 / 核心功能亮点

### 1. 独立全态 Windows 鼠标指针皮肤引擎（11 态覆盖 + 外部包导入）
- **完全独立运行**：关闭桌面飘雪时，鼠标指针皮肤依然可单独保持开启；退出或关闭时自动恢复 Windows 默认指针。
- **全 11 态光标接管**：覆盖默认箭头、链接悬停（不再是普通小手）、文本输入 `I-Beam`、等待旋转、后台繁忙、精准十字、禁止符号以及四向缩放箭头。
- **内置高颜值皮肤**：
  - 🍉 **西瓜片 (Watermelon Slice)**：斜角鲜红西瓜切片箭头 + 咬一口缺口配金色闪星悬停指针 + 西瓜柱文本光标
  - 💎 **水晶棱镜 (Afterglow Crystal)**：冰蓝/紫粉多面体折射水晶 + 菱形微光悬停指针
  - ❄️ 冬季冰晶 / 🎄 圣诞红金 / 🎃 万圣幽紫 / 🌸 樱花水晶 / 🌟 夏夜萤光 / 🍁 秋日琥珀 / 🏮 新春琉璃 / 🌧️ 细雨冰蓝 / 🌌 星空深蓝（均支持「随主题自动切换」）
- **光标大小缩放**：支持 `1.0x / 1.25x / 1.5x` 实时无损矢量重绘，适配高分屏。
- **外部 `.cur` / `.ani` 光标包导入**：可直接选择从光标精灵等网站下载的光标文件夹，自动识别并应用到系统对应状态。

### 2. Win11 云母可视化设置中心
- 双击系统托盘图标或右键点击「⚙️ 打开设置中心…」即可打开 **Win11 Mica / 暗黑毛玻璃**风格设置面板。
- 内置实时光标预览画廊、主题网格卡片、密度/速度/透明度滑块、天气城市设置及所有开关项。

### 3. 实时天气联动 + 9 大视觉主题
- **🌦️ 实时天气 (`weather`)**：免 API Key（基于 `wttr.in`），支持自动定位或手动输入城市名，每 30 分钟自动同步：
  - 下雨 → **🌧️ 细雨绵绵 (`rain`)**（斜风细雨 + 任务栏水波涟漪）
  - 下雪 → **❄️ 冬季飘雪 (`winter`)**（旋转六角冰晶雪花 + 四角霜花 + 双层任务栏积雪）
  - 晴夜 → **🌌 璀璨星空 (`starry`)**（闪烁星河 + 随机流星划过）
  - 其余晴朗/多云天气自动回落至当前季节或节日主题
- **📅 自动季节与节日 (`auto`)**：内置中国农历日历，精准匹配新春佳节、圣诞节、万圣节及春夏秋冬四季。

### 4. 智能体验与多屏支持
- **🖥️ 多显示器独立覆盖**：自动为每块连接屏幕按各自 DPI 独立渲染覆盖层，支持托盘/设置随时开关。
- **🎮 全屏智能暂停**：运行全屏游戏、全屏视频或 PPT 演示时自动暂停渲染（基于 `SHQueryUserNotificationState`），零干扰、零帧率损耗。
- **🔋 笔记本电池省电模式**：使用电池供电时自动降帧至 ~30 FPS，插电即恢复 60 FPS。
- **⌨️ 全局快捷键**：任意界面按 **`Ctrl + Alt + S`** 一键开关桌面特效。

## Download / 直接下载

前往 [Releases](https://github.com/r0si/WinSeasonFX/releases) 下载单文件便携版 `WinSeasonFX.exe`（需 Windows 10/11 及 [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0)），双击即用，无需安装。

## Build from Source / 源码编译

Requires [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) on Windows 10/11:

```powershell
git clone https://github.com/r0si/WinSeasonFX.git
cd WinSeasonFX
dotnet build -c Release
.\bin\Release\net9.0-windows\WinSeasonFX.exe
```

Publish single-file portable executable:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publish\win-x64
```

## License

MIT
