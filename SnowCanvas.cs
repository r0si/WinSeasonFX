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

    private static readonly (byte R, byte G, byte B)[] StarryPalette = [(232, 240, 255), (196, 214, 255), (254, 244, 186), (178, 198, 255), (255, 255, 255)];
    private static readonly (byte R, byte G, byte B)[] ChristmasPalette = [(226, 240, 255), (226, 240, 255), (253, 224, 130), (248, 113, 113), (110, 231, 183)];
    private static readonly (byte R, byte G, byte B)[] SummerPalette = [(217, 249, 157), (190, 242, 100), (254, 240, 138), (134, 239, 172), (253, 224, 71)];
    private static readonly (byte R, byte G, byte B)[] LunarPalette = [(253, 224, 71), (251, 191, 36), (248, 113, 113), (254, 240, 138), (251, 146, 60)];
    private static readonly (byte R, byte G, byte B)[] HalloweenPalette = [(251, 146, 60), (192, 132, 252), (245, 158, 11), (167, 139, 250), (253, 186, 116)];
    private static readonly (byte R, byte G, byte B)[] SakuraPalette = [(255, 205, 228), (249, 168, 212), (255, 228, 240), (244, 143, 177), (252, 188, 216)];
    private static readonly (byte R, byte G, byte B)[] AutumnPalette = [(251, 146, 60), (245, 158, 11), (239, 68, 68), (253, 186, 116), (234, 88, 12)];

    private struct Particle
    {
        public double X, Y, R, Vx, Vy, SwayAmp, SwayFreq, Phase, Rot, VRot, Alpha;
        public int Variant;
    }

    private struct RainSplash
    {
        public double X, Radius, MaxRadius, Life, MaxLife;
    }

    private struct ClickRipple
    {
        public double X, Y, Radius, MaxRadius, Life, MaxLife;
    }

    private struct BurstSpark
    {
        public double X, Y, Vx, Vy, R, Life, MaxLife;
        public byte Cr, Cg, Cb;
    }

    private struct ShootingStar
    {
        public double X, Y, Vx, Vy, Life, MaxLife;
    }

    private SnowSettings _settings = new();
    private readonly Random _rng = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastTime;
    private double _lastDateCheck;
    private double _lastStateCheck;
    private double _lastWinCheck;
    private bool _fullscreenPaused;
    private bool _batteryThrottled;
    private string _activeTheme = "winter";
    private Particle[] _particles = [];
    private readonly List<RainSplash> _splashes = new(24);
    private readonly List<ClickRipple> _clickRipples = new(12);
    private readonly List<BurstSpark> _sparks = new(48);
    private ShootingStar _shootingStar;
    private readonly EasterEggRenderer _easterEgg = new();
    private bool _wasLeftDown;

    private const int DriftBins = 96;
    private readonly double[] _drift = new double[DriftBins];

    // Active window top-edge snow accumulation
    private const int WinDriftBins = 48;
    private readonly double[] _winDrift = new double[WinDriftBins];
    private IntPtr _trackedHwnd;
    private Rect _trackedWinRect;
    private bool _hasTrackedWin;

    // Cached offscreen bitmap for static corner decorations (zero per-frame cost)
    private RenderTargetBitmap? _cornerCache;
    private string _cornerCacheKey = "";

    // Zero-GC frozen brush & pen caches
    private readonly Dictionary<uint, RadialGradientBrush> _glowBrushCache = new();
    private readonly Dictionary<uint, SolidColorBrush> _solidBrushCache = new();
    private readonly Dictionary<ulong, Pen> _penCache = new();

    // Mouse ambient aura & aerodynamic wind-field state
    private Point _cursorPos = new(-9999, -9999);
    private Point _lastMouse = new(-9999, -9999);
    private double _mouseSpeed;
    private double _stillTime;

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
        _activeTheme = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now, WeatherThemeService.CurrentWeatherTheme, _settings.DayNightAuto);
        _cornerCacheKey = "";
    }

    public void NotifySettingsChanged()
    {
        string next = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now, WeatherThemeService.CurrentWeatherTheme, _settings.DayNightAuto);
        bool themeChanged = next != _activeTheme;
        _activeTheme = next;
        if (themeChanged) _cornerCacheKey = "";
        SyncParticles(forceRebuild: themeChanged);
        InvalidateVisual();
    }

    public void TriggerEasterEgg(string? themeOverride = null)
    {
        if (ActualWidth < 10 || ActualHeight < 10) return;
        string eggTheme = string.IsNullOrEmpty(themeOverride) || themeOverride == "current" ? _activeTheme : themeOverride;
        _easterEgg.Trigger(eggTheme, ActualWidth, ActualHeight);
        InvalidateVisual();
    }

    /// <summary>Populates a deterministic preview state for visual layout verification.</summary>
    public void SeedVerificationScene(double w, double h, string theme, Rect mockWindowRect)
    {
        _activeTheme = theme;
        _cornerCacheKey = "";
        _particles = new Particle[90];
        for (int i = 0; i < _particles.Length; i++)
            _particles[i] = CreateParticle(i, _particles.Length, w, h, theme);
        ResetDrift();
        _hasTrackedWin = true;
        _trackedWinRect = mockWindowRect;
        for (int i = 0; i < WinDriftBins; i++)
        {
            double t = (double)i / (WinDriftBins - 1);
            _winDrift[i] = (6.5 + 3.2 * Math.Sin(i * 0.45)) * Math.Pow(Math.Sin(t * Math.PI), 0.35);
        }
        _easterEgg.Trigger(theme, w, h);
        _easterEgg.Update(2.2, w, h, theme, new SnowSettings { HolidayEasterEggs = false });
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

        if (theme == "rain")
        {
            p.R = layer == 0 ? 10 + _rng.NextDouble() * 6 : layer == 1 ? 15 + _rng.NextDouble() * 8 : 22 + _rng.NextDouble() * 10;
            p.Vy = layer == 0 ? 340 + _rng.NextDouble() * 100 : layer == 1 ? 480 + _rng.NextDouble() * 140 : 640 + _rng.NextDouble() * 160;
            p.Vx = -(55 + _rng.NextDouble() * 35);
            p.SwayAmp = 0;
            p.Alpha = layer == 0 ? 0.25 + _rng.NextDouble() * 0.14 : layer == 1 ? 0.38 + _rng.NextDouble() * 0.16 : 0.52 + _rng.NextDouble() * 0.18;
        }
        else if (theme == "starry")
        {
            p.R = layer == 0 ? 1.1 + _rng.NextDouble() * 0.7 : layer == 1 ? 1.8 + _rng.NextDouble() * 0.9 : 2.6 + _rng.NextDouble() * 1.1;
            p.Vy = layer == 0 ? 2 + _rng.NextDouble() * 3 : layer == 1 ? 4 + _rng.NextDouble() * 4 : 6 + _rng.NextDouble() * 5;
            p.Vx = (_rng.NextDouble() - 0.5) * 4;
            p.SwayAmp = 4;
            p.Alpha = 0.45 + _rng.NextDouble() * 0.45;
        }
        else if (theme == "sakura")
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
        if (!_settings.Enabled || App.IsSessionPaused || ActualWidth < 10 || ActualHeight < 10) return;

        double now = _clock.Elapsed.TotalSeconds;

        // Check fullscreen games/videos and battery saver once every 1.2s
        if (now - _lastStateCheck > 1.2)
        {
            _lastStateCheck = now;
            bool paused = _settings.AutoPauseFullscreen && SystemStateDetector.IsFullscreenAppActive();
            if (paused != _fullscreenPaused)
            {
                _fullscreenPaused = paused;
                InvalidateVisual();
            }
            _batteryThrottled = _settings.BatterySaverMode && SystemStateDetector.IsOnBattery();
        }
        if (_fullscreenPaused) return;
        // On battery, render at ~30 FPS instead of 60 FPS to save power
        if (_batteryThrottled && (now - _lastTime) < 0.032) return;

        double dt = Math.Clamp(now - _lastTime, 0.001, 0.05);
        _lastTime = now;

        if (now - _lastDateCheck > 60.0)
        {
            _lastDateCheck = now;
            var nextTheme = ThemeResolver.ResolveEffective(_settings.Theme, DateTime.Now, WeatherThemeService.CurrentWeatherTheme, _settings.DayNightAuto);
            if (nextTheme != _activeTheme)
            {
                _activeTheme = nextTheme;
                _cornerCacheKey = "";
                SyncParticles(forceRebuild: true);
                ThemeCursorManager.Apply(_activeTheme, _settings.CustomCursor, _settings.CursorStyle, _settings.CursorScale, _settings.CustomCursorFolder, _settings.AnimatedCursors);
            }
        }

        if (_settings.AudioReactive)
            AudioReactiveService.Sample(dt);

        if (_particles.Length == 0) SyncParticles(forceRebuild: true);

        double w = ActualWidth;
        double h = ActualHeight;
        double speedMul = Math.Clamp(_settings.Speed, 0.3, 2.5);
        double audioWind = _settings.AudioReactive ? AudioReactiveService.Beat * 24.0 : 0.0;
        double breeze = (Math.Sin(now * 0.28) + 0.45 * Math.Sin(now * 0.74 + 1.2)) * 18.0 + audioWind;
        bool canAccumulate = _activeTheme is "winter" or "christmas" or "sakura" or "autumn";

        // Track foreground window top edge at ~8 Hz for window-top snow accumulation
        if (_settings.WindowTopDrift && canAccumulate && (now - _lastWinCheck) > 0.12)
        {
            _lastWinCheck = now;
            UpdateTrackedWindow(w, h);
        }
        else if (!_settings.WindowTopDrift || !canAccumulate)
        {
            _hasTrackedWin = false;
        }

        // Update mouse ambient light field, click effect & aerodynamic snow vortex
        Point curMouse = new(-9999, -9999);
        double mouseVx = 0, mouseVy = 0;
        if (TryGetLocalCursor(out curMouse))
        {
            _cursorPos = curMouse;
            if (_lastMouse.X > -5000)
            {
                double dx = curMouse.X - _lastMouse.X;
                double dy = curMouse.Y - _lastMouse.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                mouseVx = dx / dt;
                mouseVy = dy / dt;
                double instSpeed = dist / dt;
                _mouseSpeed = _mouseSpeed * 0.85 + instSpeed * 0.15;
                if (dist < 1.5) _stillTime = Math.Min(3.0, _stillTime + dt);
                else _stillTime = Math.Max(0.0, _stillTime - dt * 4.0);
            }
            _lastMouse = curMouse;

            // Detect left-click edge for optional click ripple / sparkle burst
            bool leftDown = (GetAsyncKeyState(0x01) & 0x8000) != 0;
            if (leftDown && !_wasLeftDown && _settings.ClickEffect != "off"
                && curMouse.X >= 0 && curMouse.X <= w && curMouse.Y >= 0 && curMouse.Y <= h)
            {
                SpawnClickEffect(curMouse.X, curMouse.Y);
            }
            _wasLeftDown = leftDown;
        }
        else
        {
            _cursorPos = new(-9999, -9999);
            _lastMouse = new(-9999, -9999);
            _mouseSpeed = 0;
            _stillTime = 0;
            _wasLeftDown = false;
        }

        for (int i = 0; i < _particles.Length; i++)
        {
            ref var p = ref _particles[i];
            p.Y += p.Vy * speedMul * dt;
            p.X += (p.Vx + breeze * 0.35 + Math.Sin(now * p.SwayFreq + p.Phase) * p.SwayAmp) * dt;
            p.Rot += p.VRot * dt;

            // Smooth aerodynamic wake / swirl around cursor (fireflies gently gravitate toward lantern light)
            if (_settings.CustomCursor && curMouse.X > -5000)
            {
                double mdx = p.X - curMouse.X;
                double mdy = p.Y - curMouse.Y;
                double d2 = mdx * mdx + mdy * mdy;
                const double fieldR = 145.0;
                if (d2 > 4.0 && d2 < fieldR * fieldR)
                {
                    double d = Math.Sqrt(d2);
                    double falloff = 1.0 - d / fieldR;
                    double nx = mdx / d;
                    double ny = mdy / d;
                    if (_activeTheme == "summer")
                    {
                        // Fireflies gently orbit and drift toward the warm cursor lantern
                        double pull = falloff * 24.0 * dt;
                        p.X += (-nx * pull - ny * falloff * 28.0 * dt);
                        p.Y += (-ny * pull + nx * falloff * 28.0 * dt);
                    }
                    else
                    {
                        // Snow/petals part smoothly & catch the cursor's slipstream vortex
                        double push = falloff * falloff * (55.0 + Math.Min(160.0, _mouseSpeed * 0.18)) * dt;
                        double swirl = falloff * Math.Min(90.0, _mouseSpeed * 0.10) * dt;
                        p.X += nx * push - ny * swirl + Math.Clamp(mouseVx * 0.045, -32, 32) * falloff * dt;
                        p.Y += ny * push * 0.65 + nx * swirl * 0.5 + Math.Clamp(mouseVy * 0.03, -24, 24) * falloff * dt;
                        p.Rot += falloff * 2.5 * dt;
                    }
                }
            }

            // Land softly on active foreground window's top edge
            if (_hasTrackedWin && p.Vy > 0
                && p.Y >= _trackedWinRect.Top - 3 && p.Y <= _trackedWinRect.Top + 5
                && p.X >= _trackedWinRect.Left + 10 && p.X <= _trackedWinRect.Right - 10
                && _rng.NextDouble() < 0.42)
            {
                double norm = (p.X - _trackedWinRect.Left) / Math.Max(1.0, _trackedWinRect.Width);
                DepositWindowDrift(norm, 0.55 * Math.Min(1.4, p.R / 2.6));
                p.Y = -8 - _rng.NextDouble() * 16;
                p.X = _rng.NextDouble() * w;
            }
            else if (p.Vy > 0 && p.Y >= h - 4)
            {
                if (_activeTheme == "rain" && _settings.ShowTaskbarDrift && _splashes.Count < 20 && _rng.NextDouble() < 0.35)
                {
                    _splashes.Add(new RainSplash { X = p.X, Radius = 2, MaxRadius = 14 + _rng.NextDouble() * 12, Life = 0.36, MaxLife = 0.36 });
                }
                else if (_settings.ShowTaskbarDrift && canAccumulate && p.X >= 8 && p.X <= w - 8)
                {
                    DepositDrift(p.X / w, 0.42 * Math.Min(1.5, p.R / 2.6));
                }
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

        // Advance rain splashes
        for (int i = _splashes.Count - 1; i >= 0; i--)
        {
            var sp = _splashes[i];
            sp.Life -= dt;
            if (sp.Life <= 0) { _splashes.RemoveAt(i); continue; }
            sp.Radius = sp.MaxRadius * (1.0 - sp.Life / sp.MaxLife);
            _splashes[i] = sp;
        }

        // Advance click ripples & burst sparks
        for (int i = _clickRipples.Count - 1; i >= 0; i--)
        {
            var r = _clickRipples[i];
            r.Life -= dt;
            if (r.Life <= 0) { _clickRipples.RemoveAt(i); continue; }
            r.Radius = r.MaxRadius * (1.0 - r.Life / r.MaxLife);
            _clickRipples[i] = r;
        }
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var sp = _sparks[i];
            sp.Life -= dt;
            if (sp.Life <= 0) { _sparks.RemoveAt(i); continue; }
            sp.X += sp.Vx * dt;
            sp.Y += sp.Vy * dt;
            sp.Vy += 120.0 * dt;
            sp.Vx *= 0.96;
            _sparks[i] = sp;
        }

        // Occasional shooting star in starry theme
        if (_activeTheme == "starry")
        {
            if (_shootingStar.Life > 0)
            {
                _shootingStar.Life -= dt;
                _shootingStar.X += _shootingStar.Vx * dt;
                _shootingStar.Y += _shootingStar.Vy * dt;
            }
            else if (_rng.NextDouble() < dt * 0.22)
            {
                _shootingStar = new ShootingStar
                {
                    X = w * (0.2 + _rng.NextDouble() * 0.7),
                    Y = h * (0.04 + _rng.NextDouble() * 0.28),
                    Vx = -(420 + _rng.NextDouble() * 240),
                    Vy = 160 + _rng.NextDouble() * 110,
                    Life = 0.65,
                    MaxLife = 0.65,
                };
            }
        }

        // Advance holiday Easter egg spectacle & ambient auto-trigger
        _easterEgg.Update(dt, w, h, _activeTheme, _settings, App.NotifyHolidayGreeting);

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

    private SolidColorBrush GetSolidBrush(byte r, byte g, byte b, byte a)
    {
        byte aBucket = (byte)((a / 8) * 8);
        uint key = ((uint)aBucket << 24) | ((uint)r << 16) | ((uint)g << 8) | b;
        if (_solidBrushCache.TryGetValue(key, out var cached)) return cached;
        var brush = new SolidColorBrush(Color.FromArgb(aBucket, r, g, b));
        brush.Freeze();
        if (_solidBrushCache.Count > 256) _solidBrushCache.Clear();
        _solidBrushCache[key] = brush;
        return brush;
    }

    private Pen GetPen(byte r, byte g, byte b, byte a, double thickness)
    {
        byte aBucket = (byte)((a / 8) * 8);
        uint tBucket = (uint)Math.Clamp((int)Math.Round(thickness * 10), 5, 100);
        ulong key = ((ulong)tBucket << 32) | ((uint)aBucket << 24) | ((uint)r << 16) | ((uint)g << 8) | b;
        if (_penCache.TryGetValue(key, out var cached)) return cached;
        var pen = new Pen(GetSolidBrush(r, g, b, aBucket), tBucket / 10.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        pen.Freeze();
        if (_penCache.Count > 256) _penCache.Clear();
        _penCache[key] = pen;
        return pen;
    }

    private void UpdateTrackedWindow(double w, double h)
    {
        var b = WindowEdgeTracker.GetActiveWindowBounds();
        if (b == null)
        {
            if (_hasTrackedWin) ScatterWindowDrift();
            _hasTrackedWin = false;
            _trackedHwnd = IntPtr.Zero;
            return;
        }

        if (!IsLoaded) return;
        Point tl, br;
        try
        {
            tl = PointFromScreen(new Point(b.Value.Left, b.Value.Top));
            br = PointFromScreen(new Point(b.Value.Right, b.Value.Bottom));
        }
        catch { return; }
        var localRect = new Rect(tl, br);

        bool visibleOnThisMonitor = localRect.Top >= 20 && localRect.Top <= h - 48
            && localRect.Right > 40 && localRect.Left < w - 40 && localRect.Width >= 140;

        if (!visibleOnThisMonitor)
        {
            if (_hasTrackedWin) ScatterWindowDrift();
            _hasTrackedWin = false;
            _trackedHwnd = IntPtr.Zero;
            return;
        }

        bool moved = !_hasTrackedWin || _trackedHwnd != b.Value.Hwnd
            || Math.Abs(localRect.Left - _trackedWinRect.Left) > 6
            || Math.Abs(localRect.Top - _trackedWinRect.Top) > 6
            || Math.Abs(localRect.Width - _trackedWinRect.Width) > 10;

        if (moved)
        {
            if (_hasTrackedWin) ScatterWindowDrift();
            Array.Clear(_winDrift, 0, WinDriftBins);
            _trackedHwnd = b.Value.Hwnd;
            _trackedWinRect = localRect;
            _hasTrackedWin = true;
        }
    }

    private void DepositWindowDrift(double normX, double amount)
    {
        int center = (int)(Math.Clamp(normX, 0, 1) * (WinDriftBins - 1));
        for (int offset = -3; offset <= 3; offset++)
        {
            int idx = center + offset;
            if (idx <= 0 || idx >= WinDriftBins - 1) continue;
            double wt = Math.Exp(-(offset * offset) / 3.2);
            _winDrift[idx] = Math.Min(13.0, _winDrift[idx] + amount * wt);
        }
        for (int i = 1; i < WinDriftBins - 1; i++)
            _winDrift[i] = _winDrift[i] * 0.90 + (_winDrift[i - 1] + _winDrift[i + 1]) * 0.05;
    }

    private void ScatterWindowDrift()
    {
        if (!_hasTrackedWin) return;
        var (cr, cg, cb) = ThemeAccentRgb();
        for (int i = 2; i < WinDriftBins - 2; i += 4)
        {
            if (_winDrift[i] < 1.2 || _sparks.Count >= 44) continue;
            double t = (double)i / (WinDriftBins - 1);
            _sparks.Add(new BurstSpark
            {
                X = _trackedWinRect.Left + t * _trackedWinRect.Width,
                Y = _trackedWinRect.Top - _winDrift[i] * 0.5,
                Vx = (_rng.NextDouble() - 0.5) * 65,
                Vy = -(15 + _rng.NextDouble() * 35),
                R = 1.8 + _rng.NextDouble() * 1.4,
                Life = 0.65,
                MaxLife = 0.65,
                Cr = cr, Cg = cg, Cb = cb,
            });
        }
    }

    private (byte R, byte G, byte B) ThemeAccentRgb() => _activeTheme switch
    {
        "sakura" => (255, 192, 224),
        "autumn" => (253, 174, 96),
        "christmas" => (253, 224, 130),
        "halloween" => (208, 146, 255),
        "summer" => (190, 248, 128),
        "lunar" => (254, 220, 96),
        "rain" => (156, 214, 255),
        "starry" => (196, 212, 255),
        _ => (220, 240, 255),
    };

    private void SpawnClickEffect(double x, double y)
    {
        if (_clickRipples.Count < 10)
            _clickRipples.Add(new ClickRipple { X = x, Y = y, Radius = 4, MaxRadius = 42, Life = 0.42, MaxLife = 0.42 });

        if (_settings.ClickEffect == "burst")
        {
            var (cr, cg, cb) = ThemeAccentRgb();
            for (int k = 0; k < 8 && _sparks.Count < 48; k++)
            {
                double ang = (k / 8.0) * Math.PI * 2 + _rng.NextDouble() * 0.35;
                double spd = 55 + _rng.NextDouble() * 75;
                _sparks.Add(new BurstSpark
                {
                    X = x, Y = y,
                    Vx = Math.Cos(ang) * spd,
                    Vy = Math.Sin(ang) * spd - 20,
                    R = 1.8 + _rng.NextDouble() * 1.5,
                    Life = 0.48,
                    MaxLife = 0.48,
                    Cr = cr, Cg = cg, Cb = cb,
                });
            }
        }
    }

    private void DrawWindowTopDrift(DrawingContext dc)
    {
        if (!_hasTrackedWin) return;
        double maxH = 0;
        for (int i = 0; i < WinDriftBins; i++) if (_winDrift[i] > maxH) maxH = _winDrift[i];
        if (maxH < 0.6) return;

        double left = _trackedWinRect.Left + 8;
        double width = Math.Max(20, _trackedWinRect.Width - 16);
        double baseY = _trackedWinRect.Top + 1;

        var geo = new StreamGeometry();
        using (var gc = geo.Open())
        {
            gc.BeginFigure(new Point(left, baseY), true, true);
            for (int i = 0; i < WinDriftBins; i++)
            {
                double t = (double)i / (WinDriftBins - 1);
                double x = left + t * width;
                double y = baseY - _winDrift[i] * Math.Pow(Math.Sin(t * Math.PI), 0.4);
                gc.LineTo(new Point(x, y), true, false);
            }
            gc.LineTo(new Point(left + width, baseY), true, false);
        }
        geo.Freeze();

        var (cr, cg, cb) = _activeTheme switch
        {
            "sakura" => ((byte)255, (byte)208, (byte)230),
            "autumn" => ((byte)253, (byte)182, (byte)108),
            _ => ((byte)236, (byte)246, (byte)255),
        };
        dc.DrawGeometry(GetSolidBrush(cr, cg, cb, 192), GetPen(cr, cg, cb, 224, 1.1), geo);
    }

    private void DrawAudioAurora(DrawingContext dc, double w, double h, double tSec)
    {
        if (!_settings.AudioReactive) return;
        double e = AudioReactiveService.Energy;
        if (e < 0.025) return;

        var (cr, cg, cb) = ThemeAccentRgb();
        double barH = 3.0 + e * 14.0 + AudioReactiveService.Beat * 8.0;
        byte topA = (byte)Math.Clamp((int)(e * 115 + AudioReactiveService.Beat * 65), 16, 168);
        var grad = new LinearGradientBrush(Color.FromArgb(0, cr, cg, cb), Color.FromArgb(topA, cr, cg, cb), 90);
        grad.Freeze();
        dc.DrawRectangle(grad, null, new Rect(0, h - barH, w, barH));

        // Soft pulsing nodes along the taskbar reacting to music energy
        int nodes = 12;
        for (int i = 0; i < nodes; i++)
        {
            double nx = ((i + 0.5) / nodes) * w;
            double wave = 0.5 + 0.5 * Math.Sin(tSec * 4.5 + i * 0.9);
            double rad = 10 + e * 24 * wave;
            dc.DrawEllipse(GetGlowBrush(cr, cg, cb, e * 0.32 * wave), null, new Point(nx, h - 2), rad, rad * 0.45);
        }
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
            "rain" => Color.FromRgb(118, 186, 238),
            "starry" => Color.FromRgb(116, 132, 245),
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
        else if (_activeTheme == "rain")
        {
            // Soft water-surface sheen + expanding raindrop ripples along taskbar
            var sheen = new LinearGradientBrush(Color.FromArgb(0, 120, 190, 245), Color.FromArgb(75, 130, 198, 250), 90);
            dc.DrawRectangle(sheen, null, new Rect(0, h - 8, w, 8));
            for (int i = 0; i < _splashes.Count; i++)
            {
                var sp = _splashes[i];
                double fade = Math.Clamp(sp.Life / sp.MaxLife, 0, 1);
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(fade * 170), 186, 228, 255)), 1.1);
                dc.DrawEllipse(null, pen, new Point(sp.X, h - 2.5), sp.Radius, sp.Radius * 0.28);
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
        if (!_settings.Enabled || App.IsSessionPaused || _fullscreenPaused || ActualWidth < 10 || ActualHeight < 10) return;
        double w = ActualWidth;
        double h = ActualHeight;
        double tSec = _clock.Elapsed.TotalSeconds;

        // 1. Cached corner artwork
        if (_settings.ShowCorners)
        {
            EnsureCornerCache(w, h);
            if (_cornerCache != null) dc.DrawImage(_cornerCache, new Rect(0, 0, w, h));
        }

        // 2. Taskbar snowdrift / lights / shimmer + audio aurora + active window top snow
        if (_settings.ShowTaskbarDrift)
            DrawTaskbarAccent(dc, w, h, tSec);
        DrawAudioAurora(dc, w, h, tSec);
        if (_settings.WindowTopDrift)
            DrawWindowTopDrift(dc);

        double audioGlow = _settings.AudioReactive ? 1.0 + AudioReactiveService.Energy * 0.55 : 1.0;

        // 3. 60 FPS particles (zero-GC frozen brushes/pens/palettes)
        for (int i = 0; i < _particles.Length; i++)
        {
            ref readonly var p = ref _particles[i];
            double topFade = Math.Clamp((p.Y + 4) / 40.0, 0.0, 1.0);
            double botFade = Math.Clamp((h - p.Y) / 40.0, 0.0, 1.0);
            double a = p.Alpha * topFade * botFade;
            if (a <= 0.01) continue;

            if (_activeTheme == "rain")
            {
                double dx = p.Vx * 0.032;
                double dy = p.Vy * 0.032;
                var pen = GetPen(174, 220, 255, (byte)(a * 210), 1.2);
                dc.DrawLine(pen, new Point(p.X, p.Y), new Point(p.X - dx, p.Y - dy));
            }
            else if (_activeTheme == "starry")
            {
                double tw = 0.25 + 0.75 * (0.5 + 0.5 * Math.Sin(tSec * (1.8 + p.Variant * 0.5) + p.Phase * 2));
                var c = StarryPalette[p.Variant];
                double rad = p.R * (0.9 + tw * 0.65) * Math.Min(1.35, audioGlow);
                dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, Math.Min(1.0, a * tw * audioGlow)), null, new Point(p.X, p.Y), rad, rad);
            }
            else if (_activeTheme == "winter")
            {
                if (p.R >= 4.4 && p.Variant <= 1)
                {
                    DrawCrystalFlake(dc, p.X, p.Y, p.R * 1.25, p.Rot, a * 0.95);
                }
                else
                {
                    double twinkle = 0.84 + 0.16 * Math.Sin(tSec * 2.4 + p.Phase * 2.0);
                    double rad = p.R * 1.55;
                    dc.DrawEllipse(GetGlowBrush(128, 192, 248, a * twinkle * 0.85), null, new Point(p.X, p.Y), rad, rad);
                    dc.DrawEllipse(GetGlowBrush(244, 250, 255, a * twinkle), null, new Point(p.X, p.Y), rad * 0.55, rad * 0.55);
                }
            }
            else if (_activeTheme == "christmas")
            {
                var c = ChristmasPalette[p.Variant];
                double rad = p.R * 1.45;
                dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, a), null, new Point(p.X, p.Y), rad, rad);
            }
            else if (_activeTheme == "summer")
            {
                double pulse = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(tSec * 2.4 + p.Phase * 2));
                var c = SummerPalette[p.Variant];
                double rad = p.R * (1.1 + pulse * 0.55) * Math.Min(1.4, audioGlow);
                dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, Math.Min(1.0, a * pulse * audioGlow)), null, new Point(p.X, p.Y), rad, rad);
            }
            else if (_activeTheme == "lunar")
            {
                var c = LunarPalette[p.Variant];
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
                    var c = HalloweenPalette[p.Variant];
                    double rad = p.R * 1.45;
                    dc.DrawEllipse(GetGlowBrush(c.R, c.G, c.B, a), null, new Point(p.X, p.Y), rad, rad);
                }
            }
            else if (_activeTheme == "sakura")
            {
                var c = SakuraPalette[p.Variant];
                DrawPetal(dc, p.X, p.Y, p.R, p.Rot, tSec * 1.6 + p.Phase, c.R, c.G, c.B, (byte)(a * 255));
            }
            else if (_activeTheme == "autumn")
            {
                var c = AutumnPalette[p.Variant];
                DrawPetal(dc, p.X, p.Y, p.R * 1.05, p.Rot, tSec * 1.4 + p.Phase, c.R, c.G, c.B, (byte)(a * 255));
            }
        }

        // 4. Click ripples & scattered snow / click burst sparks
        var (rcr, rcg, rcb) = ThemeAccentRgb();
        for (int i = 0; i < _clickRipples.Count; i++)
        {
            var r = _clickRipples[i];
            double fade = Math.Clamp(r.Life / r.MaxLife, 0, 1);
            dc.DrawEllipse(null, GetPen(rcr, rcg, rcb, (byte)(fade * 175), 1.4), new Point(r.X, r.Y), r.Radius, r.Radius);
        }
        for (int i = 0; i < _sparks.Count; i++)
        {
            var sp = _sparks[i];
            double fade = Math.Clamp(sp.Life / sp.MaxLife, 0, 1);
            dc.DrawEllipse(GetGlowBrush(sp.Cr, sp.Cg, sp.Cb, fade * 0.9), null, new Point(sp.X, sp.Y), sp.R * 1.5, sp.R * 1.5);
        }

        // 5. Holiday / seasonal Easter egg spectacle
        _easterEgg.Render(dc, w, h, tSec);

        // Shooting star streak in starry theme
        if (_activeTheme == "starry" && _shootingStar.Life > 0)
        {
            double fade = Math.Clamp(_shootingStar.Life / _shootingStar.MaxLife, 0, 1);
            var head = new Point(_shootingStar.X, _shootingStar.Y);
            var tail = new Point(_shootingStar.X - _shootingStar.Vx * 0.14, _shootingStar.Y - _shootingStar.Vy * 0.14);
            var brush = new LinearGradientBrush(Color.FromArgb((byte)(fade * 235), 244, 248, 255), Color.FromArgb(0, 148, 178, 255), head, tail)
            {
                MappingMode = BrushMappingMode.Absolute,
            };
            brush.Freeze();
            dc.DrawLine(new Pen(brush, 1.8) { StartLineCap = PenLineCap.Round }, head, tail);
            dc.DrawEllipse(GetGlowBrush(255, 255, 255, fade * 0.9), null, head, 4.0, 4.0);
        }
    }

    private bool TryGetLocalCursor(out Point local)
    {
        local = default;
        if (!IsLoaded || !GetCursorPos(out var pt)) return false;
        try
        {
            local = PointFromScreen(new Point(pt.X, pt.Y));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void DrawCrystalFlake(DrawingContext dc, double x, double y, double r, double rot, double alpha)
    {
        byte a = (byte)Math.Clamp(alpha * 255, 0, 255);
        var pen = GetPen(232, 245, 255, a, Math.Max(0.85, r * 0.14));
        var subPen = GetPen(210, 236, 255, (byte)(a * 0.78), Math.Max(0.65, r * 0.10));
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

    private void DrawPetal(DrawingContext dc, double x, double y, double r, double rot, double tumble, byte cr, byte cg, byte cb, byte a)
    {
        double sy = 0.5 + 0.5 * Math.Abs(Math.Cos(tumble));
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new RotateTransform(rot * 180.0 / Math.PI));
        dc.PushTransform(new ScaleTransform(1.0, sy));
        dc.DrawEllipse(GetSolidBrush(cr, cg, cb, a), null, new Point(0, 0), r * 0.65, r);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private void DrawBat(DrawingContext dc, double x, double y, double r, double flap, double alpha)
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
        geo.Freeze();
        dc.DrawGeometry(GetSolidBrush(216, 180, 254, (byte)(alpha * 175)), null, geo);
    }
}

