using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace WinSeasonFX;

/// <summary>
/// Renders rich, non-intrusive holiday & seasonal Easter egg spectacles (~6.5s each):
/// - christmas: Santa sleigh & reindeer flying across the sky + falling gift boxes
/// - lunar:     Multi-wave Chinese New Year peony fireworks + red envelopes
/// - halloween: Glowing full moon + flying witch broomstick + jack-o'-lanterns
/// - winter:    Shimmering Aurora Borealis curtains + giant crystal snowflakes
/// - starry:    Perseid meteor shower (10 staggered shooting stars)
/// - rain:      Soft distant lightning shimmer + pastel rainbow arc
/// - sakura:    Romantic Sakura Storm petal ribbon whirlwind
/// - summer:    Firefly galaxy spiral vortex
/// - autumn:    Golden autumn maple whirlwind
/// </summary>
public sealed class EasterEggRenderer
{
    private struct EggParticle
    {
        public double X, Y, Vx, Vy, Size, Rot, VRot, Life, MaxLife, Delay;
        public byte R, G, B;
        public int Kind; // theme-specific subtype
    }

    private struct FireworkBurst
    {
        public double X, Y, Delay;
        public bool Detonated;
        public byte R, G, B;
    }

    private readonly Random _rng = new();
    private readonly List<EggParticle> _items = new(160);
    private readonly List<FireworkBurst> _bursts = new(8);

    private bool _active;
    private string _theme = "winter";
    private double _elapsed;
    private double _duration = 6.5;
    private double _autoCooldown;
    private double _startupWait = 3.5;
    private DateTime _lastHolidayGreetingDate = DateTime.MinValue;

    public bool IsActive => _active;

    public EasterEggRenderer()
    {
        // Ambient surprise interval on holiday days (12–18 minutes)
        _autoCooldown = 720 + _rng.NextDouble() * 360;
    }

    public static readonly (string Id, string Label)[] AllEggOptions =
    [
        ("current", "✨ 跟随当前主题"),
        ("christmas", "🎄 圣诞驯鹿雪橇 & 礼物雨"),
        ("lunar", "🏮 新春烟花盛放 & 红包雨"),
        ("halloween", "🎃 满月女巫扫帚 & 魔法南瓜"),
        ("winter", "❄️ 极地极光幕布 & 巨型冰晶"),
        ("starry", "🌌 英仙座流星雨"),
        ("rain", "🌧️ 雨后梦幻彩虹"),
        ("sakura", "🌸 浪漫樱吹雪旋风"),
        ("summer", "🌟 萤火虫星河漩涡"),
        ("autumn", "🍁 金秋旋风枫叶雨"),
    ];

    public static string LabelOf(string theme) => theme switch
    {
        "christmas" => "🎄 圣诞驯鹿雪橇 & 礼物雨",
        "lunar" => "🏮 新春烟花盛放 & 红包雨",
        "halloween" => "🎃 满月女巫扫帚 & 魔法南瓜",
        "winter" => "❄️ 极地极光幕布 & 巨型冰晶",
        "starry" => "🌌 英仙座流星雨",
        "rain" => "🌧️ 雨后梦幻彩虹",
        "sakura" => "🌸 浪漫樱吹雪旋风",
        "summer" => "🌟 萤火虫星河漩涡",
        "autumn" => "🍁 金秋旋风枫叶雨",
        _ => "✨ 节日彩蛋",
    };

