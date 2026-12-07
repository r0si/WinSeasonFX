using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace WinSeasonFX;

/// <summary>
/// Full 11-state Windows cursor skin engine with faceted crystal styles,
/// Watermelon Slice skin, cursor scaling (1.0x–1.5x), external .cur/.ani pack
/// import, and live WPF preview rendering.
/// </summary>
public static class ThemeCursorManager
{
    private const uint OCR_NORMAL = 32512;
    private const uint OCR_IBEAM = 32513;
    private const uint OCR_WAIT = 32514;
    private const uint OCR_CROSS = 32515;
    private const uint OCR_SIZENWSE = 32642;
    private const uint OCR_SIZENESW = 32643;
    private const uint OCR_SIZEWE = 32644;
    private const uint OCR_SIZENS = 32645;
    private const uint OCR_NO = 32648;
    private const uint OCR_HAND = 32649;
    private const uint OCR_APPSTARTING = 32650;

    private const uint SPI_SETCURSORS = 0x0057;
    private const int SM_CXCURSOR = 13;

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadCursorFromFile(string lpFileName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetSystemCursor(IntPtr hcur, uint id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    private static string? _appliedKey;
    private static bool _isApplied;

    private static string CrashFlagPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinSeasonFX",
        "cursor_active.flag");

    /// <summary>
    /// On startup, detects if a previous WinSeasonFX session was force-killed while
    /// custom cursors were active and restores defaults if CustomCursor is now disabled.
    /// </summary>
    public static void RecoverIfCrashed(bool customCursorEnabled, string cursorStyle)
    {
        try
        {
            if ((!customCursorEnabled || cursorStyle == "off") && File.Exists(CrashFlagPath))
            {
                App.LogDiag("Detected orphaned cursor_active.flag from unclean exit; restoring Windows cursors.");
                Restore(force: true);
            }
        }
        catch { }
    }

    public static readonly (string Id, string Icon, string Name)[] CursorStyles =
    [
        ("watermelon", "🍉", "西瓜片"),
        ("crystal", "💎", "水晶余晖"),
        ("winter", "❄️", "冰晶雪花"),
        ("rain", "🌧️", "雨滴棱晶"),
        ("starry", "🌌", "星夜蓝晶"),
        ("sakura", "🌸", "樱花粉晶"),
        ("christmas", "🎄", "圣诞红金"),
        ("halloween", "🎃", "万圣幽紫"),
        ("summer", "🌟", "夏夜萤晶"),
        ("autumn", "🍁", "秋日琥珀"),
        ("lunar", "🏮", "新春赤金"),
        ("theme", "✨", "跟随季节"),
    ];

    private readonly record struct CrystalStyle(
        Color Stop0, Color Stop1, Color Stop2, Color Stop3,
        Color FacetCool, Color FacetWarm, Color GlowCenter,
        Color Bezel, Color Ridge, Color JewelFill, Color JewelStroke,
        string CharmKind);

    private static CrystalStyle StyleFor(string key) => key switch
    {
        "winter" => new(
            Color.FromArgb(245, 244, 252, 255), Color.FromArgb(232, 180, 226, 255),
            Color.FromArgb(228, 122, 192, 250), Color.FromArgb(234, 178, 224, 255),
            Color.FromArgb(145, 160, 224, 255), Color.FromArgb(135, 220, 244, 255),
            Color.FromArgb(72, 148, 214, 255), Color.FromArgb(232, 34, 72, 124),
            Color.FromArgb(215, 255, 255, 255), Color.FromArgb(248, 236, 249, 255),
            Color.FromArgb(195, 42, 92, 148), "snowflake"),
        "rain" => new(
            Color.FromArgb(242, 228, 246, 255), Color.FromArgb(230, 146, 206, 242),
            Color.FromArgb(228, 86, 152, 212), Color.FromArgb(232, 186, 224, 246),
            Color.FromArgb(145, 152, 214, 248), Color.FromArgb(130, 210, 238, 255),
            Color.FromArgb(68, 118, 192, 244), Color.FromArgb(230, 30, 66, 108),
            Color.FromArgb(215, 244, 252, 255), Color.FromArgb(248, 214, 244, 255),
            Color.FromArgb(195, 42, 98, 152), "diamond"),
        "starry" => new(
            Color.FromArgb(245, 232, 238, 255), Color.FromArgb(234, 112, 134, 242),
            Color.FromArgb(236, 48, 56, 146), Color.FromArgb(238, 246, 212, 126),
            Color.FromArgb(150, 148, 168, 255), Color.FromArgb(155, 254, 224, 132),
            Color.FromArgb(74, 136, 152, 255), Color.FromArgb(236, 26, 30, 78),
            Color.FromArgb(215, 254, 244, 202), Color.FromArgb(250, 254, 238, 154),
            Color.FromArgb(205, 58, 66, 156), "moon"),
        "christmas" => new(
            Color.FromArgb(246, 255, 228, 222), Color.FromArgb(238, 236, 76, 84),
            Color.FromArgb(236, 176, 26, 44), Color.FromArgb(240, 248, 198, 108),
            Color.FromArgb(150, 255, 196, 178), Color.FromArgb(155, 255, 218, 118),
            Color.FromArgb(70, 255, 198, 112), Color.FromArgb(240, 238, 196, 98),
            Color.FromArgb(215, 255, 242, 196), Color.FromArgb(248, 86, 216, 134),
            Color.FromArgb(220, 255, 222, 120), "holly"),
        "halloween" => new(
            Color.FromArgb(244, 242, 216, 255), Color.FromArgb(236, 176, 96, 248),
            Color.FromArgb(236, 92, 38, 168), Color.FromArgb(240, 252, 148, 56),
            Color.FromArgb(150, 216, 160, 255), Color.FromArgb(160, 255, 168, 72),
            Color.FromArgb(72, 186, 110, 255), Color.FromArgb(236, 38, 18, 64),
            Color.FromArgb(205, 255, 226, 188), Color.FromArgb(250, 255, 176, 64),
            Color.FromArgb(210, 74, 28, 124), "moon"),
        "sakura" => new(
            Color.FromArgb(246, 255, 244, 250), Color.FromArgb(235, 255, 202, 228),
            Color.FromArgb(232, 242, 136, 180), Color.FromArgb(236, 255, 214, 196),
            Color.FromArgb(145, 255, 216, 238), Color.FromArgb(150, 255, 196, 204),
            Color.FromArgb(70, 255, 176, 214), Color.FromArgb(228, 132, 48, 86),
            Color.FromArgb(220, 255, 250, 252), Color.FromArgb(248, 255, 208, 230),
            Color.FromArgb(195, 168, 62, 104), "sakura"),
        "summer" => new(
            Color.FromArgb(244, 244, 255, 222), Color.FromArgb(234, 176, 244, 132),
            Color.FromArgb(232, 56, 194, 142), Color.FromArgb(236, 248, 236, 126),
            Color.FromArgb(145, 164, 248, 214), Color.FromArgb(150, 248, 242, 136),
            Color.FromArgb(70, 168, 244, 136), Color.FromArgb(230, 24, 78, 56),
            Color.FromArgb(215, 248, 255, 224), Color.FromArgb(250, 254, 244, 140),
            Color.FromArgb(195, 34, 118, 72), "diamond"),
        "autumn" => new(
            Color.FromArgb(246, 255, 242, 216), Color.FromArgb(236, 253, 192, 102),
            Color.FromArgb(236, 228, 102, 42), Color.FromArgb(238, 186, 46, 42),
            Color.FromArgb(150, 255, 224, 152), Color.FromArgb(155, 255, 142, 82),
            Color.FromArgb(68, 251, 168, 82), Color.FromArgb(232, 98, 36, 16),
            Color.FromArgb(215, 255, 240, 204), Color.FromArgb(250, 253, 206, 92),
            Color.FromArgb(200, 124, 46, 18), "diamond"),
        "lunar" => new(
            Color.FromArgb(246, 255, 232, 196), Color.FromArgb(240, 244, 72, 66),
            Color.FromArgb(240, 186, 22, 28), Color.FromArgb(242, 252, 204, 86),
            Color.FromArgb(150, 255, 188, 148), Color.FromArgb(165, 255, 218, 96),
            Color.FromArgb(74, 255, 196, 86), Color.FromArgb(244, 248, 208, 88),
            Color.FromArgb(225, 255, 242, 178), Color.FromArgb(250, 254, 222, 92),
            Color.FromArgb(215, 168, 24, 24), "lantern"),
        _ => new( // crystal: Afterglow Prismatic Glass
            Color.FromArgb(242, 228, 249, 255), Color.FromArgb(226, 164, 214, 255),
            Color.FromArgb(224, 198, 174, 255), Color.FromArgb(230, 255, 196, 192),
            Color.FromArgb(145, 186, 160, 255), Color.FromArgb(145, 255, 184, 194),
            Color.FromArgb(66, 168, 210, 255), Color.FromArgb(226, 58, 66, 118),
            Color.FromArgb(200, 255, 255, 255), Color.FromArgb(248, 255, 255, 255),
            Color.FromArgb(180, 130, 178, 248), "diamond"),
    };

    public static void Apply(string theme, bool enabled, string cursorStyle = "watermelon", double scale = 1.0, string customFolder = "", bool animated = true)
    {
        if (!enabled || cursorStyle == "off")
        {
            Restore();
            return;
        }

        scale = Math.Clamp(scale, 0.85, 1.75);
        string resolvedKey = cursorStyle == "theme" ? theme : cursorStyle;
        string cacheKey = $"{resolvedKey}|{scale:0.00}|{customFolder}|{animated}";
        if (_isApplied && _appliedKey == cacheKey) return;

        // Custom external .cur / .ani folder pack
        if (resolvedKey == "custom" && !string.IsNullOrWhiteSpace(customFolder) && Directory.Exists(customFolder))
        {
            if (ApplyCustomFolderPack(customFolder))
            {
                _appliedKey = cacheKey;
                _isApplied = true;
                return;
            }
        }

        int baseSize = Math.Clamp(GetSystemMetrics(SM_CXCURSOR), 32, 64);
        int size = Math.Clamp((int)Math.Round(baseSize * scale), 32, 96);

        if (resolvedKey == "watermelon")
        {
            int hx = (int)(size * 0.14), hy = (int)(size * 0.12);
            ApplyCursorBitmap(RenderWatermelonArrow(size), hx, hy, OCR_NORMAL);
            if (animated)
            {
                ApplyAnimatedCursor($"wm_hover_{size}", 8,
                    f => RenderWatermelonHover(size, 0.72f + 0.36f * MathF.Sin(f * MathF.PI * 2f / 8f)),
                    hx, hy, OCR_HAND, jiffies: 6);
                ApplyAnimatedCursor($"wm_wait_{size}", 12,
                    f => RenderWaitCursor(size, Color.FromArgb(255, 255, 92, 118), Color.FromArgb(255, 34, 197, 94), Color.FromArgb(235, 20, 83, 45), f * 30f),
                    size / 2, size / 2, OCR_WAIT, jiffies: 4);
                ApplyAnimatedCursor($"wm_app_{size}", 12,
                    f => RenderAppStarting(RenderWatermelonArrow(size), size, Color.FromArgb(255, 34, 197, 94), f * 30f),
                    hx, hy, OCR_APPSTARTING, jiffies: 4);
            }
            else
            {
                ApplyCursorBitmap(RenderWatermelonHover(size), hx, hy, OCR_HAND);
                ApplyCursorBitmap(RenderWaitCursor(size, Color.FromArgb(255, 255, 92, 118), Color.FromArgb(255, 34, 197, 94), Color.FromArgb(235, 20, 83, 45)), size / 2, size / 2, OCR_WAIT);
                ApplyCursorBitmap(RenderAppStarting(RenderWatermelonArrow(size), size, Color.FromArgb(255, 34, 197, 94)), hx, hy, OCR_APPSTARTING);
            }
            ApplyCursorBitmap(RenderWatermelonIBeam(size), size / 2, size / 2, OCR_IBEAM);
            ApplyCursorBitmap(RenderCrossCursor(size, Color.FromArgb(255, 255, 92, 118), Color.FromArgb(230, 20, 83, 45)), size / 2, size / 2, OCR_CROSS);
            ApplyCursorBitmap(RenderNoCursor(size, Color.FromArgb(255, 225, 29, 72), Color.FromArgb(230, 20, 83, 45)), size / 2, size / 2, OCR_NO);
            ApplyResizeCursors(size, Color.FromArgb(255, 255, 107, 129), Color.FromArgb(255, 34, 197, 94), Color.FromArgb(230, 20, 83, 45));
        }
        else
        {
            var st = StyleFor(resolvedKey);
            int hx = (int)(size * 0.12), hy = (int)(size * 0.08);
            int hhx = (int)(size * 0.14), hhy = (int)(size * 0.10);
            ApplyCursorBitmap(RenderFacetedArrow(size, st), hx, hy, OCR_NORMAL);
            if (animated)
            {
                ApplyAnimatedCursor($"{resolvedKey}_hover_{size}", 8,
                    f => RenderFacetedHover(size, st, 0.72f + 0.36f * MathF.Sin(f * MathF.PI * 2f / 8f)),
                    hhx, hhy, OCR_HAND, jiffies: 6);
                ApplyAnimatedCursor($"{resolvedKey}_wait_{size}", 12,
                    f => RenderWaitCursor(size, st.Stop1, st.Stop3, st.Bezel, f * 30f),
                    size / 2, size / 2, OCR_WAIT, jiffies: 4);
                ApplyAnimatedCursor($"{resolvedKey}_app_{size}", 12,
                    f => RenderAppStarting(RenderFacetedArrow(size, st), size, st.Stop1, f * 30f),
                    hx, hy, OCR_APPSTARTING, jiffies: 4);
            }
            else
            {
                ApplyCursorBitmap(RenderFacetedHover(size, st), hhx, hhy, OCR_HAND);
                ApplyCursorBitmap(RenderWaitCursor(size, st.Stop1, st.Stop3, st.Bezel), size / 2, size / 2, OCR_WAIT);
                ApplyCursorBitmap(RenderAppStarting(RenderFacetedArrow(size, st), size, st.Stop1), hx, hy, OCR_APPSTARTING);
            }
            ApplyCursorBitmap(RenderFacetedIBeam(size, st), size / 2, size / 2, OCR_IBEAM);
            ApplyCursorBitmap(RenderCrossCursor(size, st.Stop1, st.Bezel), size / 2, size / 2, OCR_CROSS);
            ApplyCursorBitmap(RenderNoCursor(size, Color.FromArgb(245, 240, 82, 82), st.Bezel), size / 2, size / 2, OCR_NO);
            ApplyResizeCursors(size, st.Stop0, st.Stop2, st.Bezel);
        }

        _appliedKey = cacheKey;
        _isApplied = true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashFlagPath)!);
            File.WriteAllText(CrashFlagPath, cacheKey);
        }
        catch { }
    }

    public static void Restore(bool force = false)
    {
        if (!_isApplied && !force && !File.Exists(CrashFlagPath)) return;
        SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
        _appliedKey = null;
        _isApplied = false;
        try { if (File.Exists(CrashFlagPath)) File.Delete(CrashFlagPath); }
        catch { }
    }

    /// <summary>Renders a crisp WPF BitmapSource preview of a cursor style for the Settings UI.</summary>
    public static BitmapSource RenderPreview(string styleKey, int size = 48)
    {
        using var bmp = styleKey == "watermelon"
            ? RenderWatermelonArrow(size)
            : RenderFacetedArrow(size, StyleFor(styleKey == "theme" ? "winter" : styleKey));
        IntPtr hBitmap = bmp.GetHbitmap();
        try
        {
            var src = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            DeleteObject(hBitmap);
        }
    }

    private static bool ApplyCustomFolderPack(string folder)
    {
        var files = Directory.GetFiles(folder, "*.*", SearchOption.TopDirectoryOnly)
            .Where(f => f.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (files.Length == 0) return false;

        // Reset to system defaults first so unmapped cursors stay clean
        SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);

        (uint Ocr, string[] Keys)[] mapping =
        [
            (OCR_NORMAL, ["normal", "arrow", "pointer", "default", "select"]),
            (OCR_HAND, ["hand", "link", "hover", "finger"]),
            (OCR_IBEAM, ["ibeam", "beam", "text", "edit"]),
            (OCR_WAIT, ["wait", "busy", "loading"]),
            (OCR_APPSTARTING, ["working", "appstarting", "background", "bg"]),
            (OCR_CROSS, ["cross", "precision"]),
            (OCR_NO, ["no", "unavail", "forbid", "denied"]),
            (OCR_SIZENS, ["sizens", "vertical", "vert", "ns"]),
            (OCR_SIZEWE, ["sizewe", "horizontal", "horz", "ew", "we"]),
            (OCR_SIZENWSE, ["sizenwse", "dgn1", "diag1", "nwse"]),
            (OCR_SIZENESW, ["sizenesw", "dgn2", "diag2", "nesw"]),
        ];

        int applied = 0;
        foreach (var (ocr, keys) in mapping)
        {
            string? match = files.FirstOrDefault(f =>
            {
                string name = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                return keys.Any(k => name.Contains(k));
            });
            if (match == null && ocr == OCR_NORMAL) match = files[0];
            if (match != null)
            {
                IntPtr hcur = LoadCursorFromFile(match);
                if (hcur != IntPtr.Zero && SetSystemCursor(hcur, ocr))
                    applied++;
            }
        }
        App.LogDiag($"Custom cursor pack '{folder}': applied {applied}/{files.Length} cursors.");
        return applied > 0;
    }

    private static void ApplyResizeCursors(int size, Color c1, Color c2, Color outline)
    {
        ApplyCursorBitmap(RenderResizeCursor(size, 0f, c1, c2, outline), size / 2, size / 2, OCR_SIZEWE);
        ApplyCursorBitmap(RenderResizeCursor(size, 90f, c1, c2, outline), size / 2, size / 2, OCR_SIZENS);
        ApplyCursorBitmap(RenderResizeCursor(size, 45f, c1, c2, outline), size / 2, size / 2, OCR_SIZENWSE);
        ApplyCursorBitmap(RenderResizeCursor(size, -45f, c1, c2, outline), size / 2, size / 2, OCR_SIZENESW);
    }

    private static void ApplyCursorBitmap(Bitmap bmp, int hotX, int hotY, uint ocrId)
    {
        using (bmp)
        {
            IntPtr hbmColor = bmp.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
            using var maskBmp = new Bitmap(bmp.Width, bmp.Height);
            IntPtr hbmMask = maskBmp.GetHbitmap();
            try
            {
                var info = new ICONINFO
                {
                    fIcon = false,
                    xHotspot = Math.Clamp(hotX, 0, bmp.Width - 1),
                    yHotspot = Math.Clamp(hotY, 0, bmp.Height - 1),
                    hbmColor = hbmColor,
                    hbmMask = hbmMask,
                };
                IntPtr hCursor = CreateIconIndirect(ref info);
                if (hCursor != IntPtr.Zero)
                {
                    if (!SetSystemCursor(hCursor, ocrId))
                        DestroyIcon(hCursor);
                }
            }
            finally
            {
                DeleteObject(hbmColor);
                DeleteObject(hbmMask);
            }
        }
    }

    private static void ApplyAnimatedCursor(string cacheName, int frameCount, Func<int, Bitmap> frameFactory, int hotX, int hotY, uint ocrId, uint jiffies = 4)
    {
        try
        {
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinSeasonFX", "ani_cache");
            string path = Path.Combine(cacheDir, $"{cacheName}_v3.ani");
            if (!File.Exists(path))
            {
                var frames = new List<Bitmap>(frameCount);
                try
                {
                    for (int i = 0; i < frameCount; i++) frames.Add(frameFactory(i));
                    AniCursorEncoder.SaveAniFile(path, frames, hotX, hotY, jiffies);
                }
                finally
                {
                    foreach (var f in frames) f.Dispose();
                }
            }

            IntPtr hcur = LoadCursorFromFile(path);
            if (hcur != IntPtr.Zero && SetSystemCursor(hcur, ocrId))
                return;
        }
        catch (Exception ex)
        {
            App.LogDiag($"ApplyAnimatedCursor({cacheName}) fallback: {ex.Message}");
        }

        ApplyCursorBitmap(frameFactory(0), hotX, hotY, ocrId);
    }

    // ── Secondary Cursor States (Wait, AppStarting, Cross, No, Resize) ──────

    private static Bitmap RenderWaitCursor(int size, Color c1, Color c2, Color bezel, float angleDeg = -60f)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        float cx = size * 0.5f, cy = size * 0.5f, rad = 9.2f * s;

        using var outerRing = new Pen(bezel, 4.4f * s);
        g.DrawEllipse(outerRing, cx - rad, cy - rad, rad * 2, rad * 2);

        using var grad = new LinearGradientBrush(new PointF(cx - rad, cy - rad), new PointF(cx + rad, cy + rad), c1, c2);
        using var innerRing = new Pen(grad, 2.4f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(innerRing, cx - rad, cy - rad, rad * 2, rad * 2, angleDeg, 260);

        double headRad = (angleDeg + 260f) * Math.PI / 180.0;
        float dx = cx + (float)(Math.Cos(headRad) * rad);
        float dy = cy + (float)(Math.Sin(headRad) * rad);
        using var dotBrush = new SolidBrush(Color.FromArgb(245, 255, 255, 255));
        g.FillEllipse(dotBrush, dx - 2.0f * s, dy - 2.0f * s, 4.0f * s, 4.0f * s);
        return bmp;
    }

    private static Bitmap RenderAppStarting(Bitmap baseArrow, int size, Color ringColor, float angleDeg = -45f)
    {
        using var g = Graphics.FromImage(baseArrow);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = size / 32f;
        float cx = 23.0f * s, cy = 22.5f * s, r = 5.2f * s;
        using var bg = new SolidBrush(Color.FromArgb(180, 20, 28, 48));
        g.FillEllipse(bg, cx - r - 1f * s, cy - r - 1f * s, (r + 1f * s) * 2, (r + 1f * s) * 2);
        using var pen = new Pen(ringColor, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(pen, cx - r, cy - r, r * 2, r * 2, angleDeg, 250);
        return baseArrow;
    }

    private static Bitmap RenderCrossCursor(int size, Color fill, Color outline)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 32f, cx = size * 0.5f, cy = size * 0.5f, arm = 9.5f * s;
        using var outPen = new Pen(outline, 3.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var inPen = new Pen(fill, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        g.DrawLine(outPen, cx - arm, cy, cx + arm, cy);
        g.DrawLine(outPen, cx, cy - arm, cx, cy + arm);
        g.DrawLine(inPen, cx - arm, cy, cx + arm, cy);
        g.DrawLine(inPen, cx, cy - arm, cx, cy + arm);
        return bmp;
    }

    private static Bitmap RenderNoCursor(int size, Color fill, Color outline)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 32f, cx = size * 0.5f, cy = size * 0.5f, r = 9.0f * s;
        using var outPen = new Pen(outline, 4.2f * s);
        using var inPen = new Pen(fill, 2.3f * s);
        g.DrawEllipse(outPen, cx - r, cy - r, r * 2, r * 2);
        g.DrawLine(outPen, cx - r * 0.7f, cy - r * 0.7f, cx + r * 0.7f, cy + r * 0.7f);
        g.DrawEllipse(inPen, cx - r, cy - r, r * 2, r * 2);
        g.DrawLine(inPen, cx - r * 0.7f, cy - r * 0.7f, cx + r * 0.7f, cy + r * 0.7f);
        return bmp;
    }

    private static Bitmap RenderResizeCursor(int size, float angleDeg, Color c1, Color c2, Color outline)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 32f, cx = size * 0.5f, cy = size * 0.5f;
        g.TranslateTransform(cx, cy);
        g.RotateTransform(angleDeg);

        PointF[] pts =
        [
            new(-11.5f * s, 0),
            new(-6.0f * s, -4.6f * s),
            new(-6.0f * s, -1.8f * s),
            new(6.0f * s, -1.8f * s),
            new(6.0f * s, -4.6f * s),
            new(11.5f * s, 0),
            new(6.0f * s, 4.6f * s),
            new(6.0f * s, 1.8f * s),
            new(-6.0f * s, 1.8f * s),
            new(-6.0f * s, 4.6f * s),
        ];
        using var grad = new LinearGradientBrush(new PointF(-12f * s, 0), new PointF(12f * s, 0), c1, c2);
        using var pen = new Pen(outline, 1.4f * s) { LineJoin = LineJoin.Round };
        g.FillPolygon(grad, pts);
        g.DrawPolygon(pen, pts);
        return bmp;
    }

    // ── Faceted Crystal Primary Cursors ─────────────────────────────────────

    private static Bitmap RenderFacetedArrow(int size, CrystalStyle st)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        PointF tip = new(4.0f * s, 2.2f * s);
        PointF leftBase = new(4.8f * s, 24.2f * s);
        PointF notch = new(11.6f * s, 19.2f * s);
        PointF tail = new(15.2f * s, 27.6f * s);
        PointF tailR = new(18.0f * s, 26.2f * s);
        PointF innerR = new(14.4f * s, 17.8f * s);
        PointF rightWing = new(22.4f * s, 16.6f * s);
        PointF centerPrism = new(10.6f * s, 14.2f * s);
        PointF[] outer = [tip, leftBase, notch, tail, tailR, innerR, rightWing];

        using (var glowPath = new GraphicsPath())
        {
            glowPath.AddEllipse(1.0f * s, 1.0f * s, 24.0f * s, 28.0f * s);
            using var pgb = new PathGradientBrush(glowPath)
            {
                CenterPoint = new PointF(11.5f * s, 14.0f * s),
                CenterColor = st.GlowCenter,
                SurroundColors = [Color.FromArgb(0, st.GlowCenter)],
            };
            g.FillPath(pgb, glowPath);
        }

        using (var shadowPath = new GraphicsPath())
        {
            PointF[] shifted = Array.ConvertAll(outer, p => new PointF(p.X + 1.0f * s, p.Y + 1.4f * s));
            shadowPath.AddPolygon(shifted);
            using var sb = new SolidBrush(Color.FromArgb(68, 16, 20, 44));
            g.FillPath(sb, shadowPath);
        }

        using (var bodyPath = new GraphicsPath())
        {
            bodyPath.AddPolygon(outer);
            using var baseGrad = new LinearGradientBrush(new PointF(4f * s, 2f * s), new PointF(22f * s, 27f * s), st.Stop0, st.Stop3);
            baseGrad.InterpolationColors = new ColorBlend
            {
                Colors = [st.Stop0, st.Stop1, st.Stop2, st.Stop3],
                Positions = [0.0f, 0.36f, 0.72f, 1.0f],
            };
            g.FillPath(baseGrad, bodyPath);

            using (var f1 = new GraphicsPath())
            {
                PointF[] pts = [tip, leftBase, centerPrism];
                f1.AddPolygon(pts);
                using var b1 = new LinearGradientBrush(tip, leftBase, Color.FromArgb(205, 255, 255, 255), Color.FromArgb(65, st.FacetCool));
                g.FillPath(b1, f1);
            }
            using (var f2 = new GraphicsPath())
            {
                PointF[] pts = [tip, centerPrism, rightWing];
                f2.AddPolygon(pts);
                using var b2 = new LinearGradientBrush(tip, rightWing, Color.FromArgb(135, st.Stop0), Color.FromArgb(120, st.FacetCool));
                g.FillPath(b2, f2);
            }
            using (var f3 = new GraphicsPath())
            {
                PointF[] pts = [leftBase, notch, centerPrism];
                f3.AddPolygon(pts);
                using var b3 = new LinearGradientBrush(leftBase, notch, Color.FromArgb(85, st.Stop1), Color.FromArgb(145, st.FacetWarm));
                g.FillPath(b3, f3);
            }
            using (var f4 = new GraphicsPath())
            {
                PointF[] pts = [centerPrism, innerR, rightWing];
                f4.AddPolygon(pts);
                using var b4 = new LinearGradientBrush(centerPrism, rightWing, Color.FromArgb(105, 255, 250, 255), Color.FromArgb(150, st.FacetWarm));
                g.FillPath(b4, f4);
            }

            using var ridgePen = new Pen(st.Ridge, 0.85f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(ridgePen, tip, centerPrism);
            g.DrawLine(ridgePen, centerPrism, leftBase);
            g.DrawLine(ridgePen, centerPrism, rightWing);
            g.DrawLine(ridgePen, centerPrism, notch);

            using var outerPen = new Pen(st.Bezel, 1.55f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(outerPen, bodyPath);
            using var innerRimPen = new Pen(Color.FromArgb(185, 255, 255, 255), 0.7f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(innerRimPen, bodyPath);
        }

        DrawSeasonalCharm(g, 23.2f * s, 9.4f * s, s, st);
        return bmp;
    }

    private static void DrawSeasonalCharm(Graphics g, float x, float y, float s, CrystalStyle st)
    {
        if (st.CharmKind == "snowflake")
        {
            using var outline = new Pen(st.JewelStroke, 2.0f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var pen = new Pen(st.JewelFill, 1.1f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (int k = 0; k < 3; k++)
            {
                double a = k * Math.PI / 3.0;
                float dx = (float)(Math.Cos(a) * 4.1 * s), dy = (float)(Math.Sin(a) * 4.1 * s);
                g.DrawLine(outline, x - dx, y - dy, x + dx, y + dy);
                g.DrawLine(pen, x - dx, y - dy, x + dx, y + dy);
            }
        }
        else if (st.CharmKind == "sakura")
        {
            using var pb = new SolidBrush(st.JewelFill);
            using var pp = new Pen(st.JewelStroke, 0.75f * s);
            for (int k = 0; k < 5; k++)
            {
                double a = k * Math.PI * 2.0 / 5.0;
                float px = x + (float)(Math.Cos(a) * 2.3 * s), py = y + (float)(Math.Sin(a) * 2.3 * s);
                g.FillEllipse(pb, px - 1.7f * s, py - 1.7f * s, 3.4f * s, 3.4f * s);
                g.DrawEllipse(pp, px - 1.7f * s, py - 1.7f * s, 3.4f * s, 3.4f * s);
            }
            using var cb = new SolidBrush(Color.FromArgb(255, 255, 236, 172));
            g.FillEllipse(cb, x - 1.2f * s, y - 1.2f * s, 2.4f * s, 2.4f * s);
        }
        else if (st.CharmKind == "moon")
        {
            using var path = new GraphicsPath();
            path.AddEllipse(x - 3.6f * s, y - 3.6f * s, 7.2f * s, 7.2f * s);
            using var mb = new SolidBrush(st.JewelFill);
            using var mp = new Pen(st.JewelStroke, 0.9f * s);
            g.FillPath(mb, path);
            g.DrawPath(mp, path);
            using var cut = new SolidBrush(Color.FromArgb(220, 46, 26, 98));
            g.FillEllipse(cut, x - 1.4f * s, y - 3.0f * s, 5.4f * s, 5.4f * s);
        }
        else if (st.CharmKind == "lantern")
        {
            PointF[] diamond = [new(x, y - 4.4f * s), new(x + 3.4f * s, y), new(x, y + 4.4f * s), new(x - 3.4f * s, y)];
            using var db = new LinearGradientBrush(new PointF(x, y - 4.4f * s), new PointF(x, y + 4.4f * s),
                Color.FromArgb(255, 255, 248, 186), Color.FromArgb(255, 244, 178, 42));
            using var dp = new Pen(st.JewelStroke, 1.0f * s) { LineJoin = LineJoin.Round };
            g.FillPolygon(db, diamond);
            g.DrawPolygon(dp, diamond);
        }
        else
        {
            PointF[] star =
            [
                new(x, y - 4.2f * s), new(x + 1.1f * s, y - 1.1f * s),
                new(x + 4.2f * s, y), new(x + 1.1f * s, y + 1.1f * s),
                new(x, y + 4.2f * s), new(x - 1.1f * s, y + 1.1f * s),
                new(x - 4.2f * s, y), new(x - 1.1f * s, y - 1.1f * s),
            ];
            using var sb = new SolidBrush(st.JewelFill);
            using var sp = new Pen(st.JewelStroke, 0.9f * s) { LineJoin = LineJoin.Round };
            g.FillPolygon(sb, star);
            g.DrawPolygon(sp, star);
        }
    }

    private static Bitmap RenderFacetedHover(int size, CrystalStyle st, float pulse = 1.0f)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        PointF tip = new(4.5f * s, 3.2f * s);
        PointF leftMid = new(7.5f * s, 18.2f * s);
        PointF basePt = new(21.2f * s, 21.8f * s);
        PointF rightMid = new(18.2f * s, 7.2f * s);
        PointF center = new(12.8f * s, 12.6f * s);
        PointF[] diamond = [tip, leftMid, basePt, rightMid];

        float ringR = (3.2f + 1.0f * pulse) * s;
        int ringAlpha = Math.Clamp((int)(105 + 85 * pulse), 40, 230);
        using (var ringPen = new Pen(Color.FromArgb(ringAlpha, st.Stop1), 1.2f * s))
            g.DrawEllipse(ringPen, tip.X - ringR, tip.Y - ringR, ringR * 2f, ringR * 2f);

        using (var shadow = new GraphicsPath())
        {
            PointF[] sh = Array.ConvertAll(diamond, p => new PointF(p.X + 1.0f * s, p.Y + 1.4f * s));
            shadow.AddPolygon(sh);
            using var sb = new SolidBrush(Color.FromArgb(65, 16, 20, 44));
            g.FillPath(sb, shadow);
        }

        using (var body = new GraphicsPath())
        {
            body.AddPolygon(diamond);
            using var grad = new LinearGradientBrush(tip, basePt, st.Stop0, st.Stop3);
            grad.InterpolationColors = new ColorBlend
            {
                Colors = [st.Stop0, st.Stop1, st.Stop2, st.Stop3],
                Positions = [0.0f, 0.36f, 0.72f, 1.0f],
            };
            g.FillPath(grad, body);

            using (var f1 = new GraphicsPath())
            {
                PointF[] pts = [tip, leftMid, center];
                f1.AddPolygon(pts);
                using var b1 = new SolidBrush(Color.FromArgb(130, 255, 255, 255));
                g.FillPath(b1, f1);
            }
            using (var f2 = new GraphicsPath())
            {
                PointF[] pts = [center, basePt, rightMid];
                f2.AddPolygon(pts);
                using var b2 = new SolidBrush(Color.FromArgb(110, st.FacetWarm));
                g.FillPath(b2, f2);
            }

            using var ridge = new Pen(st.Ridge, 0.85f * s);
            g.DrawLine(ridge, tip, basePt);
            g.DrawLine(ridge, leftMid, rightMid);

            using var outerPen = new Pen(st.Bezel, 1.5f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(outerPen, body);
        }

        DrawSeasonalCharm(g, 24.0f * s, 11.2f * s, s, st);
        return bmp;
    }

    private static Bitmap RenderFacetedIBeam(int size, CrystalStyle st)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 32f, cx = size * 0.5f, top = 5f * s, bot = 27f * s, cap = 4.4f * s;
        using var outPen = new Pen(st.Bezel, 3.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var gradBrush = new LinearGradientBrush(new PointF(cx, top), new PointF(cx, bot), st.Stop0, st.Stop3);
        using var inPen = new Pen(gradBrush, 1.85f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        g.DrawLine(outPen, cx, top, cx, bot);
        g.DrawLine(outPen, cx - cap, top, cx + cap, top);
        g.DrawLine(outPen, cx - cap, bot, cx + cap, bot);
        g.DrawLine(inPen, cx, top, cx, bot);
        g.DrawLine(inPen, cx - cap, top, cx + cap, top);
        g.DrawLine(inPen, cx - cap, bot, cx + cap, bot);
        return bmp;
    }

    // ── Watermelon Slice (西瓜片) Cursors ───────────────────────────────────

    private static Bitmap RenderWatermelonArrow(int size)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        float ax = 4.5f * s, ay = 3.8f * s;
        float outerR = 23.2f * s, pithR = 20.0f * s, fleshR = 18.2f * s;
        float startDeg = 14f, sweepDeg = 64f;

        static GraphicsPath BuildWedge(float cx, float cy, float r, float startAngle, float sweepAngle)
        {
            var p = new GraphicsPath();
            p.AddPie(cx - r, cy - r, r * 2f, r * 2f, startAngle, sweepAngle);
            return p;
        }

        using (var shadow = BuildWedge(ax + 1.0f * s, ay + 1.3f * s, outerR, startDeg, sweepDeg))
        using (var sb = new SolidBrush(Color.FromArgb(65, 22, 42, 28)))
            g.FillPath(sb, shadow);

        using (var rindPath = BuildWedge(ax, ay, outerR, startDeg, sweepDeg))
        {
            using var rindGrad = new LinearGradientBrush(new PointF(ax + outerR, ay), new PointF(ax, ay + outerR),
                Color.FromArgb(255, 34, 197, 94), Color.FromArgb(255, 21, 128, 61));
            g.FillPath(rindGrad, rindPath);

            g.SetClip(rindPath);
            using var stripePen = new Pen(Color.FromArgb(145, 16, 92, 44), 1.8f * s);
            for (int i = 0; i < 5; i++)
            {
                double deg = (startDeg + 6 + i * 13) * Math.PI / 180.0;
                g.DrawLine(stripePen,
                    ax + (float)(Math.Cos(deg) * (pithR - 0.5f * s)), ay + (float)(Math.Sin(deg) * (pithR - 0.5f * s)),
                    ax + (float)(Math.Cos(deg) * (outerR + 0.5f * s)), ay + (float)(Math.Sin(deg) * (outerR + 0.5f * s)));
            }
            g.ResetClip();

            using (var pithPath = BuildWedge(ax, ay, pithR, startDeg, sweepDeg))
            using (var pithBrush = new SolidBrush(Color.FromArgb(255, 236, 253, 240)))
                g.FillPath(pithBrush, pithPath);

            using (var fleshPath = BuildWedge(ax, ay, fleshR, startDeg, sweepDeg))
            {
                using var fleshGrad = new LinearGradientBrush(new PointF(ax, ay), new PointF(ax + fleshR * 0.85f, ay + fleshR * 0.85f),
                    Color.FromArgb(255, 255, 107, 129), Color.FromArgb(255, 225, 29, 72));
                g.FillPath(fleshGrad, fleshPath);

                g.SetClip(fleshPath);
                using var glossBrush = new LinearGradientBrush(new PointF(ax, ay), new PointF(ax + 12f * s, ay + 12f * s),
                    Color.FromArgb(110, 255, 240, 244), Color.FromArgb(0, 255, 240, 244));
                g.FillEllipse(glossBrush, ax + 1.5f * s, ay + 1.5f * s, 14f * s, 9f * s);
                g.ResetClip();
            }

            (float dist, float deg)[] seeds = [(9.2f, 44f), (13.6f, 30f), (14.0f, 47f), (13.6f, 63f)];
            using var seedBrush = new SolidBrush(Color.FromArgb(245, 38, 24, 28));
            using var glintBrush = new SolidBrush(Color.FromArgb(200, 255, 255, 255));
            foreach (var (dist, deg) in seeds)
            {
                double rad = deg * Math.PI / 180.0;
                var state = g.Save();
                g.TranslateTransform(ax + (float)(Math.Cos(rad) * dist * s), ay + (float)(Math.Sin(rad) * dist * s));
                g.RotateTransform(deg + 90f);
                g.FillEllipse(seedBrush, -1.05f * s, -1.75f * s, 2.1f * s, 3.5f * s);
                g.FillEllipse(glintBrush, -0.45f * s, -1.1f * s, 0.7f * s, 0.9f * s);
                g.Restore(state);
            }

            using var outlinePen = new Pen(Color.FromArgb(235, 20, 83, 45), 1.45f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(outlinePen, rindPath);
        }
        return bmp;
    }

    private static Bitmap RenderWatermelonHover(int size, float pulse = 1.0f)
    {
        var bmp = RenderWatermelonArrow(size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = size / 32f;

        g.CompositingMode = CompositingMode.SourceCopy;
        using (var clear = new SolidBrush(Color.Transparent))
        {
            g.FillEllipse(clear, 13.2f * s, 4.0f * s, 5.2f * s, 5.2f * s);
            g.FillEllipse(clear, 16.4f * s, 6.4f * s, 4.8f * s, 4.8f * s);
        }

        g.CompositingMode = CompositingMode.SourceOver;
        float sx = 22.8f * s, sy = 7.4f * s;
        float sr = (3.4f + 1.1f * pulse) * s;
        float inner = sr * 0.275f;
        PointF[] star =
        [
            new(sx, sy - sr), new(sx + inner, sy - inner),
            new(sx + sr, sy), new(sx + inner, sy + inner),
            new(sx, sy + sr), new(sx - inner, sy + inner),
            new(sx - sr, sy), new(sx - inner, sy - inner),
        ];
        using var sb = new SolidBrush(Color.FromArgb(255, 255, 232, 118));
        using var sp = new Pen(Color.FromArgb(220, 225, 29, 72), 0.9f * s) { LineJoin = LineJoin.Round };
        g.FillPolygon(sb, star);
        g.DrawPolygon(sp, star);

        using var drop = new SolidBrush(Color.FromArgb(230, 255, 96, 122));
        g.FillEllipse(drop, 17.8f * s, 3.0f * s, 2.0f * s, 2.0f * s);
        return bmp;
    }

    private static Bitmap RenderWatermelonIBeam(int size)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 32f, cx = size * 0.5f, top = 5f * s, bot = 27f * s, cap = 4.4f * s;
        using var outPen = new Pen(Color.FromArgb(230, 20, 83, 45), 3.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var stemPen = new Pen(Color.FromArgb(255, 255, 92, 118), 1.9f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var capPen = new Pen(Color.FromArgb(255, 74, 222, 128), 1.9f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        g.DrawLine(outPen, cx, top, cx, bot);
        g.DrawLine(outPen, cx - cap, top, cx + cap, top);
        g.DrawLine(outPen, cx - cap, bot, cx + cap, bot);
        g.DrawLine(stemPen, cx, top, cx, bot);
        g.DrawLine(capPen, cx - cap, top, cx + cap, top);
        g.DrawLine(capPen, cx - cap, bot, cx + cap, bot);
        return bmp;
    }
}
