using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace WinSeasonFX;

public partial class App : System.Windows.Application
{
    private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegName = "WinSeasonFX";

    private Mutex? _mutex;
    private SnowSettings _settings = null!;
    private OverlayWindow _overlay = null!;
    private Forms.NotifyIcon _tray = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, "WinSeasonFX_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            LogDiag($"DispatcherUnhandledException: {args.Exception}");
            args.Handled = true;
        };

        _settings = SnowSettings.Load();
        LogDiag($"Startup: Enabled={_settings.Enabled}, Theme={_settings.Theme}, Topmost={_settings.Topmost}, CustomCursor={_settings.CustomCursor}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => ThemeCursorManager.Restore();
        _overlay = new OverlayWindow(_settings);
        _overlay.Show();
        _overlay.ApplyLayerMode();
        LogDiag($"Overlay shown: Left={_overlay.Left}, Top={_overlay.Top}, W={_overlay.Width}, H={_overlay.Height}, Vis={_overlay.Visibility}, CanvasW={_overlay.Canvas.ActualWidth}, CanvasH={_overlay.Canvas.ActualHeight}");
        SyncCursorSkin();

        InitTrayIcon();
        LogDiag("Tray icon initialized.");
    }

    public static void LogDiag(string msg)
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinSeasonFX");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "debug.log"), $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
        }
        catch { }
    }

    private void InitTrayIcon()
    {
        _tray = new Forms.NotifyIcon
        {
            Icon = CreateSnowflakeIcon(),
            Visible = true,
            Text = "WinSeasonFX - Windows 季节桌面特效",
            ContextMenuStrip = BuildMenu(),
        };
        _tray.DoubleClick += (_, _) =>
        {
            _settings.Enabled = !_settings.Enabled;
            ApplyAndSave();
        };
    }

    private Forms.ContextMenuStrip BuildMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        string effective = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now);

        var header = new Forms.ToolStripMenuItem($"当前效果：{ThemeResolver.LabelOf(effective)}") { Enabled = false };
        menu.Items.Add(header);
        menu.Items.Add(new Forms.ToolStripSeparator());

        // Theme submenu
        var themeMenu = new Forms.ToolStripMenuItem("切换主题");
        foreach (var (id, label) in ThemeResolver.AllThemes)
        {
            var item = new Forms.ToolStripMenuItem(label) { Checked = _settings.Theme == id };
            string capturedId = id;
            item.Click += (_, _) =>
            {
                _settings.Theme = capturedId;
                _settings.Enabled = true;
                ApplyAndSave();
            };
            themeMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(themeMenu);

        // Layer mode submenu
        var modeMenu = new Forms.ToolStripMenuItem("显示层级");
        var topmostItem = new Forms.ToolStripMenuItem("全屏穿透层（在所有窗口之上）") { Checked = _settings.Topmost };
        topmostItem.Click += (_, _) => { _settings.Topmost = true; ApplyAndSave(); };
        var desktopItem = new Forms.ToolStripMenuItem("仅桌面底层（不盖住工作窗口）") { Checked = !_settings.Topmost };
        desktopItem.Click += (_, _) => { _settings.Topmost = false; ApplyAndSave(); };
        modeMenu.DropDownItems.Add(topmostItem);
        modeMenu.DropDownItems.Add(desktopItem);
        menu.Items.Add(modeMenu);

        // Density submenu
        var densityMenu = new Forms.ToolStripMenuItem("粒子密度");
        foreach (var (name, val) in new[] { ("轻柔 (60)", 60), ("标准 (100)", 100), ("鹅毛大雪 (160)", 160) })
        {
            var item = new Forms.ToolStripMenuItem(name) { Checked = _settings.Density == val };
            int v = val;
            item.Click += (_, _) => { _settings.Density = v; ApplyAndSave(); };
            densityMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(densityMenu);

        // Speed submenu
        var speedMenu = new Forms.ToolStripMenuItem("飘落速度");
        foreach (var (name, val) in new[] { ("柔和 (0.6x)", 0.6), ("标准 (1.0x)", 1.0), ("轻快 (1.5x)", 1.5) })
        {
            var item = new Forms.ToolStripMenuItem(name) { Checked = Math.Abs(_settings.Speed - val) < 0.05 };
            double v = val;
            item.Click += (_, _) => { _settings.Speed = v; ApplyAndSave(); };
            speedMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(speedMenu);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var cornersItem = new Forms.ToolStripMenuItem("屏幕四角冰霜/节日装饰") { Checked = _settings.ShowCorners };
        cornersItem.Click += (_, _) => { _settings.ShowCorners = !_settings.ShowCorners; ApplyAndSave(); };
        menu.Items.Add(cornersItem);

        var driftItem = new Forms.ToolStripMenuItem("任务栏顶边积雪/彩灯") { Checked = _settings.ShowTaskbarDrift };
        driftItem.Click += (_, _) => { _settings.ShowTaskbarDrift = !_settings.ShowTaskbarDrift; ApplyAndSave(); };
        menu.Items.Add(driftItem);

        var cursorMenu = new Forms.ToolStripMenuItem("鼠标光标皮肤（独立生效）");
        foreach (var (styleId, styleName) in new[]
        {
            ("watermelon", "🍉 西瓜片 (Watermelon Slice)"),
            ("crystal", "💎 水晶余晖 (Afterglow Crystal)"),
            ("winter", "❄️ 冰晶雪花"),
            ("sakura", "🌸 樱花粉晶"),
            ("christmas", "🎄 圣诞红金"),
            ("halloween", "🎃 万圣幽紫"),
            ("lunar", "🏮 新春赤金"),
            ("theme", "✨ 跟随当前季节主题"),
            ("off", "关闭（恢复 Windows 默认）"),
        })
        {
            var item = new Forms.ToolStripMenuItem(styleName)
            {
                Checked = (!_settings.CustomCursor && styleId == "off") || (_settings.CustomCursor && _settings.CursorStyle == styleId),
            };
            string sid = styleId;
            item.Click += (_, _) =>
            {
                if (sid == "off")
                {
                    _settings.CustomCursor = false;
                    _settings.CursorStyle = "off";
                }
                else
                {
                    _settings.CustomCursor = true;
                    _settings.CursorStyle = sid;
                }
                ApplyAndSave();
            };
            cursorMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(cursorMenu);

        var toggleItem = new Forms.ToolStripMenuItem(_settings.Enabled ? "暂停桌面飘雪/节日特效" : "开启桌面飘雪/节日特效");
        toggleItem.Click += (_, _) => { _settings.Enabled = !_settings.Enabled; ApplyAndSave(); };
        menu.Items.Add(toggleItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var startupItem = new Forms.ToolStripMenuItem("开机自动启动") { Checked = IsAutoStartEnabled() };
        startupItem.Click += (_, _) =>
        {
            SetAutoStart(!IsAutoStartEnabled());
            RebuildMenu();
        };
        menu.Items.Add(startupItem);

        var exitItem = new Forms.ToolStripMenuItem("退出");
        exitItem.Click += (_, _) =>
        {
            ThemeCursorManager.Restore();
            _tray.Visible = false;
            _tray.Dispose();
            _overlay.Close();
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

    private void SyncCursorSkin()
    {
        string effective = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now);
        // Cursor skin works independently even when desktop seasonal overlay is paused
        ThemeCursorManager.Apply(effective, _settings.CustomCursor, _settings.CursorStyle);
    }

    private void ApplyAndSave()
    {
        _settings.Save();
        _overlay.ApplyLayerMode();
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
            using var bg = new SolidBrush(Color.FromArgb(230, 30, 58, 96));
            g.FillEllipse(bg, 2, 2, 28, 28);
            using var pen = new Pen(Color.FromArgb(255, 200, 232, 255), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI / 3.0;
                float x2 = 16 + (float)(Math.Cos(a) * 10);
                float y2 = 16 + (float)(Math.Sin(a) * 10);
                g.DrawLine(pen, 16, 16, x2, y2);
            }
        }
        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ThemeCursorManager.Restore();
        _tray?.Dispose();
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}