    public void Trigger(string theme, double w, double h)
    {
        if (w < 100 || h < 100) return;
        _theme = theme;
        _active = true;
        _elapsed = 0;
        _duration = theme is "lunar" or "christmas" or "winter" ? 7.2 : 6.4;
        _items.Clear();
        _bursts.Clear();
        _autoCooldown = 780 + _rng.NextDouble() * 420; // Reset ambient cooldown (13–20 min)

        switch (theme)
        {
            case "christmas":
                // Falling wrapped gift boxes dropped along the sleigh's path
                (byte R, byte G, byte B)[] giftCols = [(239, 68, 68), (34, 197, 94), (250, 204, 21), (96, 165, 250), (244, 114, 182)];
                for (int i = 0; i < 8; i++)
                {
                    var c = giftCols[i % giftCols.Length];
                    double delay = 0.8 + i * 0.55;
                    double frac = Math.Clamp(delay / (_duration * 0.78), 0.1, 0.88);
                    _items.Add(new EggParticle
                    {
                        X = w * frac,
                        Y = h * (0.14 + 0.04 * Math.Sin(frac * Math.PI * 2)),
                        Vx = (_rng.NextDouble() - 0.5) * 28,
                        Vy = 70 + _rng.NextDouble() * 35,
                        Size = 11 + _rng.NextDouble() * 4,
                        Rot = (_rng.NextDouble() - 0.5) * 0.5,
                        VRot = (_rng.NextDouble() - 0.5) * 1.4,
                        Life = 4.6,
                        MaxLife = 4.6,
                        Delay = delay,
                        R = c.R, G = c.G, B = c.B,
                        Kind = 1,
                    });
                }
                break;

            case "lunar":
                // 5 staggered firework bursts + floating red envelopes
                (byte R, byte G, byte B)[] fwCols = [(255, 86, 86), (253, 224, 71), (251, 146, 60), (244, 114, 182), (255, 215, 96)];
                for (int i = 0; i < 5; i++)
                {
                    var c = fwCols[i % fwCols.Length];
                    _bursts.Add(new FireworkBurst
                    {
                        X = w * (0.16 + i * 0.17 + (_rng.NextDouble() - 0.5) * 0.06),
                        Y = h * (0.16 + _rng.NextDouble() * 0.24),
                        Delay = 0.25 + i * 0.85,
                        R = c.R, G = c.G, B = c.B,
                    });
                }
                for (int i = 0; i < 12; i++)
                {
                    _items.Add(new EggParticle
                    {
                        X = w * (0.08 + _rng.NextDouble() * 0.84),
                        Y = -20 - _rng.NextDouble() * 80,
                        Vx = (_rng.NextDouble() - 0.5) * 32,
                        Vy = 78 + _rng.NextDouble() * 42,
                        Size = 11 + _rng.NextDouble() * 3,
                        Rot = (_rng.NextDouble() - 0.5) * 0.4,
                        VRot = (_rng.NextDouble() - 0.5) * 1.6,
                        Life = 6.2,
                        MaxLife = 6.2,
                        Delay = 0.4 + _rng.NextDouble() * 2.0,
                        R = 235, G = 46, B = 52,
                        Kind = 2, // Red envelope
                    });
                }
                break;

            case "starry":
                // 11 staggered bright meteors
                for (int i = 0; i < 11; i++)
                {
                    _items.Add(new EggParticle
                    {
                        X = w * (0.22 + _rng.NextDouble() * 0.78),
                        Y = h * (0.02 + _rng.NextDouble() * 0.34),
                        Vx = -(520 + _rng.NextDouble() * 340),
                        Vy = 190 + _rng.NextDouble() * 140,
                        Size = 2.6 + _rng.NextDouble() * 1.8,
                        Life = 0.85 + _rng.NextDouble() * 0.35,
                        MaxLife = 1.15,
                        Delay = i * 0.42 + _rng.NextDouble() * 0.15,
                        R = i % 3 == 0 ? (byte)254 : (byte)224,
                        G = i % 3 == 0 ? (byte)240 : (byte)242,
                        B = i % 3 == 0 ? (byte)168 : (byte)255,
                    });
                }
                break;

            case "winter":
                // Giant slow-rotating crystal snowflakes drifting under the aurora
                for (int i = 0; i < 14; i++)
                {
                    _items.Add(new EggParticle
                    {
                        X = w * (0.05 + _rng.NextDouble() * 0.9),
                        Y = -20 - _rng.NextDouble() * 120,
                        Vx = (_rng.NextDouble() - 0.35) * 28,
                        Vy = 46 + _rng.NextDouble() * 28,
                        Size = 14 + _rng.NextDouble() * 12,
                        Rot = _rng.NextDouble() * Math.PI * 2,
                        VRot = (_rng.NextDouble() - 0.5) * 1.2,
                        Life = 6.8,
                        MaxLife = 6.8,
                        Delay = _rng.NextDouble() * 1.6,
                        R = 220, G = 244, B = 255,
                    });
                }
                break;

            case "sakura":
            case "autumn":
                // Sweeping diagonal wind ribbon of 52 petals / maple leaves
                bool isSakura = theme == "sakura";
                (byte R, byte G, byte B)[] pal = isSakura
                    ? [(255, 205, 228), (249, 168, 212), (255, 228, 240), (244, 143, 177)]
                    : [(251, 146, 60), (245, 158, 11), (239, 68, 68), (253, 186, 116)];
                for (int i = 0; i < 52; i++)
                {
                    var c = pal[i % pal.Length];
                    _items.Add(new EggParticle
                    {
                        X = -30 - _rng.NextDouble() * 180,
                        Y = h * (0.05 + _rng.NextDouble() * 0.72),
                        Vx = 240 + _rng.NextDouble() * 220,
                        Vy = 25 + _rng.NextDouble() * 85,
                        Size = (isSakura ? 6.5 : 8.0) + _rng.NextDouble() * 4.5,
                        Rot = _rng.NextDouble() * Math.PI * 2,
                        VRot = (_rng.NextDouble() - 0.5) * 5.5,
                        Life = 5.4,
                        MaxLife = 5.4,
                        Delay = _rng.NextDouble() * 1.8,
                        R = c.R, G = c.G, B = c.B,
                    });
                }
                break;

            case "summer":
                // Firefly spiral vortex
                for (int i = 0; i < 42; i++)
                {
                    double ang = (i / 42.0) * Math.PI * 4.0;
                    _items.Add(new EggParticle
                    {
                        X = w * 0.5,
                        Y = h * 0.45,
                        Vx = ang, // store phase angle
                        Vy = 35 + (i / 42.0) * Math.Min(w, h) * 0.34, // target orbit radius
                        Size = 3.2 + _rng.NextDouble() * 2.8,
                        Life = 6.2,
                        MaxLife = 6.2,
                        Delay = (i / 42.0) * 0.9,
                        R = i % 2 == 0 ? (byte)217 : (byte)254,
                        G = i % 2 == 0 ? (byte)249 : (byte)240,
                        B = i % 2 == 0 ? (byte)157 : (byte)138,
                    });
                }
                break;

            case "halloween":
                // Floating glowing jack-o'-lanterns & purple magic sparkles
                for (int i = 0; i < 7; i++)
                {
                    _items.Add(new EggParticle
                    {
                        X = w * (0.12 + i * 0.13),
                        Y = h + 25 + _rng.NextDouble() * 60,
                        Vx = (_rng.NextDouble() - 0.5) * 24,
                        Vy = -(62 + _rng.NextDouble() * 34),
                        Size = 14 + _rng.NextDouble() * 5,
                        Rot = _rng.NextDouble() * Math.PI * 2,
                        Life = 6.0,
                        MaxLife = 6.0,
                        Delay = 0.4 + i * 0.32,
                        R = 251, G = 146, B = 60,
                        Kind = 1,
                    });
                }
                break;
        }
    }

