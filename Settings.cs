using System.Globalization;
using System.IO;
using System.Text.Json;

namespace WinSeasonFX;

public sealed class SnowSettings
{
    public const string AppVersion = "3.2.0";

    public bool Enabled { get; set; } = true;
    /// <summary>"auto", "weather", or a specific theme id.</summary>
    public string Theme { get; set; } = "auto";
    public bool Topmost { get; set; } = true;
    public bool MultiMonitor { get; set; } = true;
    /// <summary>"all", "primary", or "secondary".</summary>
    public string MonitorMode { get; set; } = "all";
    public bool AutoPauseFullscreen { get; set; } = true;
    public bool BatterySaverMode { get; set; } = true;
    public bool ShowCorners { get; set; } = true;
    public bool ShowTaskbarDrift { get; set; } = true;
    public bool WindowTopDrift { get; set; } = true;
    public bool DayNightAuto { get; set; } = true;
    public bool AudioReactive { get; set; } = true;
    public bool HolidayEasterEggs { get; set; } = true;
    public bool AnimatedCursors { get; set; } = true;
    /// <summary>"burst", "ripple", or "off".</summary>
    public string ClickEffect { get; set; } = "burst";
    public bool CustomCursor { get; set; } = true;
    /// <summary>"watermelon", "crystal", "theme", specific theme id, "custom", or "off".</summary>
    public string CursorStyle { get; set; } = "watermelon";
    public double CursorScale { get; set; } = 1.0;
    public string CustomCursorFolder { get; set; } = "";
    public int Density { get; set; } = 100;
    public double Speed { get; set; } = 1.0;
    public double Opacity { get; set; } = 1.0;
    public string WeatherCity { get; set; } = "";
    /// <summary>Optional user birthday/anniversary in "MM-dd" format (e.g. "05-20").</summary>
    public string AnniversaryDate { get; set; } = "";
    public string AnniversaryName { get; set; } = "纪念日快乐";
    public string AnniversaryEgg { get; set; } = "lunar";

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinSeasonFX",
        "settings.json");

    public static SnowSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<SnowSettings>(json);
                if (loaded != null) return loaded;
            }
        }
        catch { }
        return new SnowSettings();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

public static class ThemeResolver
{
    public static readonly (string Id, string Icon, string Name, string Desc)[] AllThemes =
    [
        ("auto", "✨", "自动匹配", "按季节与农历/公历节日自动切换"),
        ("weather", "⛅", "实时天气", "根据本地实时天气自动切雪/雨/星夜"),
        ("winter", "❄️", "冬季飘雪", "六角冰晶雪花、四角寒霜与双层积雪"),
        ("rain", "🌧️", "细雨涟漪", "斜落雨丝与任务栏水面微光涟漪"),
        ("starry", "🌌", "静谧星夜", "柔和闪烁星尘与偶发流星划过"),
        ("christmas", "🎄", "圣诞节", "飘雪彩光、松枝浆果与任务栏彩灯"),
        ("halloween", "🎃", "万圣节", "幽紫暖橙星火、迷你蝙蝠与角落蛛网"),
        ("sakura", "🌸", "春日樱花", "旋转飘落樱花花瓣与柔粉樱枝"),
        ("summer", "🌟", "夏夜萤火", "柔和脉动萤火虫与青金微光"),
        ("autumn", "🍁", "秋日落叶", "暖金枫叶随风飘落与秋光边饰"),
        ("lunar", "🏮", "新春佳节", "流金星火、迷你宫灯与赤金光晕"),
    ];

    public static string LabelOf(string id)
    {
        foreach (var t in AllThemes)
            if (t.Id == id) return $"{t.Icon} {t.Name}";
        return "❄️ 冬季飘雪";
    }

    public static string ResolveAuto(DateTime date, bool dayNightAuto = false)
    {
        try
        {
            var cal = new ChineseLunisolarCalendar();
            int year = cal.GetYear(date);
            int leapMonth = cal.GetLeapMonth(year);
            int rawMonth = cal.GetMonth(date);
            int day = cal.GetDayOfMonth(date);
            int lunarMonth = (leapMonth > 0 && rawMonth >= leapMonth) ? rawMonth - 1 : rawMonth;
            bool isLeap = leapMonth > 0 && rawMonth == leapMonth;
            if (!isLeap && ((lunarMonth == 12 && day >= 23) || (lunarMonth == 1 && day <= 15)))
                return "lunar";
        }
        catch { }

        if (date.Month == 12 && date.Day >= 18 && date.Day <= 26)
            return "christmas";
        if ((date.Month == 10 && date.Day >= 24) || (date.Month == 11 && date.Day <= 2))
            return "halloween";

        if (dayNightAuto && (date.Hour >= 19 || date.Hour < 6))
            return date.Month is >= 6 and <= 8 ? "summer" : "starry";

        return date.Month switch
        {
            >= 3 and <= 5 => "sakura",
            >= 6 and <= 8 => "summer",
            >= 9 and <= 11 => "autumn",
            _ => "winter",
        };
    }

    public static string ResolveEffective(string configured, DateTime date, string? weatherTheme = null, bool dayNightAuto = false)
    {
        if (configured == "weather")
            return !string.IsNullOrEmpty(weatherTheme) ? weatherTheme : ResolveAuto(date, dayNightAuto);
        if (configured == "auto")
            return ResolveAuto(date, dayNightAuto);
        foreach (var t in AllThemes)
            if (t.Id == configured) return t.Id;
        return ResolveAuto(date, dayNightAuto);
    }

