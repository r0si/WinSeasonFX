# WinSeasonFX v3.2

Lightweight native **Windows 10/11** desktop seasonal, weather, audio-reactive, holiday Easter egg & animated cursor skin tray app (.NET 9 WPF, 60 FPS zero-GC hardware-accelerated, click-through overlay, independent 11-state `.ani` system cursor engine, **zero global hotkey occupation**).

轻量级原生 **Windows 桌面季节/天气/音乐律动/节日彩蛋与动态鼠标指针皮肤**托盘小工具（.NET 9 WPF 零 GC 硬件加速，完全鼠标穿透不抢焦点，**零全局快捷键占用**，光标皮肤与桌面特效完全解耦，可独立开关）。

## What's New in v3.2 / 核心功能亮点

### 1. 🎉 9 大主题专属节日彩蛋 + 任意点播 + 专属生日/纪念日
- 🎄 **圣诞节**：圣诞老人驯鹿雪橇飞跃夜空 + 礼物盒掉落
- 🏮 **新春佳节**：5 波多色新春烟花盛放 + 红包雨
- 🎃 **万圣节**：满月女巫扫帚掠过 + 发光魔法南瓜
- ❄️ **冬季飘雪**：极地极光幕布（Aurora Borealis）+ 巨型冰晶雪花
- 🌌 **静谧星夜**：英仙座流星雨（11 颗连发流星）
- 🌧️ **细雨涟漪**：远空柔闪雷光 + 雨后梦幻彩虹弧
- 🌸 **春日樱花**：浪漫樱吹雪旋风
- 🌟 **夏夜萤火**：萤火虫星河漩涡
- 🍁 **秋日落叶**：金秋旋风枫叶雨
- **20+ 法定/传统节日 + 专属纪念日**：内置除夕、春节、元宵、清明、端午、七夕、中秋、重阳、复活节、感恩节、平安夜、圣诞节等精准日历，并支持填入**个人生日或纪念日 (`MM-DD`)**；当天首开自动播放欢迎彩蛋 + 弹出托盘祝福气泡，并在节日当天每隔十余分钟惊喜偶发一次；设置中心与托盘菜单均可随时点播任意一种彩蛋。

### 2. 内置 RIFF `.ani` 动态光标引擎（全 11 态覆盖 + 强杀自愈）
- **真正会动的系统指针**：纯 C# 内置 RIFF `.ani` 编码器，自动生成 12 帧旋转等待/后台繁忙光环与 8 帧呼吸闪烁悬停光标（西瓜闪星 / 水晶光晕）。
- **完全独立运行 & 强杀自愈**：关闭桌面飘雪时，鼠标指针皮肤依然可单独保持开启；内置崩溃/强杀标记自检与关机保护，绝不残留异常指针。
- **全 11 态覆盖 + 倍率缩放 + 外部导入**：支持 `1.0x / 1.25x / 1.5x` 矢量缩放，以及导入外部 `.cur / .ani` 光标文件夹。

### 3. 壁纸宿主层挂载（免疫 `Win + D`）+ 锁屏零功耗休眠
- **免疫 `Win + D` 显示桌面**：切换为「桌面底层模式」时自动挂载至 Windows Shell 桌面宿主层，按 `Win + D` 显示桌面也不会被隐藏。
- **锁屏零功耗 & 睡眠自愈**：`Win + L` 锁屏或电脑睡眠期间完全挂起渲染循环（0% CPU/GPU），解锁/唤醒后自动恢复光标与天气同步。
- **零快捷键冲突 & 重复启动唤起**：不注册任何全局快捷键；后台已运行时再次双击 `WinSeasonFX.exe` 会自动唤起可视化设置中心。

### 4. WASAPI 系统音频律动 & 活动窗口顶边积雪
- **🪟 活动窗口顶边积雪**：DWM 实时追踪当前活动窗口上沿（完美兼容多屏混合 DPI），雪花/花瓣轻轻积在窗口标题栏上，拖动或最小化时顺势飘散。
- **🎵 系统音频律动极光**：免麦克风权限读取系统输出峰值，放歌时任务栏底部极光与星光随节拍自然呼吸。

## Download / 直接下载

前往 [Releases](https://github.com/r0si/WinSeasonFX/releases) 下载：
- `WinSeasonFX-win-x64-lite.exe`（轻量单文件版，约 320 KB，需 [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0)）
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
