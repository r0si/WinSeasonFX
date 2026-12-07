# WinSeasonFX v3.1

Lightweight native **Windows 10/11** desktop seasonal, weather, audio-reactive, holiday Easter egg & animated cursor skin tray app (.NET 9 WPF, 60 FPS zero-GC hardware-accelerated, click-through overlay, independent 11-state `.ani` system cursor engine).

轻量级原生 **Windows 桌面季节/天气/音乐律动/节日彩蛋与动态鼠标指针皮肤**托盘小工具（.NET 9 WPF 零 GC 硬件加速，完全鼠标穿透不抢焦点，光标皮肤与桌面特效完全解耦，可独立开关）。

## What's New in v3.1 / 核心功能亮点

### 0. 🎉 9 大主题专属节日彩蛋（`Ctrl + Alt + E` 随时触发 / 定时偶发）
- 🎄 **圣诞节**：圣诞老人驯鹿雪橇飞跃夜空 + 礼物盒掉落
- 🏮 **新春佳节**：5 波多色新春烟花盛放 + 红包雨
- 🎃 **万圣节**：满月女巫扫帚掠过 + 发光魔法南瓜
- ❄️ **冬季飘雪**：极地极光幕布（Aurora Borealis）+ 巨型冰晶雪花
- 🌌 **静谧星夜**：英仙座流星雨（11 颗连发流星）
- 🌧️ **细雨涟漪**：远空柔闪雷光 + 雨后梦幻彩虹弧
- 🌸 **春日樱花**：浪漫樱吹雪旋风
- 🌟 **夏夜萤火**：萤火虫星河漩涡
- 🍁 **秋日落叶**：金秋旋风枫叶雨
- **节日当天自动触发**：在除夕、春节、元宵、端午、七夕、中秋、元旦、情人节、万圣夜、冬至、平安夜、圣诞节、跨年夜当天，启动软件后自动触发一次欢迎彩蛋，并在节日当天每隔十余分钟惊喜偶发一次；平日保持清爽不打扰，同时可随时按 **`Ctrl + Alt + E`** 或点击按钮手动触发当前主题彩蛋。

### 1. 内置 RIFF `.ani` 动态光标引擎（全 11 态覆盖 + 独立运行）
- **真正会动的系统指针**：纯 C# 内置 RIFF `.ani` 编码器，自动生成 12 帧旋转等待/后台繁忙光环与 8 帧呼吸闪烁悬停光标（西瓜闪星 / 水晶光晕），并本地缓存秒切。
- **完全独立运行**：关闭桌面飘雪时，鼠标指针皮肤依然可单独保持开启；退出或关闭时自动恢复 Windows 默认指针。
- **全 11 态覆盖 + 倍率缩放 + 外部导入**：支持 `1.0x / 1.25x / 1.5x` 矢量缩放，以及导入外部 `.cur / .ani` 光标文件夹。

### 2. 活动窗口顶边积雪 & 昼夜自动切换
- **🪟 活动窗口顶边积雪**：通过 DWM 实时追踪当前置顶窗口上边缘，雪花/花瓣会轻轻落在浏览器、编辑器等窗口标题栏上积起来；移动、切换或最小化窗口时，积雪顺势飘散落下。
- **🌙 昼夜自动切换**：自动模式下 19:00–06:00 自动过渡至**静谧星夜**（夏季保持夏夜萤火），同时完整保留春节、圣诞、万圣等节日主题。
- **✨ 可选鼠标点击特效**：支持粒子绽放 + 涟漪 / 仅轻柔涟漪 / 关闭。

### 3. WASAPI 系统音频律动极光（零依赖、免麦克风权限）
- 直接读取 Windows Core Audio 渲染峰值电平（`IAudioMeterInformation`）：听歌或看视频时，星空与萤火虫亮度、微风节拍以及任务栏底部极光光带随音乐律动自然呼吸。

### 4. 零 GC 渲染优化 + 多屏热插拔 & DPI 自适应
- **零 GC 缓存渲染**：冻结缓存所有画笔、画刷与调色板，多屏 4K 60 FPS 下 CPU 与内存抖动极低。
- **灵活多屏模式**：支持「全部显示器 / 仅主显示器 / 仅副显示器」，监听显示器热插拔与 DPI 变化自动无缝适配。
- **防打扰与快捷键**：全屏游戏/视频/PPT 自动暂停、电池省电降帧至 ~30 FPS、全局快捷键 **`Ctrl + Alt + S`** 一键开关。

### 5. Win11 云母设置中心 & 自动更新 / CI 发布
- 双击托盘图标打开 **Win11 Mica** 可视化设置中心，内置**检查 GitHub 最新版本**按钮。
- 仓库内置 GitHub Actions 工作流（`.github/workflows/release.yml`），推送 `v*` 标签自动发布轻量单文件版（Lite）与免运行库独立版（Standalone）。

## Download / 直接下载

前往 [Releases](https://github.com/r0si/WinSeasonFX/releases) 下载：
- `WinSeasonFX-win-x64-lite.exe`（轻量单文件版，约 270 KB，需 [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0)）
- `WinSeasonFX-win-x64-standalone.exe`（独立单文件版，零依赖双击即用）

## Build from Source / 源码编译

Requires [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) on Windows 10/11:

```powershell
git clone https://github.com/r0si/WinSeasonFX.git
cd WinSeasonFX
dotnet build -c Release
.\bin\Release\net9.0-windows\WinSeasonFX.exe
```

## License

MIT
