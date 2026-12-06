using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WinSeasonFX;

/// <summary>
/// Generates and applies high-DPI, anti-aliased seasonal cursor skins directly to
/// Windows system cursors (Arrow, Hand, I-Beam) using Win32 SetSystemCursor, and
/// cleanly restores the user's original Windows cursors on disable or exit.
/// </summary>
public static class ThemeCursorManager
{
    private const uint OCR_NORMAL = 32512;
    private const uint OCR_IBEAM = 32513;
    private const uint OCR_HAND = 32649;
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

    private static string? _appliedTheme;
    private static bool _isApplied;

    private readonly record struct CursorPalette(
        Color Top,
        Color Bottom,
        Color Outline,
        Color Highlight,
        Color Accent);

    private static CursorPalette PaletteFor(string theme) => theme switch
    {
        "christmas" => new(
            Color.FromArgb(255, 232, 68, 76),
            Color.FromArgb(255, 168, 24, 36),
            Color.FromArgb(255, 255, 224, 128),
            Color.FromArgb(215, 255, 246, 214),
            Color.FromArgb(255, 74, 210, 126)),
        "halloween" => new(
            Color.FromArgb(255, 251, 146, 60),
            Color.FromArgb(255, 126, 34, 206),
            Color.FromArgb(255, 42, 18, 66),
            Color.FromArgb(220, 255, 224, 178),
            Color.FromArgb(255, 216, 180, 254)),
        "sakura" => new(
            Color.FromArgb(255, 255, 208, 228),
            Color.FromArgb(255, 236, 114, 160),
            Color.FromArgb(255, 118, 38, 72),
            Color.FromArgb(235, 255, 244, 250),
            Color.FromArgb(255, 255, 232, 168)),
        "summer" => new(
            Color.FromArgb(255, 190, 242, 100),
            Color.FromArgb(255, 22, 163, 74),
            Color.FromArgb(255, 20, 68, 42),
            Color.FromArgb(230, 244, 255, 214),
            Color.FromArgb(255, 254, 240, 138)),
        "autumn" => new(
            Color.FromArgb(255, 253, 186, 116),
            Color.FromArgb(255, 217, 70, 22),
            Color.FromArgb(255, 92, 32, 12),
            Color.FromArgb(230, 255, 240, 212),
            Color.FromArgb(255, 251, 191, 36)),
        "lunar" => new(
            Color.FromArgb(255, 248, 72, 68),
            Color.FromArgb(255, 180, 20, 24),
            Color.FromArgb(255, 253, 216, 86),
            Color.FromArgb(230, 255, 244, 186),
            Color.FromArgb(255, 253, 224, 71)),
        _ => new( // winter: Antigravity glacial frost crystal
            Color.FromArgb(255, 236, 248, 255),
            Color.FromArgb(255, 124, 194, 248),
            Color.FromArgb(255, 34, 76, 122),
            Color.FromArgb(245, 255, 255, 255),
            Color.FromArgb(255, 186, 230, 255)),
    };

    public static void Apply(string theme, bool enabled, string cursorStyle = "crystal")
    {
        if (!enabled || cursorStyle == "off")
        {
            Restore();
            return;
        }
        string resolvedKey = cursorStyle == "theme" ? theme : cursorStyle;
        if (_isApplied && _appliedTheme == resolvedKey) return;

        int size = Math.Clamp(GetSystemMetrics(SM_CXCURSOR), 32, 64);

        if (resolvedKey == "crystal")
        {
            ApplyCursorBitmap(RenderCrystalArrowCursor(size), (int)(size * 0.12), (int)(size * 0.08), OCR_NORMAL);
            ApplyCursorBitmap(RenderCrystalHandCursor(size), (int)(size * 0.36), (int)(size * 0.08), OCR_HAND);
            ApplyCursorBitmap(RenderCrystalIBeamCursor(size), size / 2, size / 2, OCR_IBEAM);
        }
        else
        {
            var pal = PaletteFor(resolvedKey);
            ApplyCursorBitmap(RenderArrowCursor(size, pal, resolvedKey), (int)(size * 0.12), (int)(size * 0.08), OCR_NORMAL);
            ApplyCursorBitmap(RenderHandCursor(size, pal), (int)(size * 0.36), (int)(size * 0.08), OCR_HAND);
            ApplyCursorBitmap(RenderIBeamCursor(size, pal), size / 2, size / 2, OCR_IBEAM);
        }

        _appliedTheme = resolvedKey;
        _isApplied = true;
    }