    public void Update(double dt, double w, double h, string currentTheme, SnowSettings settings, Action<string>? onHolidayGreeting = null)
    {
        if (!_active)
        {
            if (settings.HolidayEasterEggs && w > 100 && h > 100)
            {
                var holiday = ThemeResolver.GetHolidayToday(DateTime.Now, settings);
                if (holiday.IsHoliday)
                {
                    // 1) Greeting spectacle + tray balloon once on holiday/anniversary startup or rollover
                    if (_lastHolidayGreetingDate != DateTime.Today)
                    {
                        _startupWait -= dt;
                        if (_startupWait <= 0)
                        {
                            _lastHolidayGreetingDate = DateTime.Today;
                            App.LogDiag($"Holiday day greeting Easter egg: {holiday.Name} -> {holiday.EggTheme}");
                            Trigger(holiday.EggTheme, w, h);
                            onHolidayGreeting?.Invoke(holiday.Name);
                        }
                    }
                    else
                    {
                        // 2) Occasional ambient surprises throughout the holiday day
                        _autoCooldown -= dt;
                        if (_autoCooldown <= 0)
                        {
                            App.LogDiag($"Holiday ambient Easter egg: {holiday.Name} -> {holiday.EggTheme}");
                            Trigger(holiday.EggTheme, w, h);
                        }
                    }
                }
            }
            return;
        }

        _elapsed += dt;
        if (_elapsed >= _duration)
        {
            _active = false;
            _items.Clear();
            _bursts.Clear();
            return;
        }

        // Detonate scheduled lunar fireworks
        if (_theme == "lunar")
        {
            for (int i = 0; i < _bursts.Count; i++)
            {
                var b = _bursts[i];
                if (!b.Detonated && _elapsed >= b.Delay)
                {
                    b.Detonated = true;
                    _bursts[i] = b;
                    SpawnFireworkSparks(b.X, b.Y, b.R, b.G, b.B);
                }
            }
        }

        for (int i = _items.Count - 1; i >= 0; i--)
        {
            var p = _items[i];
            if (_elapsed < p.Delay) continue;
            p.Life -= dt;
            if (p.Life <= 0) { _items.RemoveAt(i); continue; }

            if (_theme == "summer")
            {
                // Orbit spiral
                double age = p.MaxLife - p.Life;
                double expand = Math.Sin(Math.Clamp(age / p.MaxLife, 0, 1) * Math.PI);
                double rad = p.Vy * expand;
                double ang = p.Vx + age * 1.9;
                p.X = w * 0.5 + Math.Cos(ang) * rad;
                p.Y = h * 0.46 + Math.Sin(ang) * rad * 0.62;
            }
            else
            {
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Rot += p.VRot * dt;
                if (_theme == "lunar" && p.Kind == 0)
                {
                    // Firework gravity + drag
                    p.Vy += 95.0 * dt;
                    p.Vx *= 0.975;
                    p.Vy *= 0.985;
                }
                else if (_theme is "sakura" or "autumn")
                {
                    p.Y += Math.Sin(_elapsed * 3.2 + p.Rot) * 28.0 * dt;
                }
            }
            _items[i] = p;
        }
    }

