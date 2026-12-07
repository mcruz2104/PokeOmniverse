using System.IO;
using PokeOmniverse.App.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class DashboardView : UserControl
{
    private readonly RomDetector _detector = new();
    private readonly RomScanner _scanner;
    private DetectedRom? _activeRom;
    private RomAnalysisResult? _lastAnalysisResult;
    private int _lastRomsCount = 0;

    public event EventHandler<DetectedRom>? RomLoaded;
    public event EventHandler<string>? SaveFileDropped;
    public event EventHandler<string>? NavigateToTabRequested;

    public DetectedRom? ActiveRom => _activeRom;

    public void SetAnalysisSummary(RomAnalysisResult result)
    {
        if (result == null) return;
        _lastAnalysisResult = result;
        Dispatcher.Invoke(() =>
        {
            AnalysisSummaryCard.Visibility = Visibility.Visible;
            AnalysisGameTitle.Text = $"{result.GameName} ({result.GameCode})";
            var loc = LocalizationService.Instance;
            AnalysisStatsText.Text = string.Format(loc.GetString("Loc_AnalysisStatsFmt"),
                result.TotalRoutes, result.TotalTrainers, result.TotalPokemon);
        });
    }

    private void OpenExplorer_Click(object sender, RoutedEventArgs e)
    {
        NavigateToTabRequested?.Invoke(this, "explorer");
    }

    private void OpenPokedex_Click(object sender, RoutedEventArgs e)
    {
        NavigateToTabRequested?.Invoke(this, "pokedex");
    }

    private void OpenShopExplorer_Click(object sender, RoutedEventArgs e)
    {
        NavigateToTabRequested?.Invoke(this, "shop_explorer");
    }

    public DashboardView()
    {
        InitializeComponent();
        _scanner = new RomScanner(_detector);
        Loaded += DashboardView_Loaded;
        LocalizationService.Instance.LanguageChanged += (lang) =>
        {
            Dispatcher.Invoke(UpdateDashboardLanguage);
        };
    }

    private void DashboardView_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshLocalRoms();
        UpdateDashboardLanguage();
    }

    private void UpdateDashboardLanguage()
    {
        var loc = LocalizationService.Instance;
        if (_activeRom == null)
        {
            RomTitleText.Text = loc.GetString("Loc_NoRomLoaded");
            RomPlatformText.Text = loc.GetString("Loc_NoRomBadge");
            RomPathText.Text = loc.GetString("Loc_RomPrompt");
        }
        if (_lastAnalysisResult != null)
        {
            AnalysisStatsText.Text = string.Format(loc.GetString("Loc_AnalysisStatsFmt"),
                _lastAnalysisResult.TotalRoutes, _lastAnalysisResult.TotalTrainers, _lastAnalysisResult.TotalPokemon);
        }
        LocalRomsCountText.Text = string.Format(loc.GetString("Loc_RomsFoundFmt"), _lastRomsCount);
    }

    public void RefreshLocalRoms()
    {
        Task.Run(() =>
        {
            var roms = _scanner.Scan();
            _lastRomsCount = roms.Count;
            Dispatcher.Invoke(() =>
            {
                LocalRomsList.ItemsSource = roms;
                var loc = LocalizationService.Instance;
                LocalRomsCountText.Text = string.Format(loc.GetString("Loc_RomsFoundFmt"), _lastRomsCount);
            });
        });
    }

    public void LoadRom(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return;

        var detected = _detector.Detect(filePath);
        if (detected.IsValid)
        {
            _activeRom = detected;
            RomTitleText.Text = detected.GameTitle ?? Path.GetFileName(filePath);
            RomPlatformText.Text = detected.Platform ?? "ROM";
            RomPathText.Text = $"{detected.FilePath} ({detected.FileSizeMb:F1} MB • Gen {detected.Generation})";
            RomDetailText.Text = detected.DetailLine;
            RomDetailText.Visibility = string.IsNullOrEmpty(detected.DetailLine) ? Visibility.Collapsed : Visibility.Visible;
            PixelText.SetText(RomWarningText, detected.WarningLine);
            RomWarningText.Visibility = string.IsNullOrEmpty(detected.WarningLine) ? Visibility.Collapsed : Visibility.Visible;

            bool isSwitch = detected.Platform?.StartsWith("Switch", StringComparison.OrdinalIgnoreCase) == true;
            if (isSwitch)
            {
                RomPlatformBadge.Background = new SolidColorBrush(Color.FromRgb(225, 29, 72));
                RomPlatformBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(251, 113, 133));
            }
            else
            {
                RomPlatformBadge.Background = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                RomPlatformBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            }
            RomPlatformText.Foreground = Brushes.White;

            SystemLogger.Instance.Success("ROM_LOAD", $"Loaded {detected.GameTitle} ({detected.FileName})");
            RomLoaded?.Invoke(this, detected);
        }
        else
        {
            string why = string.IsNullOrWhiteSpace(detected.StatusMessage)
                ? $"El archivo seleccionado no pudo ser reconocido como una ROM de Pokémon válida:\n{filePath}"
                : $"{detected.StatusMessage}\n\n{filePath}";
            MessageBox.Show(why, "ROM no válida", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadRomButton_Click(object sender, RoutedEventArgs e)
    {
        string romDefaultDir = AppSettingsService.Instance.GetInitialRomDirectory();

        var dlg = new OpenFileDialog
        {
            Title = "Select Pokemon ROM",
            Filter = "All Supported ROMs (*.3ds;*.cci;*.cxi;*.nds;*.gba;*.gb;*.gbc;*.nsp;*.xci)|*.3ds;*.cci;*.cxi;*.nds;*.gba;*.gb;*.gbc;*.nsp;*.xci|3DS Games (*.3ds;*.cci;*.cxi)|*.3ds;*.cci;*.cxi|NDS Games (*.nds)|*.nds|GBA Games (*.gba)|*.gba|Switch Games (*.nsp;*.xci)|*.nsp;*.xci|All Files (*.*)|*.*",
            InitialDirectory = Directory.Exists(romDefaultDir) ? romDefaultDir : "",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dlg.ShowDialog() == true)
        {
            AppSettingsService.Instance.RememberRomDirectory(dlg.FileName);
            LoadRom(dlg.FileName);
        }
    }

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DropZoneBorder.SetResourceReference(Border.BackgroundProperty, "BrushCardBgHover");
            e.Handled = true;
        }
    }

    private void DropZone_DragLeave(object sender, DragEventArgs e)
    {
        DropZoneBorder.SetResourceReference(Border.BackgroundProperty, "BrushCardBg");
    }

    private void DropZone_Drop(object sender, DragEventArgs e)
    {
        DropZoneBorder.SetResourceReference(Border.BackgroundProperty, "BrushCardBg");
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            string[]? files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                HandleIncomingFile(files[0]);
            }
        }
    }

    private void DropZone_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            LoadRomButton_Click(sender, e);
        }
    }

    public void HandleIncomingFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;

        string fn = Path.GetFileName(filePath).ToLowerInvariant();
        string ext = Path.GetExtension(filePath).ToLowerInvariant();

        if (fn == "main" || ext is ".sav" or ".dsv" or ".bin" or ".bak")
        {
            SaveFileDropped?.Invoke(this, filePath);
            return;
        }

        LoadRom(filePath);
    }

    private void RefreshLocalRoms_Click(object sender, RoutedEventArgs e)
    {
        RefreshLocalRoms();
    }

    private void LoadSelectedLocalRom_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string path)
        {
            LoadRom(path);
        }
    }
}
