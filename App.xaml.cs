using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace WinSeasonFX;

public partial class App : System.Windows.Application
{
    private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegName = "WinSeasonFX";
    private const string ShowSettingsEventName = "WinSeasonFX_ShowSettings_Event";

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static volatile bool IsSessionPaused;
    private static DateTime _lastBalloonDate = DateTime.MinValue;
    private static App? _instance;

    private Mutex? _mutex;
    private EventWaitHandle? _showSettingsEvent;
    private volatile bool _exiting;
    private SnowSettings _settings = null!;
    private readonly List<OverlayWindow> _overlays = new();
    private SettingsWindow? _settingsWindow;
    private Forms.NotifyIcon _tray = null!;
    private DispatcherTimer? _weatherTimer;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = this;

        bool isVerifyMode = e.Args.Length >= 2 && e.Args[0].Equals("--verify-ui", StringComparison.OrdinalIgnoreCase);
        if (!isVerifyMode)
        {
            _mutex = new Mutex(true, "WinSeasonFX_SingleInstance", out bool createdNew);
            if (!createdNew)
            {
                // Wake up the existing tray instance's Settings Center instead of silently exiting!
                try
                {
                    using var evt = EventWaitHandle.OpenExisting(ShowSettingsEventName);
                    evt.Set();
                }
                catch { }
                Shutdown();
                return;
            }

            _showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName);
            var ipcThread = new Thread(() =>
            {
                while (!_exiting)
                {
                    try
                    {
                        if (_showSettingsEvent.WaitOne(1000) && !_exiting)
                            Dispatcher.BeginInvoke(OpenSettingsWindow);
                    }
                    catch { break; }
                }
            })
            {
                IsBackground = true,
                Name = "WinSeasonFX_IPC",
            };
            ipcThread.Start();
        }

        DispatcherUnhandledException += (_, args) =>
        {
            LogDiag($"DispatcherUnhandledException: {args.Exception}");
            args.Handled = true;
        };

        _settings = SnowSettings.Load();
        if (isVerifyMode)
        {
            RunUiVerificationRender(e.Args[1]);
            Shutdown();
            return;
        }

        LogDiag($"Startup v{SnowSettings.AppVersion}: Enabled={_settings.Enabled}, Theme={_settings.Theme}, Cursor={_settings.CursorStyle} ({_settings.CursorScale}x, ani={_settings.AnimatedCursors}), Monitor={_settings.MonitorMode}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => ThemeCursorManager.Restore();

        // Crash-safe cursor self-healing if a prior process was force-killed
        ThemeCursorManager.RecoverIfCrashed(_settings.CustomCursor, _settings.CursorStyle);

        RebuildOverlays();
        SyncCursorSkin();
        InitTrayIcon();

        // Periodic weather refresh when Theme == "weather"
        _weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        _weatherTimer.Tick += async (_, _) => await RefreshWeatherIfNeeded();
        _weatherTimer.Start();
        _ = RefreshWeatherIfNeeded();

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;
        LogDiag("Tray icon and services initialized (zero global hotkeys).");

        if (e.Args.Any(a => a.Equals("--open-settings", StringComparison.OrdinalIgnoreCase)))
            OpenSettingsWindow();
        if (e.Args.Any(a => a.Equals("--trigger-egg", StringComparison.OrdinalIgnoreCase)))
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => TriggerEasterEgg());
    }

    private void RunUiVerificationRender(string outDir)
    {
        try
        {
            System.IO.Directory.CreateDirectory(outDir);

            // 1. Render SettingsWindow UI (expanded height to verify all sections top-to-bottom)
            var sw = new SettingsWindow(_settings, () => { }, () => { }, _ => { }, IsAutoStartEnabled, _ => { });
            sw.Height = 1120;
            sw.ShowInTaskbar = false;
            sw.Left = -2000;
            sw.Show();
            sw.UpdateLayout();
            var rtb1 = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)Math.Ceiling(sw.ActualWidth), (int)Math.Ceiling(sw.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            rtb1.Render(sw);
            SavePng(rtb1, System.IO.Path.Combine(outDir, "verify_settings_ui.png"));
            sw.Close();

            // 2. Render Overlay + Active Window Top-Edge Snow Drift + Winter Aurora Easter Egg
            RenderScenePng(outDir, "verify_winter_window_drift.png", "winter", new Rect(220, 210, 760, 420));

            // 3. Render Christmas Sleigh & Gift Boxes Easter Egg
            RenderScenePng(outDir, "verify_christmas_egg.png", "christmas", new Rect(220, 260, 760, 380));
        }
        catch (Exception ex)
        {
            LogDiag($"RunUiVerificationRender error: {ex}");
        }
    }

    private void RenderScenePng(string outDir, string fileName, string theme, Rect mockWin)
    {
        const int w = 1280, h = 760;
        var grid = new System.Windows.Controls.Grid { Width = w, Height = h, Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 24, 40)) };

        // Mock foreground application window so we can visually verify exact top-edge snow alignment!
        var mockBorder = new System.Windows.Controls.Border
        {
            Width = mockWin.Width,
            Height = mockWin.Height,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = System.Windows.VerticalAlignment.Top,
            Margin = new Thickness(mockWin.Left, mockWin.Top, 0, 0),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 36, 52)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(78, 96, 130)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Child = new System.Windows.Controls.TextBlock
            {
                Text = "Mock Active Window (Top Edge Alignment Check)",
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 198, 224)),
                Margin = new Thickness(14, 10, 0, 0),
                FontSize = 13,
            },
        };
        grid.Children.Add(mockBorder);

        var canvas = new SnowCanvas { Width = w, Height = h };
        canvas.BindSettings(_settings);
        canvas.SeedVerificationScene(w, h, theme, mockWin);
        grid.Children.Add(canvas);

        grid.Measure(new System.Windows.Size(w, h));
        grid.Arrange(new Rect(0, 0, w, h));
        grid.UpdateLayout();

        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(grid);
        SavePng(rtb, System.IO.Path.Combine(outDir, fileName));
    }

    private static void SavePng(System.Windows.Media.Imaging.BitmapSource src, string path)
    {
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(src));
        using var fs = System.IO.File.Create(path);
        enc.Save(fs);
    }

    private async Task RefreshWeatherIfNeeded()
    {
        if (_settings.Theme != "weather") return;
        await WeatherThemeService.RefreshAsync(_settings.WeatherCity);
        Dispatcher.Invoke(() =>
        {
            foreach (var ov in _overlays) ov.ApplyLayerMode();
            SyncCursorSkin();
            RebuildMenu();
        });
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(RebuildOverlays);
    }

    private string _appliedMonitorMode = "";

    private void RebuildOverlays()
    {
        foreach (var ov in _overlays) ov.Close();
        _overlays.Clear();

        var all = Forms.Screen.AllScreens;
        var primary = Forms.Screen.PrimaryScreen ?? all[0];
        Forms.Screen[] screens = _settings.MonitorMode switch
        {
            "primary" => [primary],
            "secondary" => all.Where(s => !s.Primary).ToArray() is { Length: > 0 } sec ? sec : [primary],
            _ => all,
        };
        _appliedMonitorMode = _settings.MonitorMode;

        foreach (var screen in screens)
        {
            var ov = new OverlayWindow(_settings, screen);
            ov.Show();
            ov.ApplyLayerMode();
            _overlays.Add(ov);
        }
    }

    public static void LogDiag(string msg)
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinSeasonFX");
            System.IO.Directory.CreateDirectory(dir);
            var logPath = System.IO.Path.Combine(dir, "debug.log");
            // Cap debug.log at 512 KB via simple rotation so long-running autostart never bloats disk
            var fi = new System.IO.FileInfo(logPath);
            if (fi.Exists && fi.Length > 512 * 1024)
            {
                var bakPath = System.IO.Path.Combine(dir, "debug.old.log");
                System.IO.File.Copy(logPath, bakPath, overwrite: true);
                System.IO.File.WriteAllText(logPath, "");
            }
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
        }
        catch { }
    }

    public static void NotifyHolidayGreeting(string holidayName)
    {
        if (_lastBalloonDate == DateTime.Today) return;
        _lastBalloonDate = DateTime.Today;
        _instance?.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                _instance._tray?.ShowBalloonTip(
                    4500,
                    $"🎉 今日{holidayName}",
                    $"WinSeasonFX 祝你{holidayName}愉快！已为你点亮专属节日彩蛋 ✨",
                    Forms.ToolTipIcon.None);
            }
            catch { }
        });
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            IsSessionPaused = true;
            LogDiag("Session locked (Win+L): rendering paused (0% CPU/GPU).");
        }
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
        {
            IsSessionPaused = false;
            LogDiag("Session unlocked: resuming rendering & syncing cursor skin.");
            Dispatcher.BeginInvoke(() =>
            {
                SyncCursorSkin();
                foreach (var ov in _overlays) ov.Canvas.InvalidateVisual();
            });
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            IsSessionPaused = true;
            LogDiag("System suspending: rendering paused.");
        }
        else if (e.Mode == PowerModes.Resume)
        {
            IsSessionPaused = false;
            LogDiag("System resumed from sleep: syncing cursor & weather.");
            Dispatcher.BeginInvoke(async () =>
            {
                SyncCursorSkin();
                await RefreshWeatherIfNeeded();
                foreach (var ov in _overlays) ov.ApplyLayerMode();
            });
        }
    }

    private void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        ThemeCursorManager.Restore(force: true);
    }

    private void InitTrayIcon()
    {
        _tray = new Forms.NotifyIcon
        {
            Icon = CreateSnowflakeIcon(),
            Visible = true,
            Text = "WinSeasonFX - Windows 季节桌面与光标特效",
            ContextMenuStrip = BuildMenu(),
        };
        _tray.DoubleClick += (_, _) => OpenSettingsWindow();
    }

    private void OpenSettingsWindow()
    {
        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.SyncControlsFromSettings();
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_settings, ApplyAndSave, ApplyLiveVisuals, TriggerEasterEgg, IsAutoStartEnabled, SetAutoStart);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private Forms.ContextMenuStrip BuildMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        string effective = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now, WeatherThemeService.CurrentWeatherTheme, _settings.DayNightAuto);

        var openSettings = new Forms.ToolStripMenuItem("⚙️ 打开可视化设置中心...");
        openSettings.Font = new Font(openSettings.Font, System.Drawing.FontStyle.Bold);
        openSettings.Click += (_, _) => OpenSettingsWindow();
        menu.Items.Add(openSettings);

        var header = new Forms.ToolStripMenuItem($"当前效果：{ThemeResolver.LabelOf(effective)}") { Enabled = false };
        menu.Items.Add(header);
        menu.Items.Add(new Forms.ToolStripSeparator());

        // Theme submenu
        var themeMenu = new Forms.ToolStripMenuItem("切换桌面主题");
        foreach (var (id, icon, name, _) in ThemeResolver.AllThemes)
        {
            var item = new Forms.ToolStripMenuItem($"{icon} {name}") { Checked = _settings.Theme == id };
            string capturedId = id;
            item.Click += async (_, _) =>
            {
                _settings.Theme = capturedId;
                _settings.Enabled = true;
                if (capturedId == "weather") await WeatherThemeService.RefreshAsync(_settings.WeatherCity, force: true);
                ApplyAndSave();
            };
            themeMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(themeMenu);

        // Cursor submenu
        var cursorMenu = new Forms.ToolStripMenuItem("鼠标光标皮肤（独立生效）");
        foreach (var (id, icon, name) in ThemeCursorManager.CursorStyles)
        {
            var item = new Forms.ToolStripMenuItem($"{icon} {name}")
            {
                Checked = _settings.CustomCursor && _settings.CursorStyle == id,
            };
            string sid = id;
            item.Click += (_, _) =>
            {
                _settings.CustomCursor = true;
                _settings.CursorStyle = sid;
                ApplyAndSave();
            };
            cursorMenu.DropDownItems.Add(item);
        }
        cursorMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
        var offCursor = new Forms.ToolStripMenuItem("关闭（恢复 Windows 默认）")
        {
            Checked = !_settings.CustomCursor || _settings.CursorStyle == "off",
        };
        offCursor.Click += (_, _) =>
        {
            _settings.CustomCursor = false;
            _settings.CursorStyle = "off";
            ApplyAndSave();
        };
        cursorMenu.DropDownItems.Add(offCursor);
        menu.Items.Add(cursorMenu);

        // Layer mode submenu
        var modeMenu = new Forms.ToolStripMenuItem("显示层级");
        var topmostItem = new Forms.ToolStripMenuItem("全屏穿透层（在所有窗口之上）") { Checked = _settings.Topmost };
        topmostItem.Click += (_, _) => { _settings.Topmost = true; ApplyAndSave(); };
        var desktopItem = new Forms.ToolStripMenuItem("仅桌面底层（不盖住工作窗口）") { Checked = !_settings.Topmost };
        desktopItem.Click += (_, _) => { _settings.Topmost = false; ApplyAndSave(); };
        modeMenu.DropDownItems.Add(topmostItem);
        modeMenu.DropDownItems.Add(desktopItem);
        menu.Items.Add(modeMenu);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var toggleItem = new Forms.ToolStripMenuItem(_settings.Enabled ? "暂停桌面飘雪/节日特效" : "开启桌面飘雪/节日特效");
        toggleItem.Click += (_, _) => { _settings.Enabled = !_settings.Enabled; ApplyAndSave(); };
        menu.Items.Add(toggleItem);

        // 9-theme Easter egg quick submenu in tray too!
        var eggMenu = new Forms.ToolStripMenuItem("🎉 播放节日彩蛋");
        foreach (var (eggId, eggLabel) in EasterEggRenderer.AllEggOptions)
        {
            var sub = new Forms.ToolStripMenuItem(eggLabel);
            string capturedEgg = eggId;
            sub.Click += (_, _) => TriggerEasterEgg(capturedEgg);
            eggMenu.DropDownItems.Add(sub);
        }
        menu.Items.Add(eggMenu);

        var startupItem = new Forms.ToolStripMenuItem("开机自动启动") { Checked = IsAutoStartEnabled() };
        startupItem.Click += (_, _) => { SetAutoStart(!IsAutoStartEnabled()); RebuildMenu(); };
        menu.Items.Add(startupItem);

        var updateItem = new Forms.ToolStripMenuItem($"🔍 检查更新 (v{SnowSettings.AppVersion})");
        updateItem.Click += async (_, _) =>
        {
            var info = await UpdateCheckService.CheckAsync();
            if (info.HasUpdate)
            {
                if (System.Windows.MessageBox.Show($"{info.Message}\n\n是否前往 GitHub Releases 下载？", "WinSeasonFX 更新", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                    UpdateCheckService.OpenUrl(info.ReleaseUrl);
            }
            else
            {
                _tray.ShowBalloonTip(3000, "WinSeasonFX", info.Message, Forms.ToolTipIcon.Info);
            }
        };
        menu.Items.Add(updateItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var exitItem = new Forms.ToolStripMenuItem("退出");
        exitItem.Click += (_, _) =>
        {
            ThemeCursorManager.Restore();
            _tray.Visible = false;
            _tray.Dispose();
            foreach (var ov in _overlays) ov.Close();
            _settingsWindow?.Close();
            Shutdown();
        };
        menu.Items.Add(exitItem);

        return menu;
    }

    private void RebuildMenu()
    {
        var old = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = BuildMenu();
        old?.Dispose();
    }

    public void TriggerEasterEgg(string? themeOverride = null)
    {
        if (!_settings.Enabled)
        {
            _settings.Enabled = true;
            ApplyAndSave();
            _settingsWindow?.SyncControlsFromSettings();
        }
        foreach (var ov in _overlays) ov.TriggerEasterEgg(themeOverride);
        string effective = string.IsNullOrEmpty(themeOverride) || themeOverride == "current"
            ? ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now, WeatherThemeService.CurrentWeatherTheme, _settings.DayNightAuto)
            : themeOverride;
        LogDiag($"Easter egg triggered: {effective} ({EasterEggRenderer.LabelOf(effective)})");
    }

    private void SyncCursorSkin()
    {
        string effective = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now, WeatherThemeService.CurrentWeatherTheme, _settings.DayNightAuto);
        ThemeCursorManager.Apply(effective, _settings.CustomCursor, _settings.CursorStyle, _settings.CursorScale, _settings.CustomCursorFolder, _settings.AnimatedCursors);
    }

    private void ApplyLiveVisuals()
    {
        foreach (var ov in _overlays)
        {
            ov.Opacity = Math.Clamp(_settings.Opacity, 0.2, 1.0);
            ov.Canvas.NotifySettingsChanged();
        }
    }

    private void ApplyAndSave()
    {
        _settings.Save();
        if (_appliedMonitorMode != _settings.MonitorMode) RebuildOverlays();
        else foreach (var ov in _overlays) ov.ApplyLayerMode();
        SyncCursorSkin();
        RebuildMenu();
    }

    private static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegPath, false);
            return key?.GetValue(AppRegName) is string s && !string.IsNullOrEmpty(s);
        }
        catch { return false; }
    }

    private static void SetAutoStart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegPath, true);
            if (key == null) return;
            if (enable)
            {
                string? exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe)) key.SetValue(AppRegName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(AppRegName, false);
            }
        }
        catch { }
    }

    private static Icon CreateSnowflakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bg = new SolidBrush(Color.FromArgb(240, 24, 56, 104));
            g.FillEllipse(bg, 2, 2, 28, 28);
            using var pen = new Pen(Color.FromArgb(255, 220, 240, 255), 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI / 3.0;
                g.DrawLine(pen, 16, 16, 16 + (float)(Math.Cos(a) * 10), 16 + (float)(Math.Sin(a) * 10));
            }
        }
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        _showSettingsEvent?.Set();
        _showSettingsEvent?.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionEnding -= OnSessionEnding;
        _weatherTimer?.Stop();
        ThemeCursorManager.Restore();
        if (_tray != null)
        {
            var icon = _tray.Icon;
            _tray.Visible = false;
            _tray.Dispose();
            icon?.Dispose();
        }
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
