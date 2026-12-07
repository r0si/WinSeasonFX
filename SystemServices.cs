using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace WinSeasonFX;

/// <summary>
/// Detects fullscreen apps (games/videos/PPT) and battery power status.
/// </summary>
public static class SystemStateDetector
{
    private enum QUERY_USER_NOTIFICATION_STATE
    {
        QUNS_NOT_PRESENT = 1,
        QUNS_BUSY = 2,
        QUNS_RUNNING_D3D_FULL_SCREEN = 3,
        QUNS_PRESENTATION_MODE = 4,
        QUNS_ACCEPTS_NOTIFICATIONS = 5,
        QUNS_QUIET_TIME = 6,
        QUNS_APP = 7,
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

    public static bool IsFullscreenAppActive()
    {
        try
        {
            if (SHQueryUserNotificationState(out var state) == 0)
            {
                return state is QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;
            }
        }
        catch { }
        return false;
    }

    public static bool IsOnBattery()
    {
        try
        {
            return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
        }
        catch { return false; }
    }
}

/// <summary>
/// Lightweight, zero-API-key live weather fetcher (wttr.in) that maps real-time
/// weather conditions to WinSeasonFX themes (snow, rain, starry night, or season).
/// </summary>
public static class WeatherThemeService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private static DateTime _lastFetchUtc = DateTime.MinValue;
    private static string _lastCity = "";
    public static string? CurrentWeatherTheme { get; private set; }
    public static string LastConditionText { get; private set; } = "未获取";

    public static async Task<string?> RefreshAsync(string city, bool force = false)
    {
        string normalized = (city ?? "").Trim();
        if (!force && normalized == _lastCity && (DateTime.UtcNow - _lastFetchUtc) < TimeSpan.FromMinutes(30) && CurrentWeatherTheme != null)
            return CurrentWeatherTheme;

        try
        {
            string url = string.IsNullOrEmpty(normalized)
                ? "https://wttr.in/?format=%C"
                : $"https://wttr.in/{Uri.EscapeDataString(normalized)}?format=%C";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("WinSeasonFX/2.0");
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return CurrentWeatherTheme;

            string cond = (await resp.Content.ReadAsStringAsync()).Trim();
            if (string.IsNullOrEmpty(cond)) return CurrentWeatherTheme;

            LastConditionText = cond;
            _lastFetchUtc = DateTime.UtcNow;
            _lastCity = normalized;

            string lower = cond.ToLowerInvariant();
            if (lower.Contains("snow") || lower.Contains("sleet") || lower.Contains("blizzard") || lower.Contains("ice"))
                CurrentWeatherTheme = "winter";
            else if (lower.Contains("rain") || lower.Contains("drizzle") || lower.Contains("shower") || lower.Contains("thunder"))
                CurrentWeatherTheme = "rain";
            else if (DateTime.Now.Hour >= 19 || DateTime.Now.Hour < 6)
                CurrentWeatherTheme = "starry";
            else
                CurrentWeatherTheme = ThemeResolver.ResolveAuto(DateTime.Now);

            App.LogDiag($"Weather fetched ({(string.IsNullOrEmpty(normalized) ? "auto" : normalized)}): '{cond}' -> {CurrentWeatherTheme}");
            return CurrentWeatherTheme;
        }
        catch (Exception ex)
        {
            App.LogDiag($"Weather fetch skipped: {ex.Message}");
            return CurrentWeatherTheme;
        }
    }
}

/// <summary>
/// Registers system-wide Ctrl+Alt+S (toggle overlay) and Ctrl+Alt+E (trigger holiday Easter egg)
/// hotkeys using a lightweight WinForms NativeWindow.
/// </summary>
public sealed class GlobalHotkeyHost : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int HOTKEY_TOGGLE_ID = 0x5753;
    private const int HOTKEY_EGG_ID = 0x5745;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly Action _onToggle;
    private readonly Action? _onEasterEgg;
    private bool _regToggle;
    private bool _regEgg;

    public GlobalHotkeyHost(Action onToggle, Action? onEasterEgg = null)
    {
        _onToggle = onToggle;
        _onEasterEgg = onEasterEgg;
        CreateHandle(new CreateParams());
        _regToggle = RegisterHotKey(Handle, HOTKEY_TOGGLE_ID, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.S);
        _regEgg = RegisterHotKey(Handle, HOTKEY_EGG_ID, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.E);
        App.LogDiag($"Global hotkeys registered: Ctrl+Alt+S={_regToggle}, Ctrl+Alt+E={_regEgg}");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == HOTKEY_TOGGLE_ID) _onToggle();
            else if (id == HOTKEY_EGG_ID) _onEasterEgg?.Invoke();
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
        {
            if (_regToggle) { UnregisterHotKey(Handle, HOTKEY_TOGGLE_ID); _regToggle = false; }
            if (_regEgg) { UnregisterHotKey(Handle, HOTKEY_EGG_ID); _regEgg = false; }
        }
        DestroyHandle();
    }
}

