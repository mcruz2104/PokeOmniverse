using System.Windows.Controls;
using PokeOmniverse.App.Controls;

using System.IO;
using System.Windows;
using PokeOmniverse.App.Services;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App;

public partial class MainWindow : Window
{
    private bool _isInitialized = false;
    private int _logoClickCount = 0;
    private DateTime _lastLogoClickTime = DateTime.MinValue;
    private System.Windows.Threading.DispatcherTimer? _toastFadeTimer;

    public MainWindow()
    {
        AppLocalizationManager.Initialize();
        if (AppSettingsService.Instance.Settings.Language == "en")
            LocalizationService.Instance.SetLanguage(AppLanguage.English);
        InitializeComponent();
        _isInitialized = true;
        Loaded += MainWindow_Loaded;
        // Los tamaños de letra dependen del DPI del monitor (ver ThemeService.SetDpi).
        Loaded += (_, _) => ThemeService.Instance.SetDpi(System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
        DpiChanged += (_, e) => ThemeService.Instance.SetDpi(e.NewDpi.DpiScaleX);
        // En ventana pequeña el texto pasa a una variante más estrecha (ver ThemeService).
        RootGrid.SizeChanged += (_, _) => UpdateViewport();
        ThemeService.Instance.ThemeChanged += UpdateViewport;
        ThemeService.Instance.CompactChanged += ApplyCompactLayout;
        UpdateThemeButtonUI();
        UpdateLanguageButtonUI();

        LocalizationService.Instance.LanguageChanged += (lang) =>
        {
            AppSettingsService.Instance.Settings.Language = lang == AppLanguage.Spanish ? "es" : "en";
            AppSettingsService.Instance.Save();
            UpdateLanguageButtonUI();
            UpdateThemeButtonUI();
        };

        // Hook up view inter-communication
        ViewDashboard.RomLoaded += OnRomLoaded;
        ViewRandomizer.RomLoaded += OnRomLoaded;
        ViewDashboard.SaveFileDropped += OnSaveFileDropped;
        ViewDashboard.NavigateToTabRequested += (s, tab) => SwitchToTab(tab);

        ViewPokedex.RomModified += async (s, romPath) =>
        {
            try
            {
                var result = await RomAnalysisService.Instance.AnalyzeRomAsync(romPath);
                if (result != null)
                {
                    Dispatcher.Invoke(() =>
                    {
                        ViewExplorer.SetAnalysisResult(result, romPath);
                        ViewPokedex.SetPokedexData(result.Pokedex, $"{result.GameName} ({result.GameCode})", romPath, result.Statics);
                        ViewShopExplorer.SetShopData(result.Shops, result.Items, $"{result.GameName} ({result.GameCode})", romPath);
                        ViewDashboard.SetAnalysisSummary(result);
                    });
                }
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("ANALYSIS", $"Error al re-analizar ROM tras modificación: {ex.Message}");
            }
        };

        ViewShopExplorer.RomModified += async (s, romPath) =>
        {
            try
            {
                var result = await RomAnalysisService.Instance.AnalyzeRomAsync(romPath);
                if (result != null)
                {
                    Dispatcher.Invoke(() =>
                    {
                        ViewExplorer.SetAnalysisResult(result, romPath);
                        ViewPokedex.SetPokedexData(result.Pokedex, $"{result.GameName} ({result.GameCode})", romPath, result.Statics);
                        ViewShopExplorer.SetShopData(result.Shops, result.Items, $"{result.GameName} ({result.GameCode})", romPath);
                        ViewDashboard.SetAnalysisSummary(result);
                    });
                }
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("ANALYSIS", $"Error al re-analizar ROM tras modificación de tiendas: {ex.Message}");
            }
        };

        ViewExplorer.RomModified += async (s, romPath) =>
        {
            try
            {
                var result = await RomAnalysisService.Instance.AnalyzeRomAsync(romPath);
                if (result != null)
                {
                    Dispatcher.Invoke(() =>
                    {
                        ViewExplorer.SetAnalysisResult(result, romPath);
                        ViewPokedex.SetPokedexData(result.Pokedex, $"{result.GameName} ({result.GameCode})", romPath, result.Statics);
                        ViewShopExplorer.SetShopData(result.Shops, result.Items, $"{result.GameName} ({result.GameCode})", romPath);
                        ViewDashboard.SetAnalysisSummary(result);
                    });
                }
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("ANALYSIS", $"Error al re-analizar ROM tras modificación de objetos de ruta: {ex.Message}");
            }
        };

        // Dev Mode Subscription & Init
        DevModeService.DevModeChanged += isDev => Dispatcher.Invoke(() => ApplyDevMode(isDev, showToast: true));
        ApplyDevMode(DevModeService.IsDevMode, showToast: false);
    }

    private void UpdateViewport()
    {
        if (RootGrid.ActualWidth <= 0) return;
        // RootGrid ya está escalado por AppUiScale: su tamaño sin escalar es el de la ventana.
        double s = ThemeService.Instance.Current.UiScale;
        ThemeService.Instance.SetViewport(RootGrid.ActualWidth * s, RootGrid.ActualHeight * s);
        // Con letra muy grande el menú lateral no puede comerse la ventana: como mucho un 28 %.
        SidebarBorder.MaxWidth = Math.Max(SidebarColumn.MinWidth, RootGrid.ActualWidth * 0.28);
    }

    /// <summary>En ventana pequeña: menos márgenes y fuera lo que no aporta.</summary>
    private void ApplyCompactLayout(bool compact)
    {
        HeaderBar.Padding = new Thickness(compact ? 14 : 24, 8, compact ? 14 : 24, 8);
        HeaderTechBadge.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        HeaderSubtitle.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        SidebarBorder.Padding = compact ? new Thickness(10, 12, 10, 12) : new Thickness(14, 18, 14, 18);
        SidebarInfoCard.Visibility = compact && RootGrid.ActualHeight < 760 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        SystemLogger.Instance.Success("SYSTEM", $"PokeOmniverse Native Desktop Application started (PID: {Environment.ProcessId})");
        SystemLogger.Instance.Info("SYSTEM", $"Architecture: .NET {Environment.Version} (x64) • 100% Native WPF UI");
        SystemLogger.Instance.Info("SYSTEM", "Zero web servers, zero open ports, direct Win32/DirectX hardware acceleration");
    }

    private async void OnRomLoaded(object? sender, DetectedRom rom)
    {
        ViewRandomizer.SetActiveRom(rom);

        try
        {
            var result = await RomAnalysisService.Instance.AnalyzeRomAsync(rom.FilePath);
            if (result != null)
            {
                Dispatcher.Invoke(() =>
                {
                    ViewExplorer.SetAnalysisResult(result, rom.FilePath);
                    ViewPokedex.SetPokedexData(result.Pokedex, $"{result.GameName} ({result.GameCode})", rom.FilePath, result.Statics);
                    ViewShopExplorer.SetShopData(result.Shops, result.Items, $"{result.GameName} ({result.GameCode})", rom.FilePath);
                    ViewDashboard.SetAnalysisSummary(result);
                });
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("ANALYSIS", $"Error al analizar ROM: {ex.Message}");
        }
    }

    private void OnSaveFileDropped(object? sender, string savePath)
    {
        SwitchToTab("pkhax");
        ViewPkHax.LoadSaveFile(savePath);
    }

    private void SwitchToTab(string tabName)
    {
        if (!_isInitialized) return;

        if (ViewDashboard != null) ViewDashboard.Visibility = Visibility.Collapsed;
        if (ViewExplorer != null) ViewExplorer.Visibility = Visibility.Collapsed;
        if (ViewPokedex != null) ViewPokedex.Visibility = Visibility.Collapsed;
        if (ViewShopExplorer != null) ViewShopExplorer.Visibility = Visibility.Collapsed;
        if (ViewWikidex != null) ViewWikidex.Visibility = Visibility.Collapsed;
        if (ViewRandomizer != null) ViewRandomizer.Visibility = Visibility.Collapsed;
        if (ViewPkHax != null) ViewPkHax.Visibility = Visibility.Collapsed;
        if (ViewLogs != null) ViewLogs.Visibility = Visibility.Collapsed;

        switch (tabName)
        {
            case "dashboard":
                if (ViewDashboard != null) ViewDashboard.Visibility = Visibility.Visible;
                if (NavDashboard != null) NavDashboard.IsChecked = true;
                break;
            case "explorer":
                if (ViewExplorer != null) ViewExplorer.Visibility = Visibility.Visible;
                if (NavExplorer != null) NavExplorer.IsChecked = true;
                break;
            case "pokedex":
                if (ViewPokedex != null) ViewPokedex.Visibility = Visibility.Visible;
                if (NavPokedex != null) NavPokedex.IsChecked = true;
                break;
            case "shop_explorer":
                if (ViewShopExplorer != null) ViewShopExplorer.Visibility = Visibility.Visible;
                if (NavShopExplorer != null) NavShopExplorer.IsChecked = true;
                break;
            case "wikidex":
                if (ViewWikidex != null) ViewWikidex.Visibility = Visibility.Visible;
                if (NavWikidex != null) NavWikidex.IsChecked = true;
                break;
            case "randomizer":
                if (ViewRandomizer != null) ViewRandomizer.Visibility = Visibility.Visible;
                if (NavRandomizer != null) NavRandomizer.IsChecked = true;
                break;
            case "pkhax":
                if (ViewPkHax != null) ViewPkHax.Visibility = Visibility.Visible;
                if (NavPkHax != null) NavPkHax.IsChecked = true;
                break;
            case "logs":
                if (ViewLogs != null)
                {
                    ViewLogs.Visibility = Visibility.Visible;
                    ViewLogs.RefreshLogs();
                }
                if (NavLogs != null) NavLogs.IsChecked = true;
                break;
        }
    }

    private void NavDashboard_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewDashboard != null) SwitchToTab("dashboard");
    }