    private static string _cachedHolidayKey = "";
    private static (bool IsHoliday, string Name, string EggTheme) _cachedHolidayResult;

    /// <summary>
    /// Checks whether the given date matches the user's custom anniversary or an exact holiday
    /// (lunar or solar), returning the holiday name and the matching Easter egg theme.
    /// </summary>
    public static (bool IsHoliday, string Name, string EggTheme) GetHolidayToday(DateTime date, SnowSettings? settings = null)
    {
        string annivDate = (settings?.AnniversaryDate ?? "").Trim();
        string annivName = string.IsNullOrWhiteSpace(settings?.AnniversaryName) ? "专属纪念日" : settings!.AnniversaryName.Trim();
        string annivEgg = string.IsNullOrWhiteSpace(settings?.AnniversaryEgg) ? "lunar" : settings!.AnniversaryEgg.Trim();
        string key = $"{date:yyyy-MM-dd}|{annivDate}|{annivName}|{annivEgg}";
        if (key == _cachedHolidayKey) return _cachedHolidayResult;

        (bool IsHoliday, string Name, string EggTheme) res;
        if (TryMatchMonthDay(annivDate, date.Month, date.Day))
            res = (true, annivName, annivEgg);
        else
            res = ComputeHolidayToday(date);

        _cachedHolidayKey = key;
        _cachedHolidayResult = res;
        return res;
    }

    private static bool TryMatchMonthDay(string mmdd, int month, int day)
    {
        if (string.IsNullOrWhiteSpace(mmdd)) return false;
        var parts = mmdd.Split(['-', '/', '.'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 2
            && int.TryParse(parts[0], out int m) && m == month
            && int.TryParse(parts[1], out int d) && d == day;
    }

    private static (bool IsHoliday, string Name, string EggTheme) ComputeHolidayToday(DateTime date)
    {
        // 1. Exact Chinese Lunar holidays
        try
        {
            var cal = new ChineseLunisolarCalendar();
            int year = cal.GetYear(date);
            int leapMonth = cal.GetLeapMonth(year);
            int rawMonth = cal.GetMonth(date);
            int day = cal.GetDayOfMonth(date);
            bool isLeap = leapMonth > 0 && rawMonth == leapMonth;
            int lunarMonth = (leapMonth > 0 && rawMonth >= leapMonth) ? rawMonth - 1 : rawMonth;
            int daysInMonth = cal.GetDaysInMonth(year, rawMonth);

            if (!isLeap)
            {
                if (lunarMonth == 12 && day == daysInMonth) return (true, "除夕", "lunar");
                if (lunarMonth == 1 && day == 1) return (true, "春节", "lunar");
                if (lunarMonth == 1 && day == 15) return (true, "元宵节", "lunar");
                if (lunarMonth == 5 && day == 5) return (true, "端午节", "summer");
                if (lunarMonth == 7 && day == 7) return (true, "七夕节", "starry");
                if (lunarMonth == 8 && day == 15) return (true, "中秋节", "starry");
                if (lunarMonth == 9 && day == 9) return (true, "重阳节", "autumn");
            }
        }
        catch { }

        // 2. Floating & astronomical holidays (Qingming, Easter, Thanksgiving)
        if (date.Month == 4 && date.Day == ComputeQingmingDay(date.Year))
            return (true, "清明节", "rain");
        var easter = ComputeEasterDate(date.Year);
        if (date.Month == easter.Month && date.Day == easter.Day)
            return (true, "复活节", "sakura");
        if (date.Month == 11 && date.Day == ComputeThanksgivingDay(date.Year))
            return (true, "感恩节", "autumn");

        // 3. Fixed Solar holidays
        return (date.Month, date.Day) switch
        {
            (1, 1) => (true, "元旦", "lunar"),
            (2, 14) => (true, "情人节", "sakura"),
            (5, 1) => (true, "劳动节", "sakura"),
            (6, 1) => (true, "儿童节", "summer"),
            (10, 1) => (true, "国庆节", "lunar"),
            (10, 31) => (true, "万圣夜", "halloween"),
            (12, 21) or (12, 22) => (true, "冬至", "winter"),
            (12, 24) => (true, "平安夜", "christmas"),
            (12, 25) => (true, "圣诞节", "christmas"),
            (12, 31) => (true, "跨年夜", "lunar"),
            _ => (false, "", ""),
        };
    }

    /// <summary>Qingming Festival (April 4 or 5) using standard 21st-century solar term formula.</summary>
    private static int ComputeQingmingDay(int year)
    {
        int y = year % 100;
        double c = year >= 2000 ? 4.81 : 5.59;
        return (int)(y * 0.2422 + c) - (y / 4);
    }

    /// <summary>Anonymous Gregorian algorithm for Easter Sunday.</summary>
    private static DateTime ComputeEasterDate(int year)
    {
        int a = year % 19;
        int b = year / 100;
        int c = year % 100;
        int d = b / 4;
        int e = b % 4;
        int f = (b + 8) / 25;
        int g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4;
        int k = c % 4;
        int l = (32 + 2 * e + 2 * i - h - k) % 7;
        int m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31;
        int day = ((h + l - 7 * m + 114) % 31) + 1;
        return new DateTime(year, month, day);
    }

    /// <summary>US Thanksgiving: 4th Thursday of November.</summary>
    private static int ComputeThanksgivingDay(int year)
    {
        var nov1 = new DateTime(year, 11, 1);
        int offset = ((int)DayOfWeek.Thursday - (int)nov1.DayOfWeek + 7) % 7;
        return 1 + offset + 21;
    }
}
