using System.Globalization;
using System.IO;
using System.Text.Json;

namespace WinSeasonFX;

public sealed class SnowSettings
{
    public bool Enabled { get; set; } = true;
    public string Theme { get; set; } = "auto";
    public bool Topmost { get; set; } = true;
    public bool ShowCorners { get; set; } = true;
    public bool ShowTaskbarDrift { get; set; } = true;
    public bool CustomCursor { get; set; } = true;
    /// <summary>"crystal" (Afterglow Crystal), "theme" (follow season theme), or "off".</summary>
    public string CursorStyle { get; set; } = "crystal";
    public int Density { get; set; } = 100;
    public double Speed { get; set; } = 1.0;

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
    public static readonly (string Id, string Label)[] AllThemes =
    [
        ("auto", "✨ 自动匹配（按季节/节日）"),
        ("winter", "❄️ 冬季飘雪"),
        ("christmas", "🎄 圣诞节"),
        ("halloween", "🎃 万圣节"),
        ("sakura", "🌸 春日樱花"),
        ("summer", "🌟 夏夜萤火"),
        ("autumn", "🍁 秋日落叶"),
        ("lunar", "🏮 新春佳节"),
    ];

    public static string LabelOf(string id)
    {
        foreach (var (tid, label) in AllThemes)
            if (tid == id) return label;
        return "❄️ 冬季飘雪";
    }

    public static string ResolveAuto(DateTime date)
    {
        // 1. Chinese Lunar New Year: 腊月廿三 ~ 正月十五 (元宵)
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

        // 2. Christmas: Dec 18 – Dec 26
        if (date.Month == 12 && date.Day >= 18 && date.Day <= 26)
            return "christmas";

        // 3. Halloween: Oct 24 – Nov 2
        if ((date.Month == 10 && date.Day >= 24) || (date.Month == 11 && date.Day <= 2))
            return "halloween";

        // 4. Seasons
        return date.Month switch
        {
            >= 3 and <= 5 => "sakura",
            >= 6 and <= 8 => "summer",
            >= 9 and <= 11 => "autumn",
            _ => "winter",
        };
    }

    public static string ResolveEffective(string configured, DateTime date)
    {
        if (configured == "auto") return ResolveAuto(date);
        foreach (var (tid, _) in AllThemes)
            if (tid == configured) return tid;
        return ResolveAuto(date);
    }
}