    private void NavExplorer_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewExplorer != null) SwitchToTab("explorer");
    }

    private void NavPokedex_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewPokedex != null) SwitchToTab("pokedex");
    }

    private void NavShopExplorer_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewShopExplorer != null) SwitchToTab("shop_explorer");
    }

    private void NavWikidex_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewWikidex != null) SwitchToTab("wikidex");
    }

    private void NavRandomizer_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewRandomizer != null) SwitchToTab("randomizer");
    }

    private void NavPkHax_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewPkHax != null) SwitchToTab("pkhax");
    }

    private void NavLogs_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewLogs != null) SwitchToTab("logs");
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            string[]? files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                string dropped = files[0];
                string fn = Path.GetFileName(dropped).ToLowerInvariant();
                string ext = Path.GetExtension(dropped).ToLowerInvariant();

                // Check if it's a Save file (main, .sav, .dsv, .bin, .bak)
                bool isSave = fn == "main" || ext is ".sav" or ".dsv" or ".bin" or ".bak";

                // If currently on PKHeX tab, or if dropped file is a save file, immediately load into PKHeX
                if (NavPkHax?.IsChecked == true || isSave)
                {
                    SwitchToTab("pkhax");
                    ViewPkHax.LoadSaveFile(dropped);
                }
                else
                {
                    SwitchToTab("dashboard");
                    ViewDashboard.LoadRom(dropped);
                }
                e.Handled = true;
            }
        }
    }

    private void BtnToggleLanguage_Click(object sender, RoutedEventArgs e)
    {
        LocalizationService.Instance.ToggleLanguage();
    }

    private void UpdateLanguageButtonUI()
    {
        if (LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish)
        {
            TxtLanguageIcon.Kind = "globe";
            TxtLanguageLabel.Text = "Español (ES)";
        }
        else
        {
            TxtLanguageIcon.Kind = "globe";
            TxtLanguageLabel.Text = "English (EN)";
        }
    }

    private void BtnPersonalize_Click(object sender, RoutedEventArgs e)
    {
        var window = new Views.AppearanceWindow { Owner = this };
        window.ShowDialog();
    }

    private void AppLogoContainer_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var now = DateTime.UtcNow;
        // Requiere 10 clics consecutivos en un intervalo estrecho (max 1000ms entre clics)
        if (now - _lastLogoClickTime <= TimeSpan.FromMilliseconds(1000))
        {
            _logoClickCount++;
        }
        else
        {
            _logoClickCount = 1;
        }
        _lastLogoClickTime = now;

        if (_logoClickCount >= 10)
        {
            _logoClickCount = 0;
            DevModeService.Toggle();
        }
    }

    private void ApplyDevMode(bool isDev, bool showToast = true)
    {
        if (NavShopExplorer != null)
        {
            NavShopExplorer.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
            if (!isDev && NavShopExplorer.IsChecked == true)
            {
                SwitchToTab("dashboard");
            }
        }

        ViewExplorer?.SetDevMode(isDev);
        ViewPokedex?.SetDevMode(isDev);

        if (AppLogoContainer != null)
        {
            if (isDev)
            {
                AppLogoContainer.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "BrushBrandPrimary");
            }
            else
            {
                AppLogoContainer.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "BrushCardBorder");
            }
        }

        if (showToast)
        {
            ShowDevToast(isDev);
        }
    }

    private void ShowDevToast(bool isDev)
    {
        if (DevToastOverlay == null) return;

        _toastFadeTimer?.Stop();

        if (isDev)
        {
            DevToastIcon.Kind = "bolt";
            DevToastText.Text = LocalizationService.Pick("Modo Desarrollador Activado", "Developer Mode Enabled");
            DevToastOverlay.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "BrushBrandPrimary");
        }
        else
        {
            DevToastIcon.Kind = "lock";
            DevToastText.Text = LocalizationService.Pick("Modo Jugador Activado", "Player Mode Enabled");
            DevToastOverlay.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "BrushTextMuted");
        }

        DevToastOverlay.Opacity = 1.0;

        _toastFadeTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(2200)
        };
        _toastFadeTimer.Tick += (s, e) =>
        {
            _toastFadeTimer.Stop();
            var anim = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(400));
            DevToastOverlay.BeginAnimation(UIElement.OpacityProperty, anim);
        };
        _toastFadeTimer.Start();
    }

    private void UpdateThemeButtonUI()
    {
        bool isSpanish = LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish;
        PixelText.SetText(TxtThemeLabel, isSpanish ? "🎨 Personalizar" : "🎨 Customize");
        BtnPersonalize.ToolTip = isSpanish
            ? "Tema, colores, fuente, tamaño y redondeo de la interfaz"
            : "Theme, colours, font, size and roundness of the interface";
    }
}