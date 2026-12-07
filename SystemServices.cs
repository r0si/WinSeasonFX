using System.Net.Http;
using System.Runtime.InteropServices;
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
/// Registers a system-wide Ctrl+Alt+S hotkey using a lightweight WinForms NativeWindow.
/// </summary>
public sealed class GlobalHotkeyHost : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int HOTKEY_ID = 0x5753;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly Action _onPressed;
    private bool _registered;

    public GlobalHotkeyHost(Action onPressed)
    {
        _onPressed = onPressed;
        CreateHandle(new CreateParams());
        _registered = RegisterHotKey(Handle, HOTKEY_ID, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.S);
        App.LogDiag($"Global hotkey Ctrl+Alt+S registered={_registered}");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            _onPressed();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_registered && Handle != IntPtr.Zero)
        {
            UnregisterHotKey(Handle, HOTKEY_ID);
            _registered = false;
        }
        DestroyHandle();
    }
}
