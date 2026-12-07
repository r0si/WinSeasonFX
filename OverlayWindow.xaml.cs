using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace WinSeasonFX;

public partial class OverlayWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const int WM_DPICHANGED = 0x02E0;
    private static readonly IntPtr HWND_BOTTOM = new(1);
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    private readonly SnowSettings _settings;
    private readonly Forms.Screen _screen;
    private IntPtr _hwnd;

    public OverlayWindow(SnowSettings settings, Forms.Screen screen)
    {
        _settings = settings;
        _screen = screen;
        InitializeComponent();
        Canvas.BindSettings(settings);
        SyncBounds();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLong(_hwnd, GWL_EXSTYLE);
        SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

        var source = HwndSource.FromHwnd(_hwnd);
        source?.AddHook(WndProc);
        SyncBounds();
        ApplyLayerMode();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_DPICHANGED)
        {
            Dispatcher.BeginInvoke(SyncBounds);
        }
        if (msg == WM_WINDOWPOSCHANGING && !_settings.Topmost && lParam != IntPtr.Zero)
        {
            var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            pos.hwndInsertAfter = HWND_BOTTOM;
            Marshal.StructureToPtr(pos, lParam, false);
        }
        return IntPtr.Zero;
    }

    public void ApplyLayerMode()
    {
        Topmost = _settings.Topmost;
        Opacity = Math.Clamp(_settings.Opacity, 0.2, 1.0);
        if (_hwnd != IntPtr.Zero)
        {
            SetWindowPos(
                _hwnd,
                _settings.Topmost ? HWND_TOPMOST : HWND_BOTTOM,
                0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        Visibility = _settings.Enabled ? Visibility.Visible : Visibility.Hidden;
        Canvas.NotifySettingsChanged();
    }

    public void TriggerEasterEgg() => Canvas.TriggerEasterEgg();

    public void SyncBounds()
    {
        var wa = _screen.WorkingArea;
        double scale = 1.0;
        if (_hwnd != IntPtr.Zero)
        {
            uint dpi = GetDpiForWindow(_hwnd);
            if (dpi > 0) scale = dpi / 96.0;
        }
        else if (_screen.Primary)
        {
            var primary = SystemParameters.WorkArea;
            Left = primary.Left;
            Top = primary.Top;
            Width = primary.Width;
            Height = primary.Height;
            return;
        }
        Left = wa.Left / scale;
        Top = wa.Top / scale;
        Width = wa.Width / scale;
        Height = wa.Height / scale;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            SyncBounds();
            Canvas.NotifySettingsChanged();
        });
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        base.OnClosed(e);
    }
}