    public static void Restore()
    {
        if (!_isApplied) return;
        SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
        _appliedTheme = null;
        _isApplied = false;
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
                int err1 = Marshal.GetLastWin32Error();
                if (hCursor != IntPtr.Zero)
                {
                    bool ok = SetSystemCursor(hCursor, ocrId);
                    int err2 = Marshal.GetLastWin32Error();
                    App.LogDiag($"SetSystemCursor(ocr={ocrId}, size={bmp.Width}) => ok={ok}, err={err2}");
                    if (!ok) DestroyIcon(hCursor);
                }
                else
                {
                    App.LogDiag($"CreateIconIndirect(ocr={ocrId}) failed, err={err1}");
                }
            }
            finally
            {
                DeleteObject(hbmColor);
                DeleteObject(hbmMask);
            }
        }
    }

    private static Bitmap RenderArrowCursor(int size, CursorPalette pal, string theme)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;

        // Sleek modern faceted arrow polygon (CursorEngine style)
        PointF[] arrow =
        [
            new(4f * s, 2.5f * s),
            new(4f * s, 24.5f * s),
            new(10.2f * s, 19.2f * s),
            new(14.5f * s, 27.8f * s),
            new(17.8f * s, 26.2f * s),
            new(13.6f * s, 17.8f * s),
            new(21.2f * s, 17.5f * s),
        ];

        // Soft drop shadow
        using (var shadowPath = new GraphicsPath())
        {
            PointF[] shifted = Array.ConvertAll(arrow, p => new PointF(p.X + 1.1f * s, p.Y + 1.4f * s));
            shadowPath.AddPolygon(shifted);
            using var shadowBrush = new SolidBrush(Color.FromArgb(72, 10, 22, 42));
            g.FillPath(shadowBrush, shadowPath);
        }

        // Main glossy gradient body
        using (var path = new GraphicsPath())
        {
            path.AddPolygon(arrow);
            using var fill = new LinearGradientBrush(
                new PointF(4f * s, 2f * s),
                new PointF(21f * s, 27f * s),
                pal.Top,
                pal.Bottom);
            g.FillPath(fill, path);

            // Inner specular crystal facet
            using var facetPath = new GraphicsPath();
            PointF[] facet =
            [
                new(5.2f * s, 4.8f * s),
                new(5.2f * s, 20.5f * s),
                new(10.4f * s, 16.4f * s),
                new(18.0f * s, 16.1f * s),
            ];
            facetPath.AddPolygon(facet);
            using var facetBrush = new LinearGradientBrush(
                new PointF(5f * s, 4f * s),
                new PointF(14f * s, 18f * s),
                Color.FromArgb(140, pal.Highlight),
                Color.FromArgb(0, pal.Highlight));
            g.FillPath(facetBrush, facetPath);

            // Crisp contrast outline
            using var outlinePen = new Pen(pal.Outline, 1.55f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(outlinePen, path);
        }

        // Tiny seasonal charm jewel near the lower-right of the pointer
        float jx = 22.8f * s;
        float jy = 11.2f * s;
        if (theme == "winter")
        {
            // Miniature 6-point snowflake crystal
            using var pen = new Pen(Color.FromArgb(240, 235, 248, 255), 1.15f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var outline = new Pen(Color.FromArgb(170, 36, 86, 140), 2.1f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (int k = 0; k < 3; k++)
            {
                double a = k * Math.PI / 3.0;
                float dx = (float)(Math.Cos(a) * 4.0 * s);
                float dy = (float)(Math.Sin(a) * 4.0 * s);
                g.DrawLine(outline, jx - dx, jy - dy, jx + dx, jy + dy);
                g.DrawLine(pen, jx - dx, jy - dy, jx + dx, jy + dy);
            }
        }
        else if (theme == "sakura")
        {
            // Miniature 5-petal blossom
            using var pb = new SolidBrush(Color.FromArgb(240, 255, 198, 224));
            using var pp = new Pen(Color.FromArgb(180, 160, 58, 96), 0.7f * s);
            for (int k = 0; k < 5; k++)
            {
                double a = k * Math.PI * 2.0 / 5.0;
                float px = jx + (float)(Math.Cos(a) * 2.3 * s);
                float py = jy + (float)(Math.Sin(a) * 2.3 * s);
                g.FillEllipse(pb, px - 1.7f * s, py - 1.7f * s, 3.4f * s, 3.4f * s);
                g.DrawEllipse(pp, px - 1.7f * s, py - 1.7f * s, 3.4f * s, 3.4f * s);
            }
            using var cb = new SolidBrush(pal.Accent);
            g.FillEllipse(cb, jx - 1.2f * s, jy - 1.2f * s, 2.4f * s, 2.4f * s);
        }
        else
        {
            // 4-point festive sparkle star
            PointF[] star =
            [
                new(jx, jy - 4.2f * s),
                new(jx + 1.3f * s, jy - 1.3f * s),
                new(jx + 4.2f * s, jy),
                new(jx + 1.3f * s, jy + 1.3f * s),
                new(jx, jy + 4.2f * s),
                new(jx - 1.3f * s, jy + 1.3f * s),
                new(jx - 4.2f * s, jy),
                new(jx - 1.3f * s, jy - 1.3f * s),
            ];
            using var sb = new SolidBrush(pal.Accent);
            using var sp = new Pen(pal.Outline, 0.9f * s) { LineJoin = LineJoin.Round };
            g.FillPolygon(sb, star);
            g.DrawPolygon(sp, star);
        }

        return bmp;
    }

    private static Bitmap RenderHandCursor(int size, CursorPalette pal)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        // Clean rounded pointer-hand silhouette
        using var path = new GraphicsPath();
        // Index finger
        path.AddArc(9.5f * s, 2.5f * s, 4.2f * s, 4.2f * s, 180, 180);
        // Middle / ring / pinky knuckles
        path.AddArc(13.7f * s, 9.5f * s, 3.6f * s, 3.6f * s, 180, 180);
        path.AddArc(17.3f * s, 10.5f * s, 3.5f * s, 3.5f * s, 180, 180);
        path.AddArc(20.8f * s, 12.2f * s, 3.3f * s, 3.3f * s, 180, 180);
        // Right palm edge to wrist
        path.AddLine(24.1f * s, 14f * s, 23.2f * s, 23.5f * s);
        path.AddArc(9.8f * s, 20.5f * s, 13.4f * s, 7.5f * s, 0, 180);
        // Thumb
        path.AddLine(9.8f * s, 23.5f * s, 5.2f * s, 17.5f * s);
        path.AddArc(4.8f * s, 14.2f * s, 3.8f * s, 3.8f * s, 160, 160);
        path.AddLine(9.5f * s, 15.8f * s, 9.5f * s, 4.6f * s);
        path.CloseFigure();

        using var fill = new LinearGradientBrush(
            new PointF(6f * s, 2f * s),
            new PointF(24f * s, 28f * s),
            pal.Top,
            pal.Bottom);
        using var pen = new Pen(pal.Outline, 1.45f * s) { LineJoin = LineJoin.Round };
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        return bmp;
    }

    private static Bitmap RenderIBeamCursor(int size, CursorPalette pal)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        float cx = size * 0.5f;
        float top = 5f * s;
        float bot = 27f * s;
        float cap = 4.2f * s;

        using var outPen = new Pen(pal.Outline, 3.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var inPen = new Pen(pal.Top, 1.7f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        g.DrawLine(outPen, cx, top, cx, bot);
        g.DrawLine(outPen, cx - cap, top, cx + cap, top);
        g.DrawLine(outPen, cx - cap, bot, cx + cap, bot);

        g.DrawLine(inPen, cx, top, cx, bot);
        g.DrawLine(inPen, cx - cap, top, cx + cap, top);
        g.DrawLine(inPen, cx - cap, bot, cx + cap, bot);

        return bmp;
    }

    // ── Afterglow Crystal (水晶余晖) Faceted Prismatic Cursor Set ──────────

    private static Bitmap RenderCrystalArrowCursor(int size)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;

        // Sharp diamond-cut crystal spear/arrow silhouette
        PointF tip = new(4.0f * s, 2.2f * s);
        PointF leftBase = new(4.8f * s, 24.2f * s);
        PointF notch = new(11.6f * s, 19.2f * s);
        PointF tail = new(15.2f * s, 27.6f * s);
        PointF tailR = new(18.0f * s, 26.2f * s);
        PointF innerR = new(14.4f * s, 17.8f * s);
        PointF rightWing = new(22.4f * s, 16.6f * s);
        PointF centerPrism = new(10.6f * s, 14.2f * s);

        PointF[] outer = [tip, leftBase, notch, tail, tailR, innerR, rightWing];

        // 1. Soft prismatic afterglow halo behind the crystal
        using (var glowPath = new GraphicsPath())
        {
            glowPath.AddEllipse(1.0f * s, 1.0f * s, 24.0f * s, 28.0f * s);
            using var pgb = new PathGradientBrush(glowPath)
            {
                CenterPoint = new PointF(11.5f * s, 14.0f * s),
                CenterColor = Color.FromArgb(62, 168, 210, 255),
                SurroundColors = [Color.FromArgb(0, 216, 160, 255)],
            };
            g.FillPath(pgb, glowPath);
        }

        // 2. Subtle drop shadow for depth on light backgrounds
        using (var shadowPath = new GraphicsPath())
        {
            PointF[] shifted = Array.ConvertAll(outer, p => new PointF(p.X + 1.0f * s, p.Y + 1.4f * s));
            shadowPath.AddPolygon(shifted);
            using var sb = new SolidBrush(Color.FromArgb(64, 24, 28, 58));
            g.FillPath(sb, shadowPath);
        }

        // 3. Translucent iridescent crystal base (cyan -> lavender -> warm peach afterglow)
        using (var bodyPath = new GraphicsPath())
        {
            bodyPath.AddPolygon(outer);
            using var baseGrad = new LinearGradientBrush(
                new PointF(4f * s, 2f * s),
                new PointF(22f * s, 27f * s),
                Color.FromArgb(228, 212, 244, 255),
                Color.FromArgb(224, 252, 198, 216));
            baseGrad.InterpolationColors = new ColorBlend
            {
                Colors =
                [
                    Color.FromArgb(238, 224, 248, 255), // ice cyan tip
                    Color.FromArgb(222, 164, 214, 255), // crystal sky blue
                    Color.FromArgb(220, 198, 174, 255), // iridescent lavender
                    Color.FromArgb(228, 255, 196, 192), // warm afterglow peach
                ],
                Positions = [0.0f, 0.36f, 0.72f, 1.0f],
            };
            g.FillPath(baseGrad, bodyPath);

            // 4. Cut crystal facets for authentic 3D refraction
            // Top-left bright specular facet
            using (var f1 = new GraphicsPath())
            {
                PointF[] pts = [tip, leftBase, centerPrism];
                f1.AddPolygon(pts);
                using var b1 = new LinearGradientBrush(tip, leftBase,
                    Color.FromArgb(215, 255, 255, 255),
                    Color.FromArgb(75, 168, 226, 255));
                g.FillPath(b1, f1);
            }
            // Top-right prism facet (cool cyan-violet refraction)
            using (var f2 = new GraphicsPath())
            {
                PointF[] pts = [tip, centerPrism, rightWing];
                f2.AddPolygon(pts);
                using var b2 = new LinearGradientBrush(tip, rightWing,
                    Color.FromArgb(145, 232, 248, 255),
                    Color.FromArgb(120, 186, 154, 255));
                g.FillPath(b2, f2);
            }
            // Lower-left afterglow reflection facet
            using (var f3 = new GraphicsPath())
            {
                PointF[] pts = [leftBase, notch, centerPrism];
                f3.AddPolygon(pts);
                using var b3 = new LinearGradientBrush(leftBase, notch,
                    Color.FromArgb(90, 130, 195, 255),
                    Color.FromArgb(130, 255, 182, 206));
                g.FillPath(b3, f3);
            }
            // Lower-right warm prism facet
            using (var f4 = new GraphicsPath())
            {
                PointF[] pts = [centerPrism, innerR, rightWing];
                f4.AddPolygon(pts);
                using var b4 = new LinearGradientBrush(centerPrism, rightWing,
                    Color.FromArgb(110, 255, 240, 255),
                    Color.FromArgb(145, 255, 184, 174));
                g.FillPath(b4, f4);
            }

            // Internal crystal ridge lines (crisp white glass edges)
            using var ridgePen = new Pen(Color.FromArgb(185, 255, 255, 255), 0.85f * s)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };
            g.DrawLine(ridgePen, tip, centerPrism);
            g.DrawLine(ridgePen, centerPrism, leftBase);
            g.DrawLine(ridgePen, centerPrism, rightWing);
            g.DrawLine(ridgePen, centerPrism, notch);

            // Outer contrast border (deep twilight indigo) + inner crisp white specular rim
            using var outerPen = new Pen(Color.FromArgb(225, 58, 66, 118), 1.55f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(outerPen, bodyPath);
            using var innerRimPen = new Pen(Color.FromArgb(190, 255, 255, 255), 0.7f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(innerRimPen, bodyPath);
        }

        // 5. Tiny prismatic diamond star glint near upper-right edge
        float sx = 23.2f * s, sy = 9.4f * s;
        PointF[] glint =
        [
            new(sx, sy - 4.0f * s),
            new(sx + 1.0f * s, sy - 1.0f * s),
            new(sx + 4.0f * s, sy),
            new(sx + 1.0f * s, sy + 1.0f * s),
            new(sx, sy + 4.0f * s),
            new(sx - 1.0f * s, sy + 1.0f * s),
            new(sx - 4.0f * s, sy),
            new(sx - 1.0f * s, sy - 1.0f * s),
        ];
        using (var gb = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
        using (var gp = new Pen(Color.FromArgb(170, 130, 178, 248), 0.85f * s))
        {
            g.FillPolygon(gb, glint);
            g.DrawPolygon(gp, glint);
        }

        return bmp;
    }

    private static Bitmap RenderCrystalHandCursor(int size)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        using var path = new GraphicsPath();
        path.AddArc(9.5f * s, 2.5f * s, 4.2f * s, 4.2f * s, 180, 180);
        path.AddArc(13.7f * s, 9.5f * s, 3.6f * s, 3.6f * s, 180, 180);
        path.AddArc(17.3f * s, 10.5f * s, 3.5f * s, 3.5f * s, 180, 180);
        path.AddArc(20.8f * s, 12.2f * s, 3.3f * s, 3.3f * s, 180, 180);
        path.AddLine(24.1f * s, 14f * s, 23.2f * s, 23.5f * s);
        path.AddArc(9.8f * s, 20.5f * s, 13.4f * s, 7.5f * s, 0, 180);
        path.AddLine(9.8f * s, 23.5f * s, 5.2f * s, 17.5f * s);
        path.AddArc(4.8f * s, 14.2f * s, 3.8f * s, 3.8f * s, 160, 160);
        path.AddLine(9.5f * s, 15.8f * s, 9.5f * s, 4.6f * s);
        path.CloseFigure();

        using var grad = new LinearGradientBrush(new PointF(6f * s, 2f * s), new PointF(24f * s, 28f * s),
            Color.FromArgb(232, 218, 246, 255), Color.FromArgb(226, 255, 194, 212));
        grad.InterpolationColors = new ColorBlend
        {
            Colors =
            [
                Color.FromArgb(240, 224, 248, 255),
                Color.FromArgb(224, 172, 214, 255),
                Color.FromArgb(222, 204, 176, 255),
                Color.FromArgb(228, 255, 198, 194),
            ],
            Positions = [0.0f, 0.38f, 0.72f, 1.0f],
        };
        g.FillPath(grad, path);

        using var outerPen = new Pen(Color.FromArgb(225, 58, 66, 118), 1.45f * s) { LineJoin = LineJoin.Round };
        g.DrawPath(outerPen, path);
        using var innerPen = new Pen(Color.FromArgb(180, 255, 255, 255), 0.65f * s) { LineJoin = LineJoin.Round };
        g.DrawPath(innerPen, path);

        return bmp;
    }

    private static Bitmap RenderCrystalIBeamCursor(int size)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        float cx = size * 0.5f;
        float top = 5f * s, bot = 27f * s, cap = 4.4f * s;

        using var outPen = new Pen(Color.FromArgb(220, 58, 66, 118), 3.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var gradBrush = new LinearGradientBrush(new PointF(cx, top), new PointF(cx, bot),
            Color.FromArgb(245, 214, 246, 255), Color.FromArgb(245, 255, 192, 214));
        using var inPen = new Pen(gradBrush, 1.85f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        g.DrawLine(outPen, cx, top, cx, bot);
        g.DrawLine(outPen, cx - cap, top, cx + cap, top);
        g.DrawLine(outPen, cx - cap, bot, cx + cap, bot);

        g.DrawLine(inPen, cx, top, cx, bot);
        g.DrawLine(inPen, cx - cap, top, cx + cap, top);
        g.DrawLine(inPen, cx - cap, bot, cx + cap, bot);

        return bmp;
    }
}