    private void SpawnFireworkSparks(double cx, double cy, byte r, byte g, byte b)
    {
        const int count = 26;
        for (int k = 0; k < count; k++)
        {
            double ang = (k / (double)count) * Math.PI * 2 + (_rng.NextDouble() - 0.5) * 0.14;
            double spd = 65 + _rng.NextDouble() * 115;
            _items.Add(new EggParticle
            {
                X = cx, Y = cy,
                Vx = Math.Cos(ang) * spd,
                Vy = Math.Sin(ang) * spd,
                Size = 2.4 + _rng.NextDouble() * 1.6,
                Life = 1.45 + _rng.NextDouble() * 0.45,
                MaxLife = 1.9,
                Delay = 0,
                R = r, G = g, B = b,
                Kind = 0,
            });
        }
    }

    public void Render(DrawingContext dc, double w, double h, double tSec)
    {
        if (!_active) return;

        double env = Math.Clamp(_elapsed / 0.65, 0, 1) * Math.Clamp((_duration - _elapsed) / 0.9, 0, 1);
        if (env <= 0.01) return;

        switch (_theme)
        {
            case "winter":
                RenderAurora(dc, w, h, tSec, env);
                RenderGiantFlakes(dc);
                break;

            case "christmas":
                RenderSantaSleigh(dc, w, h, env);
                RenderGiftBoxes(dc);
                break;

            case "lunar":
                RenderLunarFireworks(dc);
                break;

            case "halloween":
                RenderHalloweenMoonAndWitch(dc, w, h, env);
                RenderPumpkins(dc, tSec);
                break;

            case "starry":
                RenderMeteorShower(dc);
                break;

            case "rain":
                RenderRainRainbow(dc, w, h, env);
                break;

            case "sakura":
            case "autumn":
                RenderPetalStorm(dc, tSec);
                break;

            case "summer":
                RenderFireflyGalaxy(dc, tSec);
                break;
        }
    }