/// <summary>
/// Tracks the foreground window's visible top edge (DWM extended frame bounds)
/// so snow/petals can softly accumulate on top of active windows.
/// </summary>
public static class WindowEdgeTracker
{
    public readonly record struct WindowBounds(IntPtr Hwnd, int Left, int Top, int Right, int Bottom);

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private static readonly int CurrentPid = Environment.ProcessId;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT rect, int size);

    public static WindowBounds? GetActiveWindowBounds()
    {
        try
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd) || IsZoomed(hwnd))
                return null;

            GetWindowThreadProcessId(hwnd, out int pid);
            if (pid == CurrentPid) return null;

            var sb = new StringBuilder(64);
            GetClassName(hwnd, sb, sb.Capacity);
            string cls = sb.ToString();
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "Windows.UI.Core.CoreWindow")
                return null;

            RECT r;
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<RECT>()) != 0)
            {
                if (!GetWindowRect(hwnd, out r)) return null;
            }

            if (r.Right - r.Left < 180 || r.Bottom - r.Top < 100) return null;
            return new WindowBounds(hwnd, r.Left, r.Top, r.Right, r.Bottom);
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
/// Zero-dependency Windows Core Audio (WASAPI) render peak meter.
/// Reads real-time system audio output level without requiring microphone permissions.
/// </summary>
public static class AudioReactiveService
{
    private static readonly Guid CLSID_MMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static Guid IID_IAudioMeterInformation = new("C02216F6-8C67-4B5B-9D00-D008E73E0064");
    private const int CLSCTX_ALL = 23;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        int GetPeakValue(out float pfPeak);
    }

    private static IAudioMeterInformation? _meter;
    private static DateTime _lastInitAttemptUtc = DateTime.MinValue;
    private static double _smoothed;
    private static double _beat;

    public static double Energy => _smoothed;
    public static double Beat => _beat;

    private static void EnsureMeter()
    {
        if (_meter != null) return;
        if ((DateTime.UtcNow - _lastInitAttemptUtc) < TimeSpan.FromSeconds(5)) return;
        _lastInitAttemptUtc = DateTime.UtcNow;

        try
        {
            var type = Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator);
            if (type == null) return;
            var enumerator = (IMMDeviceEnumerator?)Activator.CreateInstance(type);
            if (enumerator == null) return;
            if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device) == 0 && device != null)
            {
                Guid iid = IID_IAudioMeterInformation;
                if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var obj) == 0)
                    _meter = obj as IAudioMeterInformation;
            }
        }
        catch
        {
            _meter = null;
        }
    }

    public static void Sample(double dt)
    {
        EnsureMeter();
        float raw = 0f;
        if (_meter != null)
        {
            try
            {
                if (_meter.GetPeakValue(out raw) != 0)
                    _meter = null;
            }
            catch
            {
                _meter = null;
            }
        }

        double level = Math.Clamp(raw, 0f, 1f);
        double delta = level - _smoothed;
        _smoothed += delta * Math.Min(1.0, dt * (delta > 0 ? 18.0 : 6.0));
        if (delta > 0.14 && level > 0.18)
            _beat = Math.Min(1.0, _beat + delta * 1.6);
        _beat = Math.Max(0.0, _beat - dt * 2.8);
    }
}

/// <summary>
/// Checks GitHub Releases API for newer versions of WinSeasonFX.
/// </summary>
public static class UpdateCheckService
{
    public readonly record struct UpdateInfo(bool HasUpdate, string LatestVersion, string ReleaseUrl, string Message);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    public static async Task<UpdateInfo> CheckAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/r0si/WinSeasonFX/releases/latest");
            req.Headers.UserAgent.ParseAdd($"WinSeasonFX/{SnowSettings.AppVersion}");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                return new UpdateInfo(false, SnowSettings.AppVersion, "https://github.com/r0si/WinSeasonFX/releases", $"检查失败 (HTTP {(int)resp.StatusCode})");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            string tag = doc.RootElement.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "") : "";
            string url = doc.RootElement.TryGetProperty("html_url", out var u) ? (u.GetString() ?? "https://github.com/r0si/WinSeasonFX/releases") : "https://github.com/r0si/WinSeasonFX/releases";

            string cleanLatest = tag.TrimStart('v', 'V');
            bool hasNew = Version.TryParse(cleanLatest, out var vLatest)
                && Version.TryParse(SnowSettings.AppVersion, out var vCurrent)
                && vLatest > vCurrent;

            string msg = hasNew
                ? $"发现新版本 v{cleanLatest}（当前 v{SnowSettings.AppVersion}）"
                : $"已是最新版本 (v{SnowSettings.AppVersion})";
            return new UpdateInfo(hasNew, cleanLatest, url, msg);
        }
        catch (Exception ex)
        {
            return new UpdateInfo(false, SnowSettings.AppVersion, "https://github.com/r0si/WinSeasonFX/releases", $"检查更新失败：{ex.Message}");
        }
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }
}
