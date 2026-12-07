using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PokeOmniverse.App.Services;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class ExplorerView : UserControl
{
    public event EventHandler<string>? RomModified;

    private string? _romPath;
    private RomAnalysisResult? _analysis;
    private List<RomRoute> _allRoutes = new();
    private List<RomRoute> _filteredRoutes = new();

    private List<RomTrainer> _allTrainers = new();
    private List<RomTrainer> _categoryTrainers = new();
    private List<RomTrainer> _filteredTrainers = new();

    private string _activeCategory = "all";
    private bool _isInitialized = false;

    public ExplorerView()
    {
        InitializeComponent();
        _isInitialized = true;
        UpdateEmptyState();

        FieldItemEditorService.Instance.PendingChangesChanged += (s, e) => Dispatcher.Invoke(UpdatePendingChangesUI);
        UpdatePendingChangesUI();
        SetDevMode(DevModeService.IsDevMode);
    }

    public void SetDevMode(bool isDev)
    {
        if (RouteTabItems != null)
        {
            RouteTabItems.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
            if (!isDev && RouteTabItems.IsChecked == true && RouteTabEncounters != null)
            {
                RouteTabEncounters.IsChecked = true;
            }
        }
    }

    public void SetAnalysisResult(RomAnalysisResult? result, string? romPath = null)
    {
        _analysis = result;
        _romPath = romPath ?? result?.RomPath;
        UpdatePendingChangesUI();
        if (result == null || (result.Routes.Count == 0 && result.TotalTrainers == 0))
        {
            _allRoutes.Clear();
            _allTrainers.Clear();
            UpdateEmptyState();
            return;
        }

        _allRoutes = result.Routes;
        _allTrainers = result.Trainers.GetAll();

        UpdateEmptyState();

        // Populate Routes
        ApplyRoutesFilter();
        if (_filteredRoutes.Count > 0)
        {
            RoutesListBox.SelectedIndex = 0;
        }

        // Populate Trainers
        ApplyTrainerCategory();
        if (_filteredTrainers.Count > 0)
        {
            TrainersListBox.SelectedIndex = 0;
        }

        ExplorerSubtitleText.Text = LocalizationService.Pick($"{result.GameName} ({result.GameCode}) • {result.TotalRoutes} rutas y {result.TotalTrainers} entrenadores analizados", $"{result.GameName} ({result.GameCode}) • {result.TotalRoutes} routes and {result.TotalTrainers} trainers analysed");
    }

    private void UpdateEmptyState()
    {
        bool hasData = _analysis != null && (_allRoutes.Count > 0 || _allTrainers.Count > 0);
        EmptyStateCard.Visibility = hasData ? Visibility.Collapsed : Visibility.Visible;
        MainContentGrid.Visibility = hasData ? Visibility.Visible : Visibility.Collapsed;
    }

    #region Subtabs Switcher

    private void SubtabWild_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || PanelWildRoutes == null || PanelTrainers == null) return;
        PanelWildRoutes.Visibility = Visibility.Visible;
        PanelTrainers.Visibility = Visibility.Collapsed;
    }

    private void SubtabTrainers_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || PanelWildRoutes == null || PanelTrainers == null) return;
        PanelWildRoutes.Visibility = Visibility.Collapsed;
        PanelTrainers.Visibility = Visibility.Visible;
    }

    #endregion

    #region Routes Logic

    private void SearchRoutesTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized) return;
        ApplyRoutesFilter();
    }

    private void ApplyRoutesFilter()
    {
        if (SearchRoutesTextBox == null || RoutesListBox == null) return;
        string query = SearchRoutesTextBox.Text.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(query))
        {
            _filteredRoutes = _allRoutes.ToList();
        }
        else
        {
            _filteredRoutes = _allRoutes.Where(r =>
                r.Name.ToLowerInvariant().Contains(query) ||
                r.OriginalName.ToLowerInvariant().Contains(query) ||
                r.Zones.Any(z => z.Slots.Any(s => s.SpeciesName.ToLowerInvariant().Contains(query)))
            ).ToList();
        }

        RoutesListBox.ItemsSource = _filteredRoutes;
        if (RoutesCountBadge != null)
            RoutesCountBadge.Text = $"{_filteredRoutes.Count} / {_allRoutes.Count} {LocalizationService.Pick("zonas", "zones")}";

        if (_filteredRoutes.Count > 0)
        {
            if (RoutesListBox.SelectedItem == null || !_filteredRoutes.Contains((RomRoute)RoutesListBox.SelectedItem))
            {
                RoutesListBox.SelectedIndex = 0;
            }
        }
        else
        {
            if (RouteZonesItemsControl != null) RouteZonesItemsControl.ItemsSource = null;
            if (SelectedRouteName != null) SelectedRouteName.Text = LocalizationService.Pick("Ninguna ruta coincide", "No route matches");
            if (SelectedRouteOriginalName != null) SelectedRouteOriginalName.Text = "";
            if (SelectedRouteStatsText != null) SelectedRouteStatsText.Text = LocalizationService.Pick("0 encuentros", "0 encounters");
        }
    }

    private RomRoute? _selectedRoute;
    private string _activeItemFilter = "all";

    private void RoutesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        if (RoutesListBox.SelectedItem is RomRoute route)
        {
            _selectedRoute = route;
            SelectedRouteName.Text = route.Name;
            SelectedRouteOriginalName.Text = string.Equals(route.Name, route.OriginalName, StringComparison.OrdinalIgnoreCase)
                ? $"ID de Zona: #{route.Id}"
                : $"Original: {route.OriginalName} (ID: #{route.Id})";
            SelectedRouteStatsText.Text = LocalizationService.Pick($"{route.TotalEncounters} encuentros en {route.Zones.Count} sub-zonas", $"{route.TotalEncounters} encounters in {route.Zones.Count} sub-areas");
            RouteZonesItemsControl.ItemsSource = route.Zones;
            if (RouteTabItems != null)
            {
                RouteTabItems.Content = $"🎒 {LocalizationService.Pick("Objetos", "Items")} ({route.Items.Count})";
            }
            ApplyRouteItemsFilter();
        }
    }

    private void RouteTabEncounters_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || RouteEncountersScrollViewer == null || RouteItemsGrid == null) return;
        RouteEncountersScrollViewer.Visibility = Visibility.Visible;
        RouteItemsGrid.Visibility = Visibility.Collapsed;
    }

    private void RouteTabItems_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || RouteEncountersScrollViewer == null || RouteItemsGrid == null) return;
        RouteEncountersScrollViewer.Visibility = Visibility.Collapsed;
        RouteItemsGrid.Visibility = Visibility.Visible;
        ApplyRouteItemsFilter();
    }

    private void ItemFilter_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;
        if (ItemFilterVisible?.IsChecked == true) _activeItemFilter = "visible";
        else if (ItemFilterHidden?.IsChecked == true) _activeItemFilter = "hidden";
        else if (ItemFilterTm?.IsChecked == true) _activeItemFilter = "tm";
        else _activeItemFilter = "all";

        ApplyRouteItemsFilter();
    }

    private void SearchRouteItemsTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized) return;
        ApplyRouteItemsFilter();
    }

    private void ApplyRouteItemsFilter()
    {
        if (_selectedRoute == null || RouteItemsControl == null || RouteItemsEmptyBorder == null) return;

        var items = _selectedRoute.Items.AsEnumerable();

        if (_activeItemFilter == "visible")
            items = items.Where(i => !i.IsHidden && !i.IsTm);
        else if (_activeItemFilter == "hidden")
            items = items.Where(i => i.IsHidden);
        else if (_activeItemFilter == "tm")
            items = items.Where(i => i.IsTm);

        string q = SearchRouteItemsTextBox?.Text.Trim().ToLowerInvariant() ?? string.Empty;
        if (!string.IsNullOrEmpty(q))
        {
            items = items.Where(i =>
                i.Name.ToLowerInvariant().Contains(q) ||
                i.VanillaName.ToLowerInvariant().Contains(q) ||
                i.Hint.ToLowerInvariant().Contains(q));
        }

        var list = items.ToList();
        RouteItemsControl.ItemsSource = list;
        RouteItemsEmptyBorder.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdatePendingChangesUI()
    {
        if (RouteItemsPendingBadge == null || RouteItemsPendingCountText == null ||
            BtnDiscardRouteItems == null || BtnSaveRouteItemsRom == null) return;

        bool hasPending = FieldItemEditorService.Instance.HasPendingChanges;
        int count = FieldItemEditorService.Instance.PendingChangesCount;

        RouteItemsPendingBadge.Visibility = hasPending ? Visibility.Visible : Visibility.Collapsed;
        RouteItemsPendingCountText.Text = $"{count} {LocalizationService.Pick("modificado(s)", "modified")}";
        BtnDiscardRouteItems.Visibility = hasPending ? Visibility.Visible : Visibility.Collapsed;
        BtnSaveRouteItemsRom.Visibility = hasPending ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnEditRouteItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is RomRouteItem item)
        {
            if (!item.IsEditable)
            {
                MessageBox.Show(item.IsTm
                        ? "Las MT de campo todavía no se pueden cambiar desde el explorador de rutas."
                        : "Este objeto no se puede editar (no es un objeto de suelo normal).",
                    "Objeto no editable", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (_analysis?.Items == null || _analysis.Items.Count == 0)
            {
                MessageBox.Show("No se han cargado los objetos de la ROM para seleccionar.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dlg = new SelectItemDialog(_analysis.Items, item.ItemId);
            dlg.Owner = Window.GetWindow(this);
            if (dlg.ShowDialog() == true && dlg.SelectedItem != null)
            {
                var selected = dlg.SelectedItem;
                FieldItemEditorService.Instance.StageItem(item, selected.Id, selected.Name);
                ApplyRouteItemsFilter();
            }
        }
    }

    private void BtnDiscardRouteItems_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "¿Deseas descartar todas las modificaciones pendientes en los objetos de las rutas?",
            "Deshacer Modificaciones",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm == MessageBoxResult.Yes)
        {
            FieldItemEditorService.Instance.DiscardAllChanges(_allRoutes);
            ApplyRouteItemsFilter();
        }
    }

    private async void BtnSaveRouteItemsRom_Click(object sender, RoutedEventArgs e)
    {
        if (SwitchRomService.IsSwitchRomPath(_romPath))
        {
            MessageBox.Show(SwitchRomService.NoDirectEditMessage, "PokeOmniverse", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (string.IsNullOrWhiteSpace(_romPath))
        {
            MessageBox.Show("No hay ninguna ROM cargada para guardar.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!FieldItemEditorService.Instance.HasPendingChanges)
        {
            MessageBox.Show("No hay cambios pendientes de objetos para guardar.", "Sin Cambios", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int count = FieldItemEditorService.Instance.PendingChangesCount;
        var confirm = MessageBox.Show(
            $"¿Deseas guardar las modificaciones de objetos en la ROM?\n\nObjetos a modificar: {count}\nArchivo ROM: {System.IO.Path.GetFileName(_romPath)}\n\nSe creará automáticamente una copia de seguridad (.bak).",
            "Confirmar Modificación de ROM",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        SavingOverlay.Visibility = Visibility.Visible;
        SavingProgressBar.Value = 10;
        SavingProgressText.Text = LocalizationService.Pick("Iniciando guardado...", "Starting save...");

        var progress = new Progress<(string message, double percent)>(report =>
        {
            Dispatcher.Invoke(() =>
            {
                SavingProgressText.Text = report.message;
                SavingProgressBar.Value = report.percent;
            });
        });

        try
        {
            var result = await FieldItemEditorService.Instance.SaveFieldItemChangesAsync(_romPath, progress);
            SavingOverlay.Visibility = Visibility.Collapsed;

            if (result.Success)
            {
                MessageBox.Show(result.Message, "Guardado Exitoso", MessageBoxButton.OK, MessageBoxImage.Information);
                RomModified?.Invoke(this, _romPath);
            }
            else
            {
                MessageBox.Show($"Ocurrió un error al guardar la ROM:\n\n{result.Message}", "Error al Guardar", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            SavingOverlay.Visibility = Visibility.Collapsed;
            MessageBox.Show($"Excepción inesperada:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    #endregion

    #region Trainers Logic

    private void CatFilter_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;

        if (CatGymRadio?.IsChecked == true) _activeCategory = "gym";
        else if (CatBossRadio?.IsChecked == true) _activeCategory = "boss";
        else if (CatRegularRadio?.IsChecked == true) _activeCategory = "regular";
        else _activeCategory = "all";

        ApplyTrainerCategory();
    }

    private void ApplyTrainerCategory()
    {
        if (_analysis == null) return;

        _categoryTrainers = _activeCategory switch
        {
            "gym" => _analysis.Trainers.Gym,
            "boss" => _analysis.Trainers.Boss,
            "regular" => _analysis.Trainers.Regular,
            _ => _allTrainers
        };

        ApplyTrainersFilter();
    }

    private void SearchTrainersTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized) return;
        ApplyTrainersFilter();
    }

    private void ApplyTrainersFilter()
    {
        if (SearchTrainersTextBox == null || TrainersListBox == null) return;
        string query = SearchTrainersTextBox.Text.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(query))
        {
            _filteredTrainers = _categoryTrainers.ToList();
        }
        else
        {
            _filteredTrainers = _categoryTrainers.Where(t =>
                t.Name.ToLowerInvariant().Contains(query) ||
                t.OriginalName.ToLowerInvariant().Contains(query) ||
                t.TrainerClass.ToLowerInvariant().Contains(query) ||
                t.Team.Any(p => p.SpeciesName.ToLowerInvariant().Contains(query))
            ).ToList();
        }

        TrainersListBox.ItemsSource = _filteredTrainers;
        TrainersCountBadge.Text = $"{_filteredTrainers.Count} {LocalizationService.Pick("entrenadores", "trainers")}";

        if (_filteredTrainers.Count > 0)
        {
            if (TrainersListBox.SelectedItem == null || !_filteredTrainers.Contains((RomTrainer)TrainersListBox.SelectedItem))
            {
                TrainersListBox.SelectedIndex = 0;
            }
        }
        else
        {
            TrainerTeamItemsControl.ItemsSource = null;
            SelectedTrainerName.Text = LocalizationService.Pick("Ningún entrenador coincide", "No trainer matches");
            SelectedTrainerLocation.Text = "";
            SelectedTrainerBadgeText.Text = LocalizationService.Pick("0 encontrados", "0 found");
            SelectedTrainerTeamCountText.Text = "0 Pokémon";
        }
    }

    private void TrainersListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        if (TrainersListBox.SelectedItem is RomTrainer trainer)
        {
            SelectedTrainerName.Text = trainer.Name;
            SelectedTrainerLocation.Text = string.IsNullOrEmpty(trainer.Location) ? $"Combate #{trainer.Id}" : trainer.Location;
            SelectedTrainerBadgeText.Text = trainer.Badge;
            SelectedTrainerTeamCountText.Text = $"{trainer.Team.Count} Pokémon";

            // Color badge based on category
            if (trainer.Category == "gym")
            {
                SelectedTrainerBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(120, 53, 15)); // Amber dark
                SelectedTrainerBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36)); // Amber
            }
            else if (trainer.Category == "boss")
            {
                SelectedTrainerBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(136, 19, 55)); // Rose dark
                SelectedTrainerBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(251, 113, 133)); // Rose
            }
            else
            {
                SelectedTrainerBadgeBorder.SetResourceReference(Border.BackgroundProperty, "BrushIconBoxBg");
                SelectedTrainerBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "BrushBrandSecondary");
            }

            TrainerTeamItemsControl.ItemsSource = trainer.Team;
        }
    }

    #endregion
}
