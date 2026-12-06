using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WinSeasonFX;

/// <summary>
/// Generates and applies high-DPI, jewelry-grade faceted crystal cursor skins
/// directly to Windows system cursors (Arrow, Hand, I-Beam) using Win32 SetSystemCursor,
/// and cleanly restores the user's original Windows cursors on disable or exit.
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

    private readonly record struct CrystalStyle(
        Color Stop0,        // Tip highlight
        Color Stop1,        // Upper mid refraction
        Color Stop2,        // Lower mid refraction
        Color Stop3,        // Base afterglow
        Color FacetCool,    // Upper-left / right cool glass tint
        Color FacetWarm,    // Lower afterglow reflection tint
        Color GlowCenter,   // Soft outer aura center
        Color Bezel,        // Crisp outer contrast frame
        Color Ridge,        // Internal glass facet ridge line
        Color JewelFill,    // Accent charm fill
        Color JewelStroke,  // Accent charm outline
        string CharmKind);  // "diamond" | "snowflake" | "sakura" | "holly" | "moon" | "lantern"

    private static CrystalStyle StyleFor(string key) => key switch
    {
        "winter" => new(
            Stop0: Color.FromArgb(245, 244, 252, 255),
            Stop1: Color.FromArgb(232, 180, 226, 255),
            Stop2: Color.FromArgb(228, 122, 192, 250),
            Stop3: Color.FromArgb(234, 178, 224, 255),
            FacetCool: Color.FromArgb(145, 160, 224, 255),
            FacetWarm: Color.FromArgb(135, 220, 244, 255),
            GlowCenter: Color.FromArgb(72, 148, 214, 255),
            Bezel: Color.FromArgb(232, 34, 72, 124),
            Ridge: Color.FromArgb(215, 255, 255, 255),
            JewelFill: Color.FromArgb(248, 236, 249, 255),
            JewelStroke: Color.FromArgb(195, 42, 92, 148),
            CharmKind: "snowflake"),

        "christmas" => new(
            Stop0: Color.FromArgb(246, 255, 228, 222),
            Stop1: Color.FromArgb(238, 236, 76, 84),
            Stop2: Color.FromArgb(236, 176, 26, 44),
            Stop3: Color.FromArgb(240, 248, 198, 108),
            FacetCool: Color.FromArgb(150, 255, 196, 178),
            FacetWarm: Color.FromArgb(155, 255, 218, 118),
            GlowCenter: Color.FromArgb(70, 255, 198, 112),
            Bezel: Color.FromArgb(240, 238, 196, 98), // brushed champagne gold bezel
            Ridge: Color.FromArgb(215, 255, 242, 196),
            JewelFill: Color.FromArgb(248, 86, 216, 134),
            JewelStroke: Color.FromArgb(220, 255, 222, 120),
            CharmKind: "holly"),

        "halloween" => new(
            Stop0: Color.FromArgb(244, 242, 216, 255),
            Stop1: Color.FromArgb(236, 176, 96, 248),
            Stop2: Color.FromArgb(236, 92, 38, 168),
            Stop3: Color.FromArgb(240, 252, 148, 56),
            FacetCool: Color.FromArgb(150, 216, 160, 255),
            FacetWarm: Color.FromArgb(160, 255, 168, 72),
            GlowCenter: Color.FromArgb(72, 186, 110, 255),
            Bezel: Color.FromArgb(236, 38, 18, 64),
            Ridge: Color.FromArgb(205, 255, 226, 188),
            JewelFill: Color.FromArgb(250, 255, 176, 64),
            JewelStroke: Color.FromArgb(210, 74, 28, 124),
            CharmKind: "moon"),

        "sakura" => new(
            Stop0: Color.FromArgb(246, 255, 244, 250),
            Stop1: Color.FromArgb(235, 255, 202, 228),
            Stop2: Color.FromArgb(232, 242, 136, 180),
            Stop3: Color.FromArgb(236, 255, 214, 196),
            FacetCool: Color.FromArgb(145, 255, 216, 238),
            FacetWarm: Color.FromArgb(150, 255, 196, 204),
            GlowCenter: Color.FromArgb(70, 255, 176, 214),
            Bezel: Color.FromArgb(228, 132, 48, 86),
            Ridge: Color.FromArgb(220, 255, 250, 252),
            JewelFill: Color.FromArgb(248, 255, 208, 230),
            JewelStroke: Color.FromArgb(195, 168, 62, 104),
            CharmKind: "sakura"),

        "summer" => new(
            Stop0: Color.FromArgb(244, 244, 255, 222),
            Stop1: Color.FromArgb(234, 176, 244, 132),
            Stop2: Color.FromArgb(232, 56, 194, 142),
            Stop3: Color.FromArgb(236, 248, 236, 126),
            FacetCool: Color.FromArgb(145, 164, 248, 214),
            FacetWarm: Color.FromArgb(150, 248, 242, 136),
            GlowCenter: Color.FromArgb(70, 168, 244, 136),
            Bezel: Color.FromArgb(230, 24, 78, 56),
            Ridge: Color.FromArgb(215, 248, 255, 224),
            JewelFill: Color.FromArgb(250, 254, 244, 140),
            JewelStroke: Color.FromArgb(195, 34, 118, 72),
            CharmKind: "diamond"),

        "autumn" => new(
            Stop0: Color.FromArgb(246, 255, 242, 216),
            Stop1: Color.FromArgb(236, 253, 192, 102),
            Stop2: Color.FromArgb(236, 228, 102, 42),
            Stop3: Color.FromArgb(238, 186, 46, 42),
            FacetCool: Color.FromArgb(150, 255, 224, 152),
            FacetWarm: Color.FromArgb(155, 255, 142, 82),
            GlowCenter: Color.FromArgb(68, 251, 168, 82),
            Bezel: Color.FromArgb(232, 98, 36, 16),
            Ridge: Color.FromArgb(215, 255, 240, 204),
            JewelFill: Color.FromArgb(250, 253, 206, 92),
            JewelStroke: Color.FromArgb(200, 124, 46, 18),
            CharmKind: "diamond"),

        "lunar" => new(
            Stop0: Color.FromArgb(246, 255, 232, 196),
            Stop1: Color.FromArgb(240, 244, 72, 66),
            Stop2: Color.FromArgb(240, 186, 22, 28),
            Stop3: Color.FromArgb(242, 252, 204, 86),
            FacetCool: Color.FromArgb(150, 255, 188, 148),
            FacetWarm: Color.FromArgb(165, 255, 218, 96),
            GlowCenter: Color.FromArgb(74, 255, 196, 86),
            Bezel: Color.FromArgb(244, 248, 208, 88), // imperial 24k gold bezel
            Ridge: Color.FromArgb(225, 255, 242, 178),
            JewelFill: Color.FromArgb(250, 254, 222, 92),
            JewelStroke: Color.FromArgb(215, 168, 24, 24),
            CharmKind: "lantern"),

        _ => new( // crystal: Afterglow Prismatic Glass
            Stop0: Color.FromArgb(242, 228, 249, 255),
            Stop1: Color.FromArgb(226, 164, 214, 255),
            Stop2: Color.FromArgb(224, 198, 174, 255),
            Stop3: Color.FromArgb(230, 255, 196, 192),
            FacetCool: Color.FromArgb(145, 186, 160, 255),
            FacetWarm: Color.FromArgb(145, 255, 184, 194),
            GlowCenter: Color.FromArgb(66, 168, 210, 255),
            Bezel: Color.FromArgb(226, 58, 66, 118),
            Ridge: Color.FromArgb(200, 255, 255, 255),
            JewelFill: Color.FromArgb(248, 255, 255, 255),
            JewelStroke: Color.FromArgb(180, 130, 178, 248),
            CharmKind: "diamond"),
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

        if (resolvedKey == "watermelon")
        {
            ApplyCursorBitmap(RenderWatermelonArrow(size), (int)(size * 0.14), (int)(size * 0.12), OCR_NORMAL);
            ApplyCursorBitmap(RenderWatermelonHover(size), (int)(size * 0.14), (int)(size * 0.12), OCR_HAND);
            ApplyCursorBitmap(RenderWatermelonIBeam(size), size / 2, size / 2, OCR_IBEAM);
        }
        else
        {
            var style = StyleFor(resolvedKey);
            ApplyCursorBitmap(RenderFacetedArrow(size, style), (int)(size * 0.12), (int)(size * 0.08), OCR_NORMAL);
            ApplyCursorBitmap(RenderFacetedHover(size, style), (int)(size * 0.14), (int)(size * 0.10), OCR_HAND);
            ApplyCursorBitmap(RenderFacetedIBeam(size, style), size / 2, size / 2, OCR_IBEAM);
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

    private static Bitmap RenderFacetedArrow(int size, CrystalStyle st)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;

        // Diamond-cut crystal spear/arrow silhouette
        PointF tip = new(4.0f * s, 2.2f * s);
        PointF leftBase = new(4.8f * s, 24.2f * s);
        PointF notch = new(11.6f * s, 19.2f * s);
        PointF tail = new(15.2f * s, 27.6f * s);
        PointF tailR = new(18.0f * s, 26.2f * s);
        PointF innerR = new(14.4f * s, 17.8f * s);
        PointF rightWing = new(22.4f * s, 16.6f * s);
        PointF centerPrism = new(10.6f * s, 14.2f * s);

        PointF[] outer = [tip, leftBase, notch, tail, tailR, innerR, rightWing];

        // 1. Soft luminous outer aura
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

        // 2. Soft drop shadow for depth on light backgrounds
        using (var shadowPath = new GraphicsPath())
        {
            PointF[] shifted = Array.ConvertAll(outer, p => new PointF(p.X + 1.0f * s, p.Y + 1.4f * s));
            shadowPath.AddPolygon(shifted);
            using var sb = new SolidBrush(Color.FromArgb(68, 16, 20, 44));
            g.FillPath(sb, shadowPath);
        }

        // 3. Multi-stop iridescent crystal base
        using (var bodyPath = new GraphicsPath())
        {
            bodyPath.AddPolygon(outer);
            using var baseGrad = new LinearGradientBrush(
                new PointF(4f * s, 2f * s),
                new PointF(22f * s, 27f * s),
                st.Stop0,
                st.Stop3);
            baseGrad.InterpolationColors = new ColorBlend
            {
                Colors = [st.Stop0, st.Stop1, st.Stop2, st.Stop3],
                Positions = [0.0f, 0.36f, 0.72f, 1.0f],
            };
            g.FillPath(baseGrad, bodyPath);

            // 4. Cut crystal refraction facets
            using (var f1 = new GraphicsPath())
            {
                PointF[] pts = [tip, leftBase, centerPrism];
                f1.AddPolygon(pts);
                using var b1 = new LinearGradientBrush(tip, leftBase,
                    Color.FromArgb(205, 255, 255, 255),
                    Color.FromArgb(65, st.FacetCool));
                g.FillPath(b1, f1);
            }
            using (var f2 = new GraphicsPath())
            {
                PointF[] pts = [tip, centerPrism, rightWing];
                f2.AddPolygon(pts);
                using var b2 = new LinearGradientBrush(tip, rightWing,
                    Color.FromArgb(135, st.Stop0),
                    Color.FromArgb(120, st.FacetCool));
                g.FillPath(b2, f2);
            }
            using (var f3 = new GraphicsPath())
            {
                PointF[] pts = [leftBase, notch, centerPrism];
                f3.AddPolygon(pts);
                using var b3 = new LinearGradientBrush(leftBase, notch,
                    Color.FromArgb(85, st.Stop1),
                    Color.FromArgb(145, st.FacetWarm));
                g.FillPath(b3, f3);
            }
            using (var f4 = new GraphicsPath())
            {
                PointF[] pts = [centerPrism, innerR, rightWing];
                f4.AddPolygon(pts);
                using var b4 = new LinearGradientBrush(centerPrism, rightWing,
                    Color.FromArgb(105, 255, 250, 255),
                    Color.FromArgb(150, st.FacetWarm));
                g.FillPath(b4, f4);
            }

            // Internal crystal ridge specular highlights
            using var ridgePen = new Pen(st.Ridge, 0.85f * s)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };
            g.DrawLine(ridgePen, tip, centerPrism);
            g.DrawLine(ridgePen, centerPrism, leftBase);
            g.DrawLine(ridgePen, centerPrism, rightWing);
            g.DrawLine(ridgePen, centerPrism, notch);

            // Outer contrast bezel + inner glass highlight rim
            using var outerPen = new Pen(st.Bezel, 1.55f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(outerPen, bodyPath);
            using var innerRimPen = new Pen(Color.FromArgb(185, 255, 255, 255), 0.7f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(innerRimPen, bodyPath);
        }

        // 5. Refined seasonal jewel crest near upper-right edge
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
                float dx = (float)(Math.Cos(a) * 4.1 * s);
                float dy = (float)(Math.Sin(a) * 4.1 * s);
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
                float px = x + (float)(Math.Cos(a) * 2.3 * s);
                float py = y + (float)(Math.Sin(a) * 2.3 * s);
                g.FillEllipse(pb, px - 1.7f * s, py - 1.7f * s, 3.4f * s, 3.4f * s);
                g.DrawEllipse(pp, px - 1.7f * s, py - 1.7f * s, 3.4f * s, 3.4f * s);
            }
            using var cb = new SolidBrush(Color.FromArgb(255, 255, 236, 172));
            g.FillEllipse(cb, x - 1.2f * s, y - 1.2f * s, 2.4f * s, 2.4f * s);
        }
        else if (st.CharmKind == "moon")
        {
            // Glowing crescent moon jewel
            using var path = new GraphicsPath();
            path.AddEllipse(x - 3.6f * s, y - 3.6f * s, 7.2f * s, 7.2f * s);
            using var mb = new SolidBrush(st.JewelFill);
            using var mp = new Pen(st.JewelStroke, 0.9f * s);
            g.FillPath(mb, path);
            g.DrawPath(mp, path);
            using var cut = new SolidBrush(Color.FromArgb(220, 62, 24, 108));
            g.FillEllipse(cut, x - 1.4f * s, y - 3.0f * s, 5.4f * s, 5.4f * s);
        }
        else if (st.CharmKind == "lantern")
        {
            // Miniature imperial gold diamond crest
            PointF[] diamond =
            [
                new(x, y - 4.4f * s),
                new(x + 3.4f * s, y),
                new(x, y + 4.4f * s),
                new(x - 3.4f * s, y),
            ];
            using var db = new LinearGradientBrush(new PointF(x, y - 4.4f * s), new PointF(x, y + 4.4f * s),
                Color.FromArgb(255, 255, 248, 186), Color.FromArgb(255, 244, 178, 42));
            using var dp = new Pen(st.JewelStroke, 1.0f * s) { LineJoin = LineJoin.Round };
            g.FillPolygon(db, diamond);
            g.DrawPolygon(dp, diamond);
        }
        else
        {
            // 4-point faceted sparkle star (diamond / holly)
            PointF[] star =
            [
                new(x, y - 4.2f * s),
                new(x + 1.1f * s, y - 1.1f * s),
                new(x + 4.2f * s, y),
                new(x + 1.1f * s, y + 1.1f * s),
                new(x, y + 4.2f * s),
                new(x - 1.1f * s, y + 1.1f * s),
                new(x - 4.2f * s, y),
                new(x - 1.1f * s, y - 1.1f * s),
            ];
            using var sb = new SolidBrush(st.JewelFill);
            using var sp = new Pen(st.JewelStroke, 0.9f * s) { LineJoin = LineJoin.Round };
            g.FillPolygon(sb, star);
            g.DrawPolygon(sp, star);
        }
    }

    private static Bitmap RenderFacetedHover(int size, CrystalStyle st)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        // Sleek tilted crystal diamond-wand pointer with glowing halo (for link hover)
        PointF tip = new(4.5f * s, 3.2f * s);
        PointF leftMid = new(7.5f * s, 18.2f * s);
        PointF basePt = new(21.2f * s, 21.8f * s);
        PointF rightMid = new(18.2f * s, 7.2f * s);
        PointF center = new(12.8f * s, 12.6f * s);
        PointF[] diamond = [tip, leftMid, basePt, rightMid];

        // Soft glowing hover ring around the tip
        using (var ringPen = new Pen(Color.FromArgb(145, st.Stop1), 1.2f * s))
            g.DrawEllipse(ringPen, tip.X - 3.6f * s, tip.Y - 3.6f * s, 7.2f * s, 7.2f * s);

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

            // Cut facets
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

        float s = size / 32f;
        float cx = size * 0.5f;
        float top = 5f * s, bot = 27f * s, cap = 4.4f * s;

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

    // ── Watermelon Slice (西瓜片) Cursor Set ────────────────────────────────

    private static Bitmap RenderWatermelonArrow(int size)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 32f;
        // Wedge apex (click hotspot) at top-left, curved watermelon rind sweeping bottom-right
        float ax = 4.5f * s, ay = 3.8f * s;
        float outerR = 23.2f * s;
        float pithR = 20.0f * s;
        float fleshR = 18.2f * s;
        float startDeg = 14f;   // right edge angle (degrees)
        float sweepDeg = 64f;   // wedge angle (14° .. 78°)

        static GraphicsPath BuildWedge(float cx, float cy, float r, float startAngle, float sweepAngle)
        {
            var p = new GraphicsPath();
            p.AddPie(cx - r, cy - r, r * 2f, r * 2f, startAngle, sweepAngle);
            return p;
        }

        // 1. Soft drop shadow
        using (var shadow = BuildWedge(ax + 1.0f * s, ay + 1.3f * s, outerR, startDeg, sweepDeg))
        using (var sb = new SolidBrush(Color.FromArgb(65, 22, 42, 28)))
            g.FillPath(sb, shadow);

        // 2. Outer dark-green watermelon rind
        using (var rindPath = BuildWedge(ax, ay, outerR, startDeg, sweepDeg))
        {
            using var rindGrad = new LinearGradientBrush(
                new PointF(ax + outerR, ay),
                new PointF(ax, ay + outerR),
                Color.FromArgb(255, 34, 197, 94),
                Color.FromArgb(255, 21, 128, 61));
            g.FillPath(rindGrad, rindPath);

            // Subtle darker green rind stripes along outer arc
            g.SetClip(rindPath);
            using var stripePen = new Pen(Color.FromArgb(145, 16, 92, 44), 1.8f * s);
            for (int i = 0; i < 5; i++)
            {
                double deg = (startDeg + 6 + i * 13) * Math.PI / 180.0;
                float x1 = ax + (float)(Math.Cos(deg) * (pithR - 0.5f * s));
                float y1 = ay + (float)(Math.Sin(deg) * (pithR - 0.5f * s));
                float x2 = ax + (float)(Math.Cos(deg) * (outerR + 0.5f * s));
                float y2 = ay + (float)(Math.Sin(deg) * (outerR + 0.5f * s));
                g.DrawLine(stripePen, x1, y1, x2, y2);
            }
            g.ResetClip();

            // 3. Pale cream-mint inner pith layer
            using (var pithPath = BuildWedge(ax, ay, pithR, startDeg, sweepDeg))
            using (var pithBrush = new SolidBrush(Color.FromArgb(255, 236, 253, 240)))
                g.FillPath(pithBrush, pithPath);

            // 4. Juicy ruby-coral watermelon flesh
            using (var fleshPath = BuildWedge(ax, ay, fleshR, startDeg, sweepDeg))
            {
                using var fleshGrad = new LinearGradientBrush(
                    new PointF(ax, ay),
                    new PointF(ax + fleshR * 0.85f, ay + fleshR * 0.85f),
                    Color.FromArgb(255, 255, 107, 129),
                    Color.FromArgb(255, 225, 29, 72));
                g.FillPath(fleshGrad, fleshPath);

                // Glossy juicy highlight near the tip/top edge
                g.SetClip(fleshPath);
                using var glossBrush = new LinearGradientBrush(
                    new PointF(ax, ay),
                    new PointF(ax + 12f * s, ay + 12f * s),
                    Color.FromArgb(110, 255, 240, 244),
                    Color.FromArgb(0, 255, 240, 244));
                g.FillEllipse(glossBrush, ax + 1.5f * s, ay + 1.5f * s, 14f * s, 9f * s);
                g.ResetClip();
            }

            // 5. Cute glossy teardrop watermelon seeds
            (float dist, float deg)[] seeds =
            [
                (9.2f, 44f),
                (13.6f, 30f),
                (14.0f, 47f),
                (13.6f, 63f),
            ];
            using var seedBrush = new SolidBrush(Color.FromArgb(245, 38, 24, 28));
            using var glintBrush = new SolidBrush(Color.FromArgb(200, 255, 255, 255));
            foreach (var (dist, deg) in seeds)
            {
                double rad = deg * Math.PI / 180.0;
                float sx = ax + (float)(Math.Cos(rad) * dist * s);
                float sy = ay + (float)(Math.Sin(rad) * dist * s);
                var state = g.Save();
                g.TranslateTransform(sx, sy);
                g.RotateTransform(deg + 90f);
                g.FillEllipse(seedBrush, -1.05f * s, -1.75f * s, 2.1f * s, 3.5f * s);
                g.FillEllipse(glintBrush, -0.45f * s, -1.1f * s, 0.7f * s, 0.9f * s);
                g.Restore(state);
            }

            // 6. Crisp outer outline for contrast on any wallpaper
            using var outlinePen = new Pen(Color.FromArgb(235, 20, 83, 45), 1.45f * s) { LineJoin = LineJoin.Round };
            g.DrawPath(outlinePen, rindPath);
        }

        return bmp;
    }

    private static Bitmap RenderWatermelonHover(int size)
    {
        // Cute bitten watermelon slice + glowing sparkle star for link hover (no plain hand!)
        var bmp = RenderWatermelonArrow(size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = size / 32f;

        // Take a cute scalloped bite out of the upper-right flesh edge using SourceCopy transparent circles
        g.CompositingMode = CompositingMode.SourceCopy;
        using (var clear = new SolidBrush(Color.Transparent))
        {
            g.FillEllipse(clear, 13.2f * s, 4.0f * s, 5.2f * s, 5.2f * s);
            g.FillEllipse(clear, 16.4f * s, 6.4f * s, 4.8f * s, 4.8f * s);
        }

        // Switch back to SourceOver and add a bright juicy sparkle star + mini juice droplets
        g.CompositingMode = CompositingMode.SourceOver;
        float sx = 22.8f * s, sy = 7.4f * s;
        PointF[] star =
        [
            new(sx, sy - 4.0f * s),
            new(sx + 1.1f * s, sy - 1.1f * s),
            new(sx + 4.0f * s, sy),
            new(sx + 1.1f * s, sy + 1.1f * s),
            new(sx, sy + 4.0f * s),
            new(sx - 1.1f * s, sy + 1.1f * s),
            new(sx - 4.0f * s, sy),
            new(sx - 1.1f * s, sy - 1.1f * s),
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

        float s = size / 32f;
        float cx = size * 0.5f;
        float top = 5f * s, bot = 27f * s, cap = 4.4f * s;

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
