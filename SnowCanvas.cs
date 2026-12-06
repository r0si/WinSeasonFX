using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace WinSeasonFX;

public sealed class SnowCanvas : FrameworkElement
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int VK_LBUTTON = 0x01;

    private struct Particle
    {
        public double X, Y, R, Vx, Vy, SwayAmp, SwayFreq, Phase, Rot, VRot, Alpha;
        public int Variant;
    }

    private struct TrailSpark
    {
        public double X, Y, Vx, Vy, R, Life, MaxLife, Rot, VRot;
        public byte Cr, Cg, Cb;
        public bool IsPetal;
    }

    private struct ClickRipple
    {
        public double X, Y, Radius, MaxRadius, Life, MaxLife;
        public byte Cr, Cg, Cb;
    }

    private SnowSettings _settings = new();
    private readonly Random _rng = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastTime;
    private double _lastDateCheck;
    private string _activeTheme = "winter";
    private Particle[] _particles = [];

    private const int DriftBins = 96;
    private readonly double[] _drift = new double[DriftBins];

    // Cached offscreen bitmap for static corner decorations (zero per-frame cost)
    private RenderTargetBitmap? _cornerCache;
    private string _cornerCacheKey = "";

    // Cached brushes for common glow particles to minimize GC pressure
    private readonly Dictionary<uint, RadialGradientBrush> _glowBrushCache = new();

    // Mouse trail, click ripples, and cursor velocity state
    private readonly List<TrailSpark> _trails = new(160);
    private readonly List<ClickRipple> _ripples = new(16);
    private Point _lastMouse = new(-9999, -9999);
    private double _mouseEmitAccum;
    private bool _wasLeftDown;

    public SnowCanvas()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) =>
        {
            _lastTime = _clock.Elapsed.TotalSeconds;
            ResetDrift();
            CompositionTarget.Rendering += OnRendering;
        };
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnRendering;
    }

    public void BindSettings(SnowSettings settings)
    {
        _settings = settings;
        _activeTheme = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now);
        _cornerCacheKey = "";
    }

    public void NotifySettingsChanged()
    {
        _activeTheme = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now);
        _cornerCacheKey = "";
        SyncParticles();
        InvalidateVisual();
    }

    private void ResetDrift()
    {
        for (int i = 0; i < DriftBins; i++)
        {
            double t = (double)i / (DriftBins - 1);
            double edge = Math.Sin(t * Math.PI);
            double wave = 4.2 + 2.4 * Math.Sin(i * 0.24) + 1.3 * Math.Cos(i * 0.62 + 1.1);
            _drift[i] = wave * Math.Pow(edge, 0.45);
        }
    }

    private void DepositDrift(double normX, double amount)
    {
        int center = (int)(normX * (DriftBins - 1));
        for (int offset = -4; offset <= 4; offset++)
        {
            int idx = center + offset;
            if (idx <= 0 || idx >= DriftBins - 1) continue;
            double w = Math.Exp(-(offset * offset) / 4.2);
            _drift[idx] = Math.Min(24.0, _drift[idx] + amount * w);
        }
        for (int i = 1; i < DriftBins - 1; i++)
            _drift[i] = _drift[i] * 0.90 + (_drift[i - 1] + _drift[i + 1]) * 0.05;
    }

    private Particle CreateParticle(int i, int total, double w, double h, string theme)
    {
        double ratio = (double)i / Math.Max(1, total);
        int layer = ratio < 0.48 ? 0 : ratio < 0.82 ? 1 : 2;
        var p = new Particle
        {
            X = _rng.NextDouble() * Math.Max(1, w),
            Y = _rng.NextDouble() * Math.Max(1, h),
            R = layer == 0 ? 1.6 + _rng.NextDouble() * 0.9 : layer == 1 ? 2.6 + _rng.NextDouble() * 1.2 : 4.2 + _rng.NextDouble() * 2.2,
            Vy = layer == 0 ? 24 + _rng.NextDouble() * 14 : layer == 1 ? 42 + _rng.NextDouble() * 20 : 64 + _rng.NextDouble() * 26,
            Vx = (_rng.NextDouble() - 0.30) * (layer == 0 ? 10 : layer == 1 ? 18 : 26),
            SwayAmp = layer == 0 ? 9 : layer == 1 ? 16 : 26,
            SwayFreq = 0.5 + _rng.NextDouble() * 0.8,
            Phase = _rng.NextDouble() * Math.PI * 2,
            Rot = _rng.NextDouble() * Math.PI * 2,
            VRot = (_rng.NextDouble() - 0.5) * 2.2,
            Alpha = layer == 0 ? 0.42 + _rng.NextDouble() * 0.20 : layer == 1 ? 0.62 + _rng.NextDouble() * 0.22 : 0.78 + _rng.NextDouble() * 0.20,
            Variant = i % 5,
        };

        if (theme == "sakura")
        {
            p.R = layer == 0 ? 3.2 + _rng.NextDouble() * 1.4 : layer == 1 ? 4.6 + _rng.NextDouble() * 1.8 : 6.2 + _rng.NextDouble() * 2.0;
            p.Vy *= 0.72;
            p.Vx = 14 + _rng.NextDouble() * 18;
        }
        else if (theme == "autumn")
        {
            p.R = layer == 0 ? 3.6 + _rng.NextDouble() * 1.5 : layer == 1 ? 5.2 + _rng.NextDouble() * 2.0 : 7.0 + _rng.NextDouble() * 2.2;
            p.Vy *= 0.8;
            p.Vx = 16 + _rng.NextDouble() * 20;
        }
        else if (theme == "summer")
        {
            p.R = layer == 0 ? 1.8 + _rng.NextDouble() * 0.9 : layer == 1 ? 2.6 + _rng.NextDouble() * 1.1 : 3.5 + _rng.NextDouble() * 1.3;
            p.Vy = -(8 + _rng.NextDouble() * 12);
            p.Vx = (_rng.NextDouble() - 0.5) * 18;
            p.SwayAmp = 18 + _rng.NextDouble() * 14;
        }
        else if (theme == "lunar")
        {
            p.Vy = -(layer == 0 ? 16 + _rng.NextDouble() * 12 : layer == 1 ? 26 + _rng.NextDouble() * 14 : 38 + _rng.NextDouble() * 16);
        }
        else if (theme == "halloween")
        {
            if (layer == 2 && i % 5 == 0)
            {
                p.Vy = -(8 + _rng.NextDouble() * 10);
                p.Vx = (_rng.NextDouble() < 0.5 ? 1 : -1) * (34 + _rng.NextDouble() * 24);
                p.R = 7.0 + _rng.NextDouble() * 3.0;
            }
            else
            {
                p.Vy *= 0.55;
            }
        }
        return p;
    }

    private void SyncParticles(bool forceRebuild = false)
    {
        double w = ActualWidth > 0 ? ActualWidth : SystemParameters.WorkArea.Width;
        double h = ActualHeight > 0 ? ActualHeight : SystemParameters.WorkArea.Height;
        int target = Math.Clamp(_settings.Density, 20, 200);

        if (forceRebuild || _particles.Length == 0)
        {
            _particles = new Particle[target];
            for (int i = 0; i < target; i++)
                _particles[i] = CreateParticle(i, target, w, h, _activeTheme);
            ResetDrift();
            return;
        }

        if (_particles.Length != target)
        {
            var next = new Particle[target];
            int copy = Math.Min(_particles.Length, target);
            Array.Copy(_particles, next, copy);
            for (int i = copy; i < target; i++)
                next[i] = CreateParticle(i, target, w, h, _activeTheme);
            _particles = next;
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!_settings.Enabled || ActualWidth < 10 || ActualHeight < 10) return;

        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastTime, 0.001, 0.05);
        _lastTime = now;

        if (now - _lastDateCheck > 60.0)
        {
            _lastDateCheck = now;
            var nextTheme = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now);
            if (nextTheme != _activeTheme)
            {
                _activeTheme = nextTheme;
                _cornerCacheKey = "";
                SyncParticles(forceRebuild: true);
            }
        }

        if (_particles.Length == 0) SyncParticles(forceRebuild: true);

        double w = ActualWidth;
        double h = ActualHeight;
        double speedMul = Math.Clamp(_settings.Speed, 0.3, 2.5);
        double breeze = (Math.Sin(now * 0.28) + 0.45 * Math.Sin(now * 0.74 + 1.2)) * 18.0;
        bool canAccumulate = _activeTheme is "winter" or "christmas" or "sakura" or "autumn";

        // Update mouse effects (cursor trail, click ripple & burst, gentle wind swirl)
        Point curMouse = new(-9999, -9999);
        double mouseVx = 0, mouseVy = 0;
        if (_settings.ShowMouseEffects && TryGetLocalCursor(out curMouse))
        {
            if (_lastMouse.X > -5000)
            {
                double dx = curMouse.X - _lastMouse.X;
                double dy = curMouse.Y - _lastMouse.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                mouseVx = dx / dt;
                mouseVy = dy / dt;

                _mouseEmitAccum += dist;
                while (_mouseEmitAccum >= 11.0 && _trails.Count < 140)
                {
                    _mouseEmitAccum -= 11.0;
                    SpawnTrailSpark(curMouse.X, curMouse.Y, mouseVx * 0.06, mouseVy * 0.06);
                }
            }
            _lastMouse = curMouse;

            bool leftDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
            if (leftDown && !_wasLeftDown && curMouse.X >= 0 && curMouse.X <= w && curMouse.Y >= 0 && curMouse.Y <= h)
            {
                SpawnClickEffect(curMouse.X, curMouse.Y);
            }
            _wasLeftDown = leftDown;
        }
        else
        {
            _lastMouse = new(-9999, -9999);
            _trails.Clear();
            _ripples.Clear();
        }

        // Advance trail sparks
        for (int i = _trails.Count - 1; i >= 0; i--)
        {
            var s = _trails[i];
            s.Life -= dt;
            if (s.Life <= 0)
            {
                _trails.RemoveAt(i);
                continue;
            }
            s.X += s.Vx * dt;
            s.Y += s.Vy * dt;
            s.Vx *= 0.94;
            s.Vy = s.Vy * 0.94 + (_activeTheme is "summer" or "lunar" ? -18.0 : 28.0) * dt;
            s.Rot += s.VRot * dt;
            _trails[i] = s;
        }

        // Advance click ripples
        for (int i = _ripples.Count - 1; i >= 0; i--)
        {
            var rp = _ripples[i];
            rp.Life -= dt;
            if (rp.Life <= 0)
            {
                _ripples.RemoveAt(i);
                continue;
            }
            double progress = 1.0 - (rp.Life / rp.MaxLife);
            rp.Radius = rp.MaxRadius * (1.0 - Math.Pow(1.0 - progress, 2.5));
            _ripples[i] = rp;
        }

        for (int i = 0; i < _particles.Length; i++)
        {
            ref var p = ref _particles[i];
            p.Y += p.Vy * speedMul * dt;
            p.X += (p.Vx + breeze * 0.35 + Math.Sin(now * p.SwayFreq + p.Phase) * p.SwayAmp) * dt;
            p.Rot += p.VRot * dt;

            // Gentle wind repulsion around the cursor
            if (_settings.ShowMouseEffects && curMouse.X > -5000)
            {
                double mdx = p.X - curMouse.X;
                double mdy = p.Y - curMouse.Y;
                double d2 = mdx * mdx + mdy * mdy;
                if (d2 > 1.0 && d2 < 90.0 * 90.0)
                {
                    double d = Math.Sqrt(d2);
                    double force = (1.0 - d / 90.0) * 65.0 * dt;
                    p.X += (mdx / d) * force + Math.Clamp(mouseVx * 0.015, -12, 12) * dt;
                    p.Y += (mdy / d) * force * 0.6;
                }
            }

            if (p.Vy > 0 && p.Y >= h - 4)
            {
                if (_settings.ShowTaskbarDrift && canAccumulate && p.X >= 8 && p.X <= w - 8)
                    DepositDrift(p.X / w, 0.42 * Math.Min(1.5, p.R / 2.6));
                p.Y = -8 - _rng.NextDouble() * 16;
                p.X = _rng.NextDouble() * w;
            }
            else if (p.Vy < 0 && p.Y < -14)
            {
                p.Y = h + 6 + _rng.NextDouble() * 16;
                p.X = _rng.NextDouble() * w;
            }

            if (p.X < -16) p.X = w + 12;
            if (p.X > w + 16) p.X = -12;
        }

        InvalidateVisual();
    }

    private RadialGradientBrush GetGlowBrush(byte r, byte g, byte b, double alpha)
    {
        byte aBucket = (byte)(Math.Clamp((int)(alpha * 32), 0, 32) * 8);
        uint key = ((uint)aBucket << 24) | ((uint)r << 16) | ((uint)g << 8) | b;
        if (_glowBrushCache.TryGetValue(key, out var cached)) return cached;

        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb(aBucket, r, g, b), 0.0),
                new GradientStop(Color.FromArgb((byte)(aBucket * 0.62), r, g, b), 0.55),
                new GradientStop(Color.FromArgb(0, r, g, b), 1.0),
            }
        };
        brush.Freeze();
        if (_glowBrushCache.Count > 256) _glowBrushCache.Clear();
        _glowBrushCache[key] = brush;
        return brush;
    }

    private void EnsureCornerCache(double w, double h)
    {
        string key = $"{(int)w}x{(int)h}:{_activeTheme}";
        if (_cornerCache != null && _cornerCacheKey == key) return;
        _cornerCacheKey = key;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            DrawCornerArt(dc, w, h, _activeTheme);
        }

        var rtb = new RenderTargetBitmap((int)Math.Max(1, w), (int)Math.Max(1, h), 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        _cornerCache = rtb;
    }

    private static void DrawFrostBranch(DrawingContext dc, double x, double y, double angle, double len, int depth, int maxDepth, Color baseCol, double alpha)
    {
        if (depth > maxDepth || len < 3.0) return;
        double x2 = x + Math.Cos(angle) * len;
        double y2 = y + Math.Sin(angle) * len;

        byte a = (byte)Math.Clamp(alpha * (1.0 - depth / (maxDepth + 1.5)) * 255, 0, 255);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, baseCol.R, baseCol.G, baseCol.B)), Math.Max(0.7, (maxDepth - depth + 1) * 0.52))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        dc.DrawLine(pen, new Point(x, y), new Point(x2, y2));

        int steps = depth == 0 ? 4 : 3;
        for (int i = 1; i <= steps; i++)
        {
            double t = i / (steps + 0.4);
            double bx = x + (x2 - x) * t;
            double by = y + (y2 - y) * t;
            double childLen = len * (0.48 - t * 0.14);
            DrawFrostBranch(dc, bx, by, angle + 0.88, childLen, depth + 1, maxDepth, baseCol, alpha * 0.85);
            DrawFrostBranch(dc, bx, by, angle - 0.88, childLen, depth + 1, maxDepth, baseCol, alpha * 0.85);
        }
    }

    private static void DrawSpiderWeb(DrawingContext dc, double cx, double cy, double startA, double endA, double maxR, int spokes, int rings, Color col)
    {
        var pen = new Pen(new SolidColorBrush(col), 1.0);
        var angles = new double[spokes + 1];
        for (int i = 0; i <= spokes; i++)
        {
            double a = startA + ((endA - startA) * i) / spokes;
            angles[i] = a;
            dc.DrawLine(pen, new Point(cx, cy), new Point(cx + Math.Cos(a) * maxR, cy + Math.Sin(a) * maxR));
        }
        for (int r = 1; r <= rings; r++)
        {
            double rad = (maxR * r) / (rings + 0.35);
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                for (int i = 0; i < spokes; i++)
                {
                    double a1 = angles[i], a2 = angles[i + 1];
                    var p1 = new Point(cx + Math.Cos(a1) * rad, cy + Math.Sin(a1) * rad);
                    var p2 = new Point(cx + Math.Cos(a2) * rad, cy + Math.Sin(a2) * rad);
                    double midA = (a1 + a2) * 0.5;
                    var mid = new Point(cx + Math.Cos(midA) * rad * 0.86, cy + Math.Sin(midA) * rad * 0.86);
                    if (i == 0) gc.BeginFigure(p1, false, false);
                    gc.QuadraticBezierTo(mid, p2, true, false);
                }
            }
            dc.DrawGeometry(null, pen, geo);
        }
    }

    private static void DrawPineSprig(DrawingContext dc, double x, double y, double angle, double len)
    {
        double x2 = x + Math.Cos(angle) * len;
        double y2 = y + Math.Sin(angle) * len;
        var stemPen = new Pen(new SolidColorBrush(Color.FromArgb(125, 58, 160, 104)), 1.5);
        var needlePen = new Pen(new SolidColorBrush(Color.FromArgb(115, 72, 178, 118)), 1.0);
        dc.DrawLine(stemPen, new Point(x, y), new Point(x2, y2));

        for (int i = 1; i <= 11; i++)
        {
            double t = i / 11.5;
            double bx = x + (x2 - x) * t;
            double by = y + (y2 - y) * t;
            double nLen = 14 * (1 - t * 0.35);
            foreach (int side in new[] { -1, 1 })
            {
                double na = angle + side * 0.72;
                dc.DrawLine(needlePen, new Point(bx, by), new Point(bx + Math.Cos(na) * nLen, by + Math.Sin(na) * nLen));
            }
        }
        var berryBrush = new SolidColorBrush(Color.FromArgb(205, 238, 72, 82));
        foreach (var (dx, dy) in new[] { (7.0, 5.0), (13.0, 2.0), (10.0, 11.0) })
        {
            double rx = x + Math.Cos(angle) * dx - Math.Sin(angle) * dy;
            double ry = y + Math.Sin(angle) * dx + Math.Cos(angle) * dy;
            dc.DrawEllipse(berryBrush, null, new Point(rx, ry), 3.2, 3.2);
        }
    }

    private static void DrawSakuraTwig(DrawingContext dc, double x, double y, double angle, double len)
    {
        double x2 = x + Math.Cos(angle) * len;
        double y2 = y + Math.Sin(angle) * len;
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(105, 172, 124, 142)), 1.6);
        dc.DrawLine(pen, new Point(x, y), new Point(x2, y2));
        var petalBrush = new SolidColorBrush(Color.FromArgb(148, 255, 186, 214));
        var coreBrush = new SolidColorBrush(Color.FromArgb(185, 255, 224, 150));

        foreach (double t in new[] { 0.32, 0.64, 0.94 })
        {
            double bx = x + (x2 - x) * t;
            double by = y + (y2 - y) * t;
            for (int p = 0; p < 5; p++)
            {
                double pa = p * Math.PI * 2 / 5;
                dc.DrawEllipse(petalBrush, null, new Point(bx + Math.Cos(pa) * 4.5, by + Math.Sin(pa) * 4.5), 3.6, 2.2);
            }
            dc.DrawEllipse(coreBrush, null, new Point(bx, by), 1.8, 1.8);
        }
    }

    private static void DrawMiniLantern(DrawingContext dc, double x, double y)
    {
        var goldPen = new Pen(new SolidColorBrush(Color.FromArgb(160, 253, 216, 100)), 1.3);
        dc.DrawLine(goldPen, new Point(x, y - 14), new Point(x, y));

        var glow = new RadialGradientBrush(Color.FromArgb(95, 255, 110, 68), Color.FromArgb(0, 239, 68, 68));
        dc.DrawEllipse(glow, null, new Point(x, y + 10), 28, 28);

        var bodyBrush = new SolidColorBrush(Color.FromArgb(205, 235, 58, 58));
        dc.DrawEllipse(bodyBrush, null, new Point(x, y + 10), 8.5, 10.5);

        var goldBrush = new SolidColorBrush(Color.FromArgb(220, 253, 224, 71));
        dc.DrawRectangle(goldBrush, null, new Rect(x - 4, y - 1, 8, 2.5));
        dc.DrawRectangle(goldBrush, null, new Rect(x - 4, y + 19.5, 8, 2.5));
        dc.DrawLine(goldPen, new Point(x, y + 22), new Point(x, y + 30));
    }

    private static void DrawCornerMist(DrawingContext dc, double cx, double cy, double rad, Color col, double alpha)
    {
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(alpha * 255), col.R, col.G, col.B), 0.0),
                new GradientStop(Color.FromArgb((byte)(alpha * 0.35 * 255), col.R, col.G, col.B), 0.55),
                new GradientStop(Color.FromArgb(0, col.R, col.G, col.B), 1.0),
            }
        };
        dc.DrawEllipse(brush, null, new Point(cx, cy), rad, rad);
    }

    private static void DrawCornerArt(DrawingContext dc, double w, double h, string theme)
    {
        Color mist = theme switch
        {
            "christmas" => Color.FromRgb(250, 204, 120),
            "halloween" => Color.FromRgb(186, 104, 255),
            "sakura" => Color.FromRgb(249, 168, 212),
            "summer" => Color.FromRgb(134, 239, 172),
            "autumn" => Color.FromRgb(251, 146, 60),
            "lunar" => Color.FromRgb(248, 113, 113),
            _ => Color.FromRgb(148, 206, 255),
        };

        DrawCornerMist(dc, w, 0, 220, mist, 0.14);
        DrawCornerMist(dc, 0, 0, 160, mist, 0.09);
        DrawCornerMist(dc, 0, h, 200, mist, 0.12);
        DrawCornerMist(dc, w, h, 200, mist, 0.12);

        if (theme == "winter")
        {
            var col = Color.FromRgb(196, 232, 255);
            // Richer multi-layered icy mist in all four corners
            DrawCornerMist(dc, w, 0, 290, Color.FromRgb(160, 214, 255), 0.18);
            DrawCornerMist(dc, 0, 0, 220, Color.FromRgb(160, 214, 255), 0.14);
            DrawCornerMist(dc, 0, h, 260, Color.FromRgb(160, 214, 255), 0.17);
            DrawCornerMist(dc, w, h, 260, Color.FromRgb(160, 214, 255), 0.17);

            // Top-right prominent dendritic frost
            DrawFrostBranch(dc, w - 2, 2, Math.PI * 0.78, 125, 0, 3, col, 0.44);
            DrawFrostBranch(dc, w - 38, 0, Math.PI * 0.60, 82, 0, 2, col, 0.36);
            DrawFrostBranch(dc, w, 38, Math.PI * 0.92, 88, 0, 2, col, 0.38);

            // Top-left frost
            DrawFrostBranch(dc, 2, 2, Math.PI * 0.22, 95, 0, 2, col, 0.34);
            DrawFrostBranch(dc, 30, 0, Math.PI * 0.40, 62, 0, 2, col, 0.28);

            // Bottom-left & bottom-right frost connecting into taskbar snowdrifts
            DrawFrostBranch(dc, 2, h - 2, -Math.PI * 0.20, 105, 0, 2, col, 0.38);
            DrawFrostBranch(dc, 34, h, -Math.PI * 0.38, 68, 0, 2, col, 0.30);
            DrawFrostBranch(dc, w - 2, h - 2, -Math.PI * 0.80, 105, 0, 2, col, 0.38);
            DrawFrostBranch(dc, w - 34, h, -Math.PI * 0.62, 68, 0, 2, col, 0.30);
        }
        else if (theme == "christmas")
        {
            DrawPineSprig(dc, w - 4, 4, Math.PI * 0.82, 78);
            DrawPineSprig(dc, w - 16, 2, Math.PI * 0.60, 54);
            DrawPineSprig(dc, 4, 4, Math.PI * 0.18, 68);
        }
        else if (theme == "halloween")
        {
            var webCol = Color.FromArgb(95, 216, 180, 254);
            DrawSpiderWeb(dc, w, 0, Math.PI * 0.5, Math.PI, 110, 6, 5, webCol);
            DrawSpiderWeb(dc, 0, 0, 0, Math.PI * 0.5, 86, 5, 4, webCol);
            DrawSpiderWeb(dc, 0, h, -Math.PI * 0.5, 0, 74, 4, 3, webCol);
        }
        else if (theme == "sakura")
        {
            DrawSakuraTwig(dc, w - 2, 6, Math.PI * 0.82, 88);
            DrawSakuraTwig(dc, 2, 6, Math.PI * 0.18, 72);
        }
        else if (theme == "lunar")
        {
            DrawMiniLantern(dc, w - 28, 16);
            DrawMiniLantern(dc, 28, 16);
        }
    }

    private void DrawTaskbarAccent(DrawingContext dc, double w, double h, double tSec)
    {
        if (_activeTheme is "winter" or "christmas" or "sakura" or "autumn")
        {
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                gc.BeginFigure(new Point(0, h), true, true);
                for (int i = 0; i < DriftBins; i++)
                {
                    double t = (double)i / (DriftBins - 1);
                    double x = t * w;
                    double y = h - _drift[i] * Math.Pow(Math.Sin(t * Math.PI), 0.35);
                    if (i == 0) gc.LineTo(new Point(x, y), true, false);
                    else
                    {
                        double prevT = (double)(i - 1) / (DriftBins - 1);
                        double prevX = prevT * w;
                        double prevY = h - _drift[i - 1] * Math.Pow(Math.Sin(prevT * Math.PI), 0.35);
                        gc.QuadraticBezierTo(new Point(prevX, prevY), new Point((prevX + x) * 0.5, (prevY + y) * 0.5), true, false);
                    }
                }
                gc.LineTo(new Point(w, h), true, false);
            }
            geo.Freeze();

            Color topCol, botCol, rimCol;
            if (_activeTheme == "sakura")
            {
                topCol = Color.FromArgb(165, 255, 210, 232);
                botCol = Color.FromArgb(65, 244, 143, 177);
                rimCol = Color.FromArgb(150, 249, 168, 212);
            }
            else if (_activeTheme == "autumn")
            {
                topCol = Color.FromArgb(160, 253, 186, 116);
                botCol = Color.FromArgb(60, 234, 88, 12);
                rimCol = Color.FromArgb(145, 251, 146, 60);
            }
            else
            {
                // Back depth snow ridge for layered winter snowdrift feel
                if (_activeTheme == "winter")
                {
                    var backGeo = new StreamGeometry();
                    using (var bgc = backGeo.Open())
                    {
                        bgc.BeginFigure(new Point(0, h), true, true);
                        for (int i = 0; i < DriftBins; i++)
                        {
                            double t = (double)i / (DriftBins - 1);
                            double x = t * w;
                            double backH = (_drift[i] * 0.78 + 3.2 + 2.2 * Math.Sin(t * 14.0 + 1.5)) * Math.Pow(Math.Sin(t * Math.PI), 0.30);
                            double y = h - backH;
                            if (i == 0) bgc.LineTo(new Point(x, y), true, false);
                            else
                            {
                                double prevT = (double)(i - 1) / (DriftBins - 1);
                                double prevX = prevT * w;
                                double prevH = (_drift[i - 1] * 0.78 + 3.2 + 2.2 * Math.Sin(prevT * 14.0 + 1.5)) * Math.Pow(Math.Sin(prevT * Math.PI), 0.30);
                                bgc.QuadraticBezierTo(new Point(prevX, h - prevH), new Point((prevX + x) * 0.5, (h - prevH + y) * 0.5), true, false);
                            }
                        }
                        bgc.LineTo(new Point(w, h), true, false);
                    }
                    backGeo.Freeze();
                    var backFill = new LinearGradientBrush(Color.FromArgb(115, 168, 214, 250), Color.FromArgb(45, 120, 178, 232), 90);
                    dc.DrawGeometry(backFill, null, backGeo);
                }

                topCol = Color.FromArgb(215, 240, 248, 255);
                botCol = Color.FromArgb(115, 175, 216, 250);
                rimCol = Color.FromArgb(210, 224, 242, 255);
            }
            var fill = new LinearGradientBrush(topCol, botCol, 90);
            var pen = new Pen(new SolidColorBrush(rimCol), 1.4);
            dc.DrawGeometry(fill, pen, geo);

            // Subtle frost sparkles glinting along the winter snowdrift crest
            if (_activeTheme == "winter")
            {
                for (int s = 3; s < DriftBins - 3; s += 7)
                {
                    double tw = 0.5 + 0.5 * Math.Sin(tSec * 2.2 + s * 1.9);
                    if (tw < 0.55) continue;
                    double t = (double)s / (DriftBins - 1);
                    double sx = t * w;
                    double sy = h - _drift[s] * Math.Pow(Math.Sin(t * Math.PI), 0.35) + 1.0;
                    double sr = 2.0 + tw * 1.6;
                    dc.DrawEllipse(GetGlowBrush(245, 252, 255, (tw - 0.5) * 1.4), null, new Point(sx, sy), sr, sr);
                }
            }
        }

        if (_activeTheme == "christmas")
        {
            int bulbs = Math.Max(14, (int)(w / 72));
            (byte R, byte G, byte B)[] cols = [(255, 212, 96), (248, 113, 113), (74, 222, 128), (147, 197, 253)];
            for (int i = 0; i < bulbs; i++)
            {
                double bx = ((i + 0.5) / bulbs) * w;
                double by = h - 3.5 + Math.Sin(i * 1.4) * 1.6;
                double tw = 0.55 + 0.45 * Math.Sin(tSec * 2.6 + i * 1.7);
                var c = cols[i % cols.Length];
                double rad = 3.5 + tw * 1.5;
                dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, 0.55 + tw * 0.35), null, new Point(bx, by), rad, rad);
            }
        }
        else if (_activeTheme == "lunar")
        {
            double shimmer = Math.Clamp(0.5 + 0.4 * Math.Sin(tSec * 1.8), 0.21, 0.79);
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0, 239, 68, 68), 0.0),
                    new GradientStop(Color.FromArgb(130, 251, 191, 36), 0.2),
                    new GradientStop(Color.FromArgb(220, 254, 240, 138), shimmer),
                    new GradientStop(Color.FromArgb(130, 251, 191, 36), 0.8),
                    new GradientStop(Color.FromArgb(0, 239, 68, 68), 1.0),
                }
            };
            dc.DrawLine(new Pen(brush, 2.2), new Point(0, h - 1.5), new Point(w, h - 1.5));
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!_settings.Enabled || ActualWidth < 10 || ActualHeight < 10) return;
        double w = ActualWidth;
        double h = ActualHeight;
        double tSec = _clock.Elapsed.TotalSeconds;

        // 1. Cached corner artwork
        if (_settings.ShowCorners)
        {
            EnsureCornerCache(w, h);
            if (_cornerCache != null) dc.DrawImage(_cornerCache, new Rect(0, 0, w, h));
        }

        // 2. Taskbar snowdrift / lights / shimmer
        if (_settings.ShowTaskbarDrift)
            DrawTaskbarAccent(dc, w, h, tSec);

        // 3. 60 FPS particles
        for (int i = 0; i < _particles.Length; i++)
        {
            ref readonly var p = ref _particles[i];
            double topFade = Math.Clamp((p.Y + 4) / 40.0, 0.0, 1.0);
            double botFade = Math.Clamp((h - p.Y) / 40.0, 0.0, 1.0);
            double a = p.Alpha * topFade * botFade;
            if (a <= 0.01) continue;

            if (_activeTheme == "winter")
            {
                // Foreground flakes render as delicate rotating 6-point crystal snowflakes
                if (p.R >= 4.4 && p.Variant <= 1)
                {
                    DrawCrystalFlake(dc, p.X, p.Y, p.R * 1.25, p.Rot, a * 0.92);
                }
                else
                {
                    double twinkle = 0.84 + 0.16 * Math.Sin(tSec * 2.4 + p.Phase * 2.0);
                    double rad = p.R * 1.5;
                    dc.DrawEllipse(GetGlowBrush(226, 240, 255, a * twinkle), null, new Point(p.X, p.Y), rad, rad);
                }
            }
            else if (_activeTheme == "christmas")
            {
                (byte R, byte G, byte B)[] pal = [(226, 240, 255), (226, 240, 255), (253, 224, 130), (248, 113, 113), (110, 231, 183)];
                var c = pal[p.Variant];
                double rad = p.R * 1.45;
                dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, a), null, new Point(p.X, p.Y), rad, rad);
            }
            else if (_activeTheme == "summer")
            {
                double pulse = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(tSec * 2.4 + p.Phase * 2));
                (byte R, byte G, byte B)[] pal = [(217, 249, 157), (190, 242, 100), (254, 240, 138), (134, 239, 172), (253, 224, 71)];
                var c = pal[p.Variant];
                double rad = p.R * (1.1 + pulse * 0.55);
                dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, a * pulse), null, new Point(p.X, p.Y), rad, rad);
            }
            else if (_activeTheme == "lunar")
            {
                (byte R, byte G, byte B)[] pal = [(253, 224, 71), (251, 191, 36), (248, 113, 113), (254, 240, 138), (251, 146, 60)];
                var c = pal[p.Variant];
                double rad = p.R * 1.45;
                dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, a), null, new Point(p.X, p.Y), rad, rad);
            }
            else if (_activeTheme == "halloween")
            {
                if (p.Vy < 0 && p.R > 5.5)
                {
                    DrawBat(dc, p.X, p.Y, p.R, tSec * 9.0 + p.Phase, a);
                }
                else
                {
                    (byte R, byte G, byte B)[] pal = [(251, 146, 60), (192, 132, 252), (245, 158, 11), (167, 139, 250), (253, 186, 116)];
                    var c = pal[p.Variant];
                    double rad = p.R * 1.45;
                    dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, a), null, new Point(p.X, p.Y), rad, rad);
                }
            }
            else if (_activeTheme == "sakura")
            {
                (byte R, byte G, byte B)[] pal = [(255, 205, 228), (249, 168, 212), (255, 228, 240), (244, 143, 177), (252, 188, 216)];
                var c = pal[p.Variant];
                DrawPetal(dc, p.X, p.Y, p.R, p.Rot, tSec * 1.6 + p.Phase, Color.FromArgb((byte)(a * 255), c.R, c.G, c.B));
            }
            else if (_activeTheme == "autumn")
            {
                (byte R, byte G, byte B)[] pal = [(251, 146, 60), (245, 158, 11), (239, 68, 68), (253, 186, 116), (234, 88, 12)];
                var c = pal[p.Variant];
                DrawPetal(dc, p.X, p.Y, p.R * 1.05, p.Rot, tSec * 1.4 + p.Phase, Color.FromArgb((byte)(a * 255), c.R, c.G, c.B));
            }
        }

        // 4. Mouse click ripples & trail sparks
        if (_settings.ShowMouseEffects)
        {
            for (int i = 0; i < _ripples.Count; i++)
            {
                var rp = _ripples[i];
                double fade = Math.Clamp(rp.Life / rp.MaxLife, 0.0, 1.0);
                byte a = (byte)(fade * fade * 155);
                if (a < 2) continue;
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, rp.Cr, rp.Cg, rp.Cb)), 1.4 + fade * 0.8);
                dc.DrawEllipse(null, pen, new Point(rp.X, rp.Y), rp.Radius, rp.Radius);
            }

            for (int i = 0; i < _trails.Count; i++)
            {
                var s = _trails[i];
                double fade = Math.Clamp(s.Life / s.MaxLife, 0.0, 1.0);
                if (fade <= 0.02) continue;
                if (s.IsPetal)
                {
                    DrawPetal(dc, s.X, s.Y, s.R * (0.65 + fade * 0.45), s.Rot, s.Rot * 0.7,
                        Color.FromArgb((byte)(fade * 215), s.Cr, s.Cg, s.Cb));
                }
                else
                {
                    double rad = s.R * (0.6 + fade * 0.8);
                    dc.DrawEllipse(GetGlowBrush(s.Cr, s.Cg, s.Cb, fade * 0.85), null, new Point(s.X, s.Y), rad, rad);
                }
            }
        }
    }

    private bool TryGetLocalCursor(out Point local)
    {
        local = default;
        if (!GetCursorPos(out var pt)) return false;
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget == null) return false;
        var dip = source.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y));
        var win = Window.GetWindow(this);
        if (win == null) return false;
        local = new Point(dip.X - win.Left, dip.Y - win.Top);
        return true;
    }

    private (byte R, byte G, byte B) PickThemeSparkColor()
    {
        (byte R, byte G, byte B)[] pal = _activeTheme switch
        {
            "christmas" => [(253, 224, 130), (248, 113, 113), (110, 231, 183), (226, 240, 255)],
            "halloween" => [(251, 146, 60), (192, 132, 252), (245, 158, 11), (167, 139, 250)],
            "sakura" => [(255, 205, 228), (249, 168, 212), (255, 228, 240), (244, 143, 177)],
            "summer" => [(217, 249, 157), (190, 242, 100), (254, 240, 138), (134, 239, 172)],
            "autumn" => [(251, 146, 60), (245, 158, 11), (239, 68, 68), (253, 186, 116)],
            "lunar" => [(253, 224, 71), (251, 191, 36), (248, 113, 113), (254, 240, 138)],
            _ => [(214, 234, 255), (186, 224, 255), (235, 246, 255), (156, 208, 252)],
        };
        return pal[_rng.Next(pal.Length)];
    }

    private void SpawnTrailSpark(double x, double y, double inheritVx, double inheritVy)
    {
        var (r, g, b) = PickThemeSparkColor();
        double angle = _rng.NextDouble() * Math.PI * 2;
        double spd = 8 + _rng.NextDouble() * 24;
        bool isPetal = _activeTheme is "sakura" or "autumn";
        double life = 0.45 + _rng.NextDouble() * 0.35;
        _trails.Add(new TrailSpark
        {
            X = x + (_rng.NextDouble() - 0.5) * 6,
            Y = y + (_rng.NextDouble() - 0.5) * 6,
            Vx = inheritVx + Math.Cos(angle) * spd,
            Vy = inheritVy + Math.Sin(angle) * spd,
            R = isPetal ? 3.2 + _rng.NextDouble() * 1.8 : 2.2 + _rng.NextDouble() * 1.6,
            Life = life,
            MaxLife = life,
            Rot = _rng.NextDouble() * Math.PI * 2,
            VRot = (_rng.NextDouble() - 0.5) * 5.0,
            Cr = r,
            Cg = g,
            Cb = b,
            IsPetal = isPetal,
        });
    }

    private void SpawnClickEffect(double x, double y)
    {
        var (r, g, b) = PickThemeSparkColor();
        if (_ripples.Count < 12)
        {
            _ripples.Add(new ClickRipple
            {
                X = x,
                Y = y,
                Radius = 4,
                MaxRadius = 38 + _rng.NextDouble() * 14,
                Life = 0.48,
                MaxLife = 0.48,
                Cr = r,
                Cg = g,
                Cb = b,
            });
        }
        bool isPetal = _activeTheme is "sakura" or "autumn";
        for (int i = 0; i < 9 && _trails.Count < 150; i++)
        {
            var c = PickThemeSparkColor();
            double angle = (i / 9.0) * Math.PI * 2 + (_rng.NextDouble() - 0.5) * 0.35;
            double spd = 42 + _rng.NextDouble() * 46;
            double life = 0.50 + _rng.NextDouble() * 0.30;
            _trails.Add(new TrailSpark
            {
                X = x,
                Y = y,
                Vx = Math.Cos(angle) * spd,
                Vy = Math.Sin(angle) * spd,
                R = isPetal ? 3.8 + _rng.NextDouble() * 1.6 : 2.6 + _rng.NextDouble() * 1.8,
                Life = life,
                MaxLife = life,
                Rot = _rng.NextDouble() * Math.PI * 2,
                VRot = (_rng.NextDouble() - 0.5) * 6.5,
                Cr = c.R,
                Cg = c.G,
                Cb = c.B,
                IsPetal = isPetal,
            });
        }
    }

    private static void DrawCrystalFlake(DrawingContext dc, double x, double y, double r, double rot, double alpha)
    {
        byte a = (byte)Math.Clamp(alpha * 255, 0, 255);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, 232, 245, 255)), Math.Max(0.85, r * 0.14))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        var subPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 0.78), 210, 236, 255)), Math.Max(0.65, r * 0.10))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        for (int k = 0; k < 6; k++)
        {
            double angle = rot + k * Math.PI / 3.0;
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            dc.DrawLine(pen, new Point(x, y), new Point(x + cos * r, y + sin * r));

            // Tiny crystalline side branches at 62% of each arm
            double bx = x + cos * (r * 0.62);
            double by = y + sin * (r * 0.62);
            double bLen = r * 0.34;
            double a1 = angle + 0.65, a2 = angle - 0.65;
            dc.DrawLine(subPen, new Point(bx, by), new Point(bx + Math.Cos(a1) * bLen, by + Math.Sin(a1) * bLen));
            dc.DrawLine(subPen, new Point(bx, by), new Point(bx + Math.Cos(a2) * bLen, by + Math.Sin(a2) * bLen));
        }
    }

    private static void DrawPetal(DrawingContext dc, double x, double y, double r, double rot, double tumble, Color col)
    {
        double sy = 0.5 + 0.5 * Math.Abs(Math.Cos(tumble));
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new RotateTransform(rot * 180.0 / Math.PI));
        dc.PushTransform(new ScaleTransform(1.0, sy));
        dc.DrawEllipse(new SolidColorBrush(col), null, new Point(0, 0), r * 0.65, r);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private static void DrawBat(DrawingContext dc, double x, double y, double r, double flap, double alpha)
    {
        double wingY = Math.Sin(flap) * r * 0.45;
        var geo = new StreamGeometry();
        using (var gc = geo.Open())
        {
            gc.BeginFigure(new Point(x, y), true, true);
            gc.QuadraticBezierTo(new Point(x - r * 0.6, y - r * 0.5 + wingY), new Point(x - r, y + wingY), true, false);
            gc.QuadraticBezierTo(new Point(x - r * 0.45, y + r * 0.25), new Point(x, y + r * 0.25), true, false);
            gc.QuadraticBezierTo(new Point(x + r * 0.45, y + r * 0.25), new Point(x + r, y + wingY), true, false);
            gc.QuadraticBezierTo(new Point(x + r * 0.6, y - r * 0.5 + wingY), new Point(x, y), true, false);
        }
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(alpha * 175), 216, 180, 254)), null, geo);
    }
}

