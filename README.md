# WinSeasonFX

Lightweight native **Windows 10/11** desktop seasonal & holiday ambient overlay (.NET 9 WPF, 60 FPS hardware-accelerated, click-through system tray app).

轻量级原生 **Windows 桌面季节与节日特效**托盘小工具（.NET 9 WPF 硬件加速，60 FPS 丝滑渲染，完全鼠标穿透，不抢焦点）。

## Features / 功能亮点

- **自动按季节与节日切换 (`auto` 默认)**：内置农历日历，精准匹配：
  - 🏮 **新春佳节**（农历腊月廿三 ～ 正月十五）
  - 🎄 **圣诞节**（12 月 18 日 ～ 12 月 26 日）
  - 🎃 **万圣节**（10 月 24 日 ～ 11 月 2 日）
  - 🌸 **春日樱花**（3–5 月）/ 🌟 **夏夜萤火**（6–8 月）/ 🍁 **秋日落叶**（9–11 月）/ ❄️ **冬季飘雪**（12–2 月）
- **屏幕四角装饰 & 任务栏顶边实时积雪**：雪花/花瓣/落叶落到 Windows 任务栏上沿时会自动平滑堆积，圣诞主题附带闪烁彩灯。
- **主题联动鼠标特效**：鼠标移动粒子拖尾、左键点击涟漪与粒子绽放、光标划过雪花微风扰动。
- **两种显示层级**：托盘右键可随时切换 **全屏穿透层（所有窗口之上）** 或 **仅桌面底层（不遮挡工作窗口）**。
- **开箱即用**：系统托盘右键切主题、调密度/速度、开关各项特效、支持开机自启。

## Build & Run / 编译运行

Requires [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) on Windows 10/11:

```powershell
git clone https://github.com/r0si/WinSeasonFX.git
cd WinSeasonFX
dotnet build -c Release
.\bin\Release\net9.0-windows\WinSeasonFX.exe
```

## License

MIT