    private static void RenderAurora(DrawingContext dc, double w, double h, double tSec, double env)
    {
        (byte R, byte G, byte B, double Offset, double Height)[] bands =
        [
            (52, 211, 153, 0.0, 0.24),
            (56, 189, 248, 1.4, 0.20),
            (167, 139, 250, 2.7, 0.17),
        ];

        foreach (var b in bands)
        {
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                gc.BeginFigure(new Point(0, 0), true, true);
                const int segs = 28;
                for (int i = 0; i <= segs; i++)
                {
                    double t = (double)i / segs;
                    double x = t * w;
                    double y = h * b.Height * (0.62 + 0.38 * Math.Sin(t * 7.0 + tSec * 1.2 + b.Offset) * Math.Cos(t * 3.0 - tSec * 0.7));
                    gc.LineTo(new Point(x, y), false, false);
                }
                gc.LineTo(new Point(w, 0), false, false);
            }
            geo.Freeze();

            byte aTop = (byte)(env * 92);
            var grad = new LinearGradientBrush(Color.FromArgb(aTop, b.R, b.G, b.B), Color.FromArgb(0, b.R, b.G, b.B), 90);
            grad.Freeze();
            dc.DrawGeometry(grad, null, geo);
        }
    }

    private void RenderGiantFlakes(DrawingContext dc)
    {
        foreach (var p in _items)
        {
            if (_elapsed < p.Delay) continue;
            double fade = Math.Clamp(p.Life / p.MaxLife, 0, 1);
            byte a = (byte)(fade * 205);
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, p.R, p.G, p.B)), 1.5)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            pen.Freeze();
            for (int k = 0; k < 6; k++)
            {
                double ang = p.Rot + k * Math.PI / 3.0;
                double cos = Math.Cos(ang), sin = Math.Sin(ang);
                dc.DrawLine(pen, new Point(p.X, p.Y), new Point(p.X + cos * p.Size, p.Y + sin * p.Size));
                double bx = p.X + cos * p.Size * 0.62;
                double by = p.Y + sin * p.Size * 0.62;
                double bl = p.Size * 0.34;
                dc.DrawLine(pen, new Point(bx, by), new Point(bx + Math.Cos(ang + 0.65) * bl, by + Math.Sin(ang + 0.65) * bl));
                dc.DrawLine(pen, new Point(bx, by), new Point(bx + Math.Cos(ang - 0.65) * bl, by + Math.Sin(ang - 0.65) * bl));
            }
        }
    }

    private void RenderSantaSleigh(DrawingContext dc, double w, double h, double env)
    {
        double progress = Math.Clamp(_elapsed / (_duration * 0.85), 0, 1.15);
        double sx = -120 + progress * (w + 260);
        double sy = h * (0.14 + 0.04 * Math.Sin(progress * Math.PI * 2.2));

        // Golden stardust ribbon behind sleigh (Absolute mapping for exact screen-space gradient)
        var trailBrush = new LinearGradientBrush(
            Color.FromArgb((byte)(env * 195), 254, 240, 138),
            Color.FromArgb(0, 251, 191, 36),
            new Point(sx - 12, sy + 6),
            new Point(sx - 190, sy + 20))
        {
            MappingMode = BrushMappingMode.Absolute,
        };
        trailBrush.Freeze();
        var trailPen = new Pen(trailBrush, 3.6) { StartLineCap = PenLineCap.Round };
        trailPen.Freeze();
        dc.DrawLine(trailPen, new Point(sx - 12, sy + 6), new Point(sx - 190, sy + 20));

        // Twinkling stardust motes along the trail
        var starBrush = new SolidColorBrush(Color.FromArgb((byte)(env * 220), 254, 249, 195));
        starBrush.Freeze();
        for (int k = 1; k <= 7; k++)
        {
            double tx = sx - 20 - k * 21;
            double ty = sy + 6 + k * 2.0 + Math.Sin(_elapsed * 10 + k * 1.3) * 4.5;
            double sr = Math.Max(1.0, 2.8 - k * 0.28);
            dc.DrawEllipse(starBrush, null, new Point(tx, ty), sr, sr);
        }

        // Sleigh body + Santa hat + runner
        var goldPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(env * 235), 253, 224, 71)), 2.2) { StartLineCap = PenLineCap.Round };
        goldPen.Freeze();
        var redBrush = new SolidColorBrush(Color.FromArgb((byte)(env * 235), 220, 38, 38));
        redBrush.Freeze();
        var whiteBrush = new SolidColorBrush(Color.FromArgb((byte)(env * 245), 255, 255, 255));
        whiteBrush.Freeze();
        // Santa silhouette in sleigh
        dc.DrawEllipse(redBrush, null, new Point(sx - 8, sy - 10), 6.5, 6.5);
        dc.DrawEllipse(whiteBrush, null, new Point(sx - 13, sy - 15), 2.5, 2.5);
        dc.DrawRoundedRectangle(redBrush, goldPen, new Rect(sx - 26, sy - 6, 34, 14), 4, 4);
        dc.DrawLine(goldPen, new Point(sx - 30, sy + 11), new Point(sx + 16, sy + 11));

        // Reindeer silhouettes pulling ahead with glowing red nose
        var deerBrush = new SolidColorBrush(Color.FromArgb((byte)(env * 215), 254, 215, 170));
        deerBrush.Freeze();
        for (int r = 1; r <= 2; r++)
        {
            double dx = sx + 28 * r;
            double dy = sy - 3 + Math.Sin(_elapsed * 9 + r) * 3.0;
            dc.DrawLine(goldPen, new Point(sx + 8, sy + 1), new Point(dx - 6, dy + 2));
            dc.DrawEllipse(deerBrush, null, new Point(dx, dy), 7.5, 4.2);
            dc.DrawEllipse(deerBrush, null, new Point(dx + 7, dy - 4), 3.6, 3.2);
            if (r == 2)
            {
                var nose = new SolidColorBrush(Color.FromArgb((byte)(env * 255), 248, 68, 68));
                nose.Freeze();
                dc.DrawEllipse(nose, null, new Point(dx + 11, dy - 4), 2.4, 2.4);
            }
        }
    }

    private void RenderGiftBoxes(DrawingContext dc)
    {
        var ribbonBrush = new SolidColorBrush(Color.FromArgb(230, 254, 240, 138));
        ribbonBrush.Freeze();
        foreach (var p in _items)
        {
            if (_elapsed < p.Delay) continue;
            double fade = Math.Clamp(p.Life / p.MaxLife, 0, 1);
            var boxBrush = new SolidColorBrush(Color.FromArgb((byte)(fade * 235), p.R, p.G, p.B));
            boxBrush.Freeze();
            dc.PushTransform(new TranslateTransform(p.X, p.Y));
            dc.PushTransform(new RotateTransform(p.Rot * 180 / Math.PI));
            double s = p.Size;
            dc.DrawRoundedRectangle(boxBrush, null, new Rect(-s * 0.5, -s * 0.5, s, s), 2, 2);
            dc.DrawRectangle(ribbonBrush, null, new Rect(-1.3, -s * 0.5, 2.6, s));
            dc.DrawRectangle(ribbonBrush, null, new Rect(-s * 0.5, -1.3, s, 2.6));
            dc.Pop();
            dc.Pop();
        }
    }

    private void RenderLunarFireworks(DrawingContext dc)
    {
        var goldBrush = new SolidColorBrush(Color.FromArgb(230, 253, 224, 71));
        goldBrush.Freeze();
        foreach (var p in _items)
        {
            if (_elapsed < p.Delay) continue;
            double fade = Math.Clamp(p.Life / p.MaxLife, 0, 1);
            if (p.Kind == 2)
            {
                // Red envelope (红包)
                var red = new SolidColorBrush(Color.FromArgb((byte)(fade * 235), 225, 29, 48));
                red.Freeze();
                dc.PushTransform(new TranslateTransform(p.X, p.Y));
                dc.PushTransform(new RotateTransform(p.Rot * 180 / Math.PI));
                dc.DrawRoundedRectangle(red, null, new Rect(-p.Size * 0.42, -p.Size * 0.58, p.Size * 0.84, p.Size * 1.16), 2, 2);
                dc.DrawEllipse(goldBrush, null, new Point(0, -p.Size * 0.12), p.Size * 0.22, p.Size * 0.22);
                dc.Pop();
                dc.Pop();
            }
            else
            {
                // Firework spark with short luminous tail
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(fade * 240), p.R, p.G, p.B)), p.Size * 0.85)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                };
                pen.Freeze();
                dc.DrawLine(pen, new Point(p.X, p.Y), new Point(p.X - p.Vx * 0.06, p.Y - p.Vy * 0.06));
            }
        }
    }

    private void RenderHalloweenMoonAndWitch(DrawingContext dc, double w, double h, double env)
    {
        // Glowing Harvest Moon in upper right
        var moonPos = new Point(w * 0.82, h * 0.18);
        var halo = new RadialGradientBrush(Color.FromArgb((byte)(env * 95), 253, 186, 116), Color.FromArgb(0, 168, 85, 247));
        halo.Freeze();
        dc.DrawEllipse(halo, null, moonPos, 92, 92);
        var moon = new SolidColorBrush(Color.FromArgb((byte)(env * 210), 254, 243, 199));
        moon.Freeze();
        dc.DrawEllipse(moon, null, moonPos, 36, 36);

        // Flying witch silhouette + purple stardust trail
        double progress = Math.Clamp(_elapsed / (_duration * 0.85), 0, 1.15);
        double wx = w + 80 - progress * (w + 200);
        double wy = h * (0.20 + 0.05 * Math.Sin(progress * Math.PI * 2.5));

        var trail = new Pen(new SolidColorBrush(Color.FromArgb((byte)(env * 165), 192, 132, 252)), 2.8) { StartLineCap = PenLineCap.Round };
        trail.Freeze();
        dc.DrawLine(trail, new Point(wx + 12, wy + 2), new Point(wx + 135, wy + 12));

        var sil = new SolidColorBrush(Color.FromArgb((byte)(env * 225), 34, 18, 62));
        sil.Freeze();
        // Broomstick + hat silhouette
        dc.DrawLine(new Pen(sil, 2.4), new Point(wx - 22, wy + 4), new Point(wx + 24, wy + 1));
        var hat = new StreamGeometry();
        using (var gc = hat.Open())
        {
            gc.BeginFigure(new Point(wx - 10, wy - 4), true, true);
            gc.LineTo(new Point(wx + 2, wy - 20), false, false);
            gc.LineTo(new Point(wx + 10, wy - 4), false, false);
        }
        hat.Freeze();
        dc.DrawGeometry(sil, null, hat);
        dc.DrawEllipse(sil, null, new Point(wx, wy - 2), 9, 5);
    }

    private void RenderPumpkins(DrawingContext dc, double tSec)
    {
        foreach (var p in _items)
        {
            if (_elapsed < p.Delay) continue;
            double fade = Math.Clamp(p.Life / p.MaxLife, 0, 1);
            double x = p.X + Math.Sin(tSec * 2.4 + p.Rot) * 14;
            var orange = new SolidColorBrush(Color.FromArgb((byte)(fade * 225), 249, 115, 22));
            var eye = new SolidColorBrush(Color.FromArgb((byte)(fade * 240), 254, 240, 138));
            orange.Freeze();
            eye.Freeze();
            dc.DrawEllipse(orange, null, new Point(x, p.Y), p.Size, p.Size * 0.82);
            dc.DrawEllipse(eye, null, new Point(x - p.Size * 0.32, p.Y - p.Size * 0.14), p.Size * 0.16, p.Size * 0.16);
            dc.DrawEllipse(eye, null, new Point(x + p.Size * 0.32, p.Y - p.Size * 0.14), p.Size * 0.16, p.Size * 0.16);
        }
    }

    private void RenderMeteorShower(DrawingContext dc)
    {
        foreach (var p in _items)
        {
            if (_elapsed < p.Delay) continue;
            double fade = Math.Clamp(p.Life / p.MaxLife, 0, 1);
            var head = new Point(p.X, p.Y);
            var tail = new Point(p.X - p.Vx * 0.16, p.Y - p.Vy * 0.16);
            var grad = new LinearGradientBrush(Color.FromArgb((byte)(fade * 245), p.R, p.G, p.B), Color.FromArgb(0, 120, 165, 255), head, tail)
            {
                MappingMode = BrushMappingMode.Absolute,
            };
            grad.Freeze();
            var pen = new Pen(grad, p.Size * 0.78) { StartLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawLine(pen, head, tail);
            var glow = new RadialGradientBrush(Color.FromArgb((byte)(fade * 245), 255, 255, 255), Color.FromArgb(0, p.R, p.G, p.B));
            glow.Freeze();
            dc.DrawEllipse(glow, null, head, p.Size * 2.1, p.Size * 2.1);
        }
    }

    private void RenderRainRainbow(DrawingContext dc, double w, double h, double env)
    {
        // Brief soft lightning shimmer at the very start
        if (_elapsed < 0.35)
        {
            double flash = Math.Sin((_elapsed / 0.35) * Math.PI) * 0.18;
            var flashBrush = new SolidColorBrush(Color.FromArgb((byte)(flash * 255), 220, 238, 255));
            flashBrush.Freeze();
            dc.DrawRectangle(flashBrush, null, new Rect(0, 0, w, h * 0.55));
        }

        // Translucent pastel rainbow arching across the upper sky
        double rainbowEnv = Math.Clamp((_elapsed - 0.3) / 1.0, 0, 1) * Math.Clamp((_duration - _elapsed) / 1.1, 0, 1);
        if (rainbowEnv <= 0.01) return;

        (byte R, byte G, byte B)[] arcCols =
        [
            (248, 113, 113), (251, 146, 60), (253, 224, 71),
            (74, 222, 128), (96, 165, 250), (167, 139, 250)
        ];

        double cx = w * 0.5;
        double cy = h * 0.62;
        double baseRx = w * 0.44;
        double baseRy = h * 0.50;

        for (int i = 0; i < arcCols.Length; i++)
        {
            var c = arcCols[i];
            double rx = baseRx - i * 8.5;
            double ry = baseRy - i * 8.5;
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                gc.BeginFigure(new Point(cx - rx, cy), false, false);
                gc.ArcTo(new Point(cx + rx, cy), new Size(rx, ry), 0, false, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(rainbowEnv * 72), c.R, c.G, c.B)), 8.5);
            pen.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }
    }

    private void RenderPetalStorm(DrawingContext dc, double tSec)
    {
        foreach (var p in _items)
        {
            if (_elapsed < p.Delay) continue;
            double fade = Math.Clamp(p.Life / p.MaxLife, 0, 1);
            var brush = new SolidColorBrush(Color.FromArgb((byte)(fade * 230), p.R, p.G, p.B));
            brush.Freeze();
            double sy = 0.45 + 0.55 * Math.Abs(Math.Cos(tSec * 2.4 + p.Rot));
            dc.PushTransform(new TranslateTransform(p.X, p.Y));
            dc.PushTransform(new RotateTransform(p.Rot * 180 / Math.PI));
            dc.PushTransform(new ScaleTransform(1.0, sy));
            dc.DrawEllipse(brush, null, new Point(0, 0), p.Size * 0.62, p.Size);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }

    private void RenderFireflyGalaxy(DrawingContext dc, double tSec)
    {
        foreach (var p in _items)
        {
            if (_elapsed < p.Delay) continue;
            double fade = Math.Clamp(p.Life / p.MaxLife, 0, 1);
            double tw = 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(tSec * 5.2 + p.Vx));
            var brush = new RadialGradientBrush(Color.FromArgb((byte)(fade * tw * 235), p.R, p.G, p.B), Color.FromArgb(0, p.R, p.G, p.B));
            brush.Freeze();
            double r = p.Size * (1.2 + tw * 0.8);
            dc.DrawEllipse(brush, null, new Point(p.X, p.Y), r, r);
        }
    }
}
