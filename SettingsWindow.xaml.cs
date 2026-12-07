using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Forms = System.Windows.Forms;
using Image = System.Windows.Controls.Image;

namespace WinSeasonFX;

public partial class SettingsWindow : Window
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMSBT_MAINWINDOW = 2; // Win11 Mica

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly SnowSettings _settings;
    private readonly Action _onChanged;
    private readonly Action _onLiveVisualOnly;
    private readonly Action<string?> _onTriggerEasterEgg;
    private readonly Func<bool> _getAutoStart;
    private readonly Action<bool> _setAutoStart;
    private readonly DispatcherTimer _sliderSaveTimer;
    private bool _loading = true;
    private bool _hasPendingSave;

    public SettingsWindow(SnowSettings settings, Action onChanged, Action onLiveVisualOnly, Action<string?> onTriggerEasterEgg, Func<bool> getAutoStart, Action<bool> setAutoStart)
    {
        _settings = settings;
        _onChanged = onChanged;
        _onLiveVisualOnly = onLiveVisualOnly;
        _onTriggerEasterEgg = onTriggerEasterEgg;
        _getAutoStart = getAutoStart;
        _setAutoStart = setAutoStart;
        _sliderSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _sliderSaveTimer.Tick += (_, _) =>
        {
            _sliderSaveTimer.Stop();
            if (_hasPendingSave)
            {
                _hasPendingSave = false;
                _onChanged();
            }
        };
        Closing += (_, _) =>
        {
            if (_hasPendingSave)
            {
                _sliderSaveTimer.Stop();
                _hasPendingSave = false;
                _onChanged();
            }
        };
        InitializeComponent();
        PopulateEggCombos();
        BuildCursorGallery();
        BuildThemeGrid();
        SyncControlsFromSettings();
    }

    private void PopulateEggCombos()
    {
        CmbEggPreview.Items.Clear();
        CmbAnnivEgg.Items.Clear();
        foreach (var (id, label) in EasterEggRenderer.AllEggOptions)
        {
            CmbEggPreview.Items.Add(new ComboBoxItem { Content = label, Tag = id });
            if (id != "current")
                CmbAnnivEgg.Items.Add(new ComboBoxItem { Content = label, Tag = id });
        }
        CmbEggPreview.SelectedIndex = 0;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int mica = DWMSBT_MAINWINDOW;
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref mica, sizeof(int));
        }
        catch { }
    }

    private void BuildCursorGallery()
    {
        CursorGallery.Children.Clear();
        foreach (var (id, icon, name) in ThemeCursorManager.CursorStyles)
        {
            bool active = _settings.CustomCursor && _settings.CursorStyle == id;
            var img = new Image
            {
                Source = ThemeCursorManager.RenderPreview(id, 44),
                Width = 34,
                Height = 34,
                Margin = new Thickness(0, 0, 0, 4),
            };
            var lbl = new TextBlock
            {
                Text = $"{icon} {name}",
                FontSize = 11.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 236, 250)),
            };
            var stack = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
            stack.Children.Add(img);
            stack.Children.Add(lbl);

            var btn = new Button
            {
                Content = stack,
                Width = 96,
                Height = 68,
                Margin = new Thickness(0, 0, 8, 8),
                Background = new SolidColorBrush(active ? Color.FromRgb(38, 62, 102) : Color.FromRgb(22, 30, 46)),
                BorderBrush = new SolidColorBrush(active ? Color.FromRgb(116, 184, 255) : Color.FromRgb(44, 58, 84)),
                BorderThickness = new Thickness(active ? 1.8 : 1.0),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            string captured = id;
            btn.Click += (_, _) =>
            {
                _settings.CustomCursor = true;
                _settings.CursorStyle = captured;
                _onChanged();
                BuildCursorGallery();
                UpdateCustomPathLabel();
            };
            CursorGallery.Children.Add(btn);
        }
    }

    private void BuildThemeGrid()
    {
        ThemeGrid.Children.Clear();
        foreach (var (id, icon, name, desc) in ThemeResolver.AllThemes)
        {
            bool active = _settings.Theme == id;
            var title = new TextBlock
            {
                Text = $"{icon} {name}",
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(240, 246, 255)),
            };
            var sub = new TextBlock
            {
                Text = desc,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 168, 196)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
            };
            var stack = new StackPanel();
            stack.Children.Add(title);
            stack.Children.Add(sub);

            var btn = new Button
            {
                Content = stack,
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalContentAlignment = System.Windows.VerticalAlignment.Top,
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 8, 8),
                Background = new SolidColorBrush(active ? Color.FromRgb(38, 62, 102) : Color.FromRgb(22, 30, 46)),
                BorderBrush = new SolidColorBrush(active ? Color.FromRgb(116, 184, 255) : Color.FromRgb(44, 58, 84)),
                BorderThickness = new Thickness(active ? 1.8 : 1.0),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            string captured = id;
            btn.Click += async (_, _) =>
            {
                _settings.Theme = captured;
                _settings.Enabled = true;
                if (captured == "weather")
                {
                    _settings.WeatherCity = TxtWeatherCity.Text.Trim();
                    await WeatherThemeService.RefreshAsync(_settings.WeatherCity, force: true);
                }
                _onChanged();
                SyncControlsFromSettings();
                BuildThemeGrid();
            };
            ThemeGrid.Children.Add(btn);
        }
    }

    public void SyncControlsFromSettings()
    {
        _loading = true;
        ChkEnabled.IsChecked = _settings.Enabled;
        ChkTopmost.IsChecked = _settings.Topmost;
        ChkWindowTopDrift.IsChecked = _settings.WindowTopDrift;
        ChkAudioReactive.IsChecked = _settings.AudioReactive;
        ChkHolidayEggs.IsChecked = _settings.HolidayEasterEggs;
        ChkDayNightAuto.IsChecked = _settings.DayNightAuto;
        ChkAnimatedCursors.IsChecked = _settings.AnimatedCursors;
        ChkAutoPause.IsChecked = _settings.AutoPauseFullscreen;
        ChkBattery.IsChecked = _settings.BatterySaverMode;
        ChkCorners.IsChecked = _settings.ShowCorners;
        ChkDrift.IsChecked = _settings.ShowTaskbarDrift;
        ChkAutoStart.IsChecked = _getAutoStart();
        TxtVersionFooter.Text = $"WinSeasonFX v{SnowSettings.AppVersion} · 轻量原生 Windows 桌面特效";

        SelectComboByTag(CmbMonitorMode, _settings.MonitorMode);
        SelectComboByTag(CmbClickEffect, _settings.ClickEffect);

        SldDensity.Value = Math.Clamp(_settings.Density, 20, 180);
        LblDensity.Text = $"{_settings.Density}";
        SldSpeed.Value = Math.Clamp(_settings.Speed, 0.4, 2.0);
        LblSpeed.Text = $"{_settings.Speed:0.0}x";
        SldOpacity.Value = Math.Clamp(_settings.Opacity, 0.25, 1.0);
        LblOpacity.Text = $"{(int)Math.Round(_settings.Opacity * 100)}%";

        TxtWeatherCity.Text = _settings.WeatherCity;
        TxtWeatherStatus.Text = $"天气：{WeatherThemeService.LastConditionText}";
        TxtAnnivDate.Text = _settings.AnniversaryDate;
        TxtAnnivName.Text = _settings.AnniversaryName;
        SelectComboByTag(CmbAnnivEgg, string.IsNullOrWhiteSpace(_settings.AnniversaryEgg) ? "lunar" : _settings.AnniversaryEgg);

        string scaleTag = _settings.CursorScale >= 1.4 ? "1.5" : _settings.CursorScale >= 1.15 ? "1.25" : "1.0";
        foreach (ComboBoxItem item in CmbCursorScale.Items)
        {
            if ((string)item.Tag == scaleTag)
            {
                CmbCursorScale.SelectedItem = item;
                break;
            }
        }
        UpdateCustomPathLabel();
        _loading = false;
    }

    private void UpdateCustomPathLabel()
    {
        if (!_settings.CustomCursor || _settings.CursorStyle == "off")
            TxtCustomCursorPath.Text = "当前状态：已恢复 Windows 默认指针";
        else if (_settings.CursorStyle == "custom" && !string.IsNullOrEmpty(_settings.CustomCursorFolder))
            TxtCustomCursorPath.Text = $"已加载外部光标包：{_settings.CustomCursorFolder}";
        else
            TxtCustomCursorPath.Text = "提示：支持直接导入光标精灵等网站下载的 .cur / .ani 文件夹";
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox cmb, string tag)
    {
        foreach (ComboBoxItem item in cmb.Items)
        {
            if ((string)item.Tag == tag)
            {
                cmb.SelectedItem = item;
                return;
            }
        }
        if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Enabled = ChkEnabled.IsChecked == true;
        _settings.Topmost = ChkTopmost.IsChecked == true;
        _settings.WindowTopDrift = ChkWindowTopDrift.IsChecked == true;
        _settings.AudioReactive = ChkAudioReactive.IsChecked == true;
        _settings.HolidayEasterEggs = ChkHolidayEggs.IsChecked == true;
        _settings.DayNightAuto = ChkDayNightAuto.IsChecked == true;
        _settings.AnimatedCursors = ChkAnimatedCursors.IsChecked == true;
        _settings.AutoPauseFullscreen = ChkAutoPause.IsChecked == true;
        _settings.BatterySaverMode = ChkBattery.IsChecked == true;
        _settings.ShowCorners = ChkCorners.IsChecked == true;
        _settings.ShowTaskbarDrift = ChkDrift.IsChecked == true;
        _onChanged();
    }

    private void OnComboOptionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbMonitorMode.SelectedItem is ComboBoxItem mItem)
        {
            _settings.MonitorMode = (string)mItem.Tag;
            _settings.MultiMonitor = _settings.MonitorMode != "primary";
        }
        if (CmbClickEffect.SelectedItem is ComboBoxItem cItem)
            _settings.ClickEffect = (string)cItem.Tag;
        _onChanged();
    }

    private async void OnCheckUpdate(object sender, RoutedEventArgs e)
    {
        BtnCheckUpdate.IsEnabled = false;
        TxtUpdateStatus.Text = "正在检查 GitHub 最新版本…";
        var info = await UpdateCheckService.CheckAsync();
        TxtUpdateStatus.Text = info.Message;
        BtnCheckUpdate.IsEnabled = true;
        if (info.HasUpdate)
        {
            var res = System.Windows.MessageBox.Show(
                $"{info.Message}\n\n是否立即打开浏览器前往 GitHub Releases 下载？",
                "WinSeasonFX 发现新版本",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);
            if (res == MessageBoxResult.Yes)
                UpdateCheckService.OpenUrl(info.ReleaseUrl);
        }
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.Density = (int)Math.Round(SldDensity.Value);
        _settings.Speed = Math.Round(SldSpeed.Value, 1);
        _settings.Opacity = Math.Round(SldOpacity.Value, 2);
        LblDensity.Text = $"{_settings.Density}";
        LblSpeed.Text = $"{_settings.Speed:0.0}x";
        LblOpacity.Text = $"{(int)Math.Round(_settings.Opacity * 100)}%";
        // Live visual preview without rebuilding particles or writing disk
        _onLiveVisualOnly();
        // Debounce disk save until user stops dragging (350ms)
        _hasPendingSave = true;
        _sliderSaveTimer.Stop();
        _sliderSaveTimer.Start();
    }

    private void OnCursorScaleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbCursorScale.SelectedItem is ComboBoxItem item && double.TryParse((string)item.Tag, out double scale))
        {
            _settings.CursorScale = scale;
            _onChanged();
        }
    }

    private void OnImportCursorPack(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            Description = "选择包含 .cur 或 .ani 鼠标指针文件的文件夹",
            UseDescriptionForTitle = true,
        };
        if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            _settings.CustomCursorFolder = dlg.SelectedPath;
            _settings.CustomCursor = true;
            _settings.CursorStyle = "custom";
            _onChanged();
            BuildCursorGallery();
            UpdateCustomPathLabel();
        }
    }

    private void OnDisableCursor(object sender, RoutedEventArgs e)
    {
        _settings.CustomCursor = false;
        _settings.CursorStyle = "off";
        _onChanged();
        BuildCursorGallery();
        UpdateCustomPathLabel();
    }

    private void OnTriggerEasterEgg(object sender, RoutedEventArgs e)
    {
        string? eggId = (CmbEggPreview.SelectedItem as ComboBoxItem)?.Tag as string;
        _onTriggerEasterEgg(eggId);
    }

    private void OnSaveAnniversary(object sender, RoutedEventArgs e)
    {
        _settings.AnniversaryDate = TxtAnnivDate.Text.Trim();
        _settings.AnniversaryName = string.IsNullOrWhiteSpace(TxtAnnivName.Text) ? "纪念日快乐" : TxtAnnivName.Text.Trim();
        if (CmbAnnivEgg.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            _settings.AnniversaryEgg = tag;
        _onChanged();
        TxtUpdateStatus.Text = string.IsNullOrEmpty(_settings.AnniversaryDate)
            ? "已清除专属纪念日"
            : $"已保存纪念日：{_settings.AnniversaryDate}（{_settings.AnniversaryName}）";
    }

    private async void OnRefreshWeather(object sender, RoutedEventArgs e)
    {
        _settings.WeatherCity = TxtWeatherCity.Text.Trim();
        TxtWeatherStatus.Text = "正在获取天气…";
        await WeatherThemeService.RefreshAsync(_settings.WeatherCity, force: true);
        TxtWeatherStatus.Text = $"天气：{WeatherThemeService.LastConditionText}";
        if (_settings.Theme == "weather") _onChanged();
    }

    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _setAutoStart(ChkAutoStart.IsChecked == true);
    }
}
