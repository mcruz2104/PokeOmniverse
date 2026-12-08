using System;
using PokeOmniverse.App.Controls;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class ShopExplorerView : UserControl
{
    private string _romPath = string.Empty;
    private List<RomShop> _allShops = new();
    private List<RomShop> _filteredShops = new();
    private List<RomItemPrice> _allItems = new();
    private List<RomItemPrice> _filteredItems = new();
    private RomShop? _selectedShop;

    public event EventHandler<string>? RomModified;

    public ShopExplorerView()
    {
        InitializeComponent();
        ShopEditorService.Instance.PendingChangesChanged += OnPendingChangesChanged;
        UpdateEmptyState();
    }

    private void UpdateEmptyState()
    {
        bool hasData = _allShops.Count > 0 || _allItems.Count > 0;
        EmptyStateCard.Visibility = hasData ? Visibility.Collapsed : Visibility.Visible;
        MainContentGrid.Visibility = hasData ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetShopData(List<RomShop> shops, List<RomItemPrice> items, string gameTitle, string romPath)
    {
        _romPath = romPath;
        _allShops = shops ?? new List<RomShop>();
        _allItems = items ?? new List<RomItemPrice>();

        ShopSubtitleText.Text = $"{gameTitle} • {romPath}";
        TotalShopsBadgeText.Text = LocalizationService.Pick($"{_allShops.Count} Tiendas • {_allItems.Count} Objetos", $"{_allShops.Count} Shops • {_allItems.Count} Items");

        ShopEditorService.Instance.Initialize(_allShops, _allItems);

        // Populate Catalog combo
        CatalogItemComboBox.ItemsSource = _allItems;

        ApplyShopsFilter();
        ApplyPricesFilter();
        UpdateEmptyState();

        // Espada/Escudo: las tiendas todavía no se leen de la ROM (antes salían inventadas).
        if (SwitchRomService.IsSwitchRomPath(romPath))
            ShopEmptyDescText.Text = LocalizationService.Pick("Las tiendas de los juegos de Switch todavía no se leen de la ROM. El randomizer sí las cambia (opción de tiendas especiales).", "Shops in Switch games are not read from the ROM yet. The randomizer does change them (special shops option).");
        else
            ShopEmptyDescText.SetResourceReference(TextBlock.TextProperty, "Loc_ShopEmptyDesc");

        if (_filteredShops.Count > 0)
        {
            ShopsListBox.SelectedIndex = 0;
        }
    }

    private void OnPendingChangesChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            bool hasChanges = ShopEditorService.Instance.HasPendingChanges;
            int count = ShopEditorService.Instance.PendingChangesCount;

            PendingEditsBadge.Visibility = hasChanges ? Visibility.Visible : Visibility.Collapsed;
            PixelText.SetText(PendingEditsText, LocalizationService.Pick($"⚠️ {count} cambio{(count == 1 ? "" : "s")} pendiente{(count == 1 ? "" : "s")}", $"⚠️ {count} pending change{(count == 1 ? "" : "s")}"));
            BtnDiscardChanges.Visibility = hasChanges ? Visibility.Visible : Visibility.Collapsed;

            if (_selectedShop != null)
            {
                ShopEditedBadge.Visibility = _selectedShop.IsEdited ? Visibility.Visible : Visibility.Collapsed;
            }

            ShopsListBox.Items.Refresh();
            ShopItemsListBox.Items.Refresh();
            PriceItemsListBox.Items.Refresh();
        });
    }

    #region Tab Navigation
    private void TabRadioShops_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelShops != null && PanelPrices != null)
        {
            PanelShops.Visibility = Visibility.Visible;
            PanelPrices.Visibility = Visibility.Collapsed;
        }
    }

    private void TabRadioPrices_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelShops != null && PanelPrices != null)
        {
            PanelShops.Visibility = Visibility.Collapsed;
            PanelPrices.Visibility = Visibility.Visible;
        }
    }
    #endregion

    #region Shops Management
    private void ApplyShopsFilter()
    {
        string filter = SearchShopTextBox?.Text?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrEmpty(filter))
        {
            _filteredShops = new List<RomShop>(_allShops);
        }
        else
        {
            _filteredShops = _allShops.Where(s => s.DisplayTitle.ToLowerInvariant().Contains(filter)).ToList();
        }

        ShopsListBox.ItemsSource = _filteredShops;
        FilteredShopCountText.Text = $"{_filteredShops.Count} / {_allShops.Count}";
    }

    private void SearchShopTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyShopsFilter();
    }

    private void ShopsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectedShop = ShopsListBox.SelectedItem as RomShop;
        if (_selectedShop == null)
        {
            ActiveShopTitleText.Text = LocalizationService.Pick("Selecciona una tienda", "Select a shop");
            ShopItemsListBox.ItemsSource = null;
            ShopEditedBadge.Visibility = Visibility.Collapsed;
            return;
        }

        ActiveShopTitleText.Text = _selectedShop.DisplayTitle;
        ShopEditedBadge.Visibility = _selectedShop.IsEdited ? Visibility.Visible : Visibility.Collapsed;
        ShopItemsListBox.ItemsSource = _selectedShop.Items;
        AddItemPanel.Visibility = Visibility.Collapsed;
    }

    private void BtnToggleAddPanel_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedShop == null) return;
        AddItemPanel.Visibility = AddItemPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }

    private void BtnCloseAddPanel_Click(object sender, RoutedEventArgs e)
    {
        AddItemPanel.Visibility = Visibility.Collapsed;
    }

    private void BtnConfirmAddItem_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedShop == null) return;

        if (_selectedShop.MaxItems > 0 && _selectedShop.Items.Count >= _selectedShop.MaxItems)
        {
            MessageBox.Show($"Esta tienda tiene un límite máximo de {_selectedShop.MaxItems} objetos en la ROM (la tabla interna del juego tiene casillas fijas).\n\nPara añadir un nuevo objeto, elimina o sustituye uno de los existentes.", "Capacidad máxima alcanzada", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        RomItemPrice? selectedItem = CatalogItemComboBox.SelectedItem as RomItemPrice;
        if (selectedItem == null && !string.IsNullOrWhiteSpace(CatalogItemComboBox.Text))
        {
            string txt = CatalogItemComboBox.Text.Trim();
            selectedItem = _allItems.FirstOrDefault(it =>
                it.Name.Equals(txt, StringComparison.OrdinalIgnoreCase) ||
                it.DisplayName.Equals(txt, StringComparison.OrdinalIgnoreCase));
        }

        if (selectedItem == null)
        {
            MessageBox.Show("Por favor selecciona un objeto válido del catálogo.", "Objeto no seleccionado", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var newShopItem = new RomShopItem
        {
            Id = selectedItem.Id,
            Name = selectedItem.Name,
            Price = selectedItem.BuyPrice
        };

        _selectedShop.Items.Add(newShopItem);
        ShopEditorService.Instance.StageShopItems(_selectedShop, _selectedShop.Items.Select(x => x.Id).ToList());

        ShopItemsListBox.Items.Refresh();
        ShopsListBox.Items.Refresh();
        AddItemPanel.Visibility = Visibility.Collapsed;
    }

    private void BtnMoveItemUp_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedShop == null) return;
        if (sender is Button btn && btn.Tag is RomShopItem item)
        {
            int idx = _selectedShop.Items.IndexOf(item);
            if (idx > 0)
            {
                _selectedShop.Items.RemoveAt(idx);
                _selectedShop.Items.Insert(idx - 1, item);
                ShopEditorService.Instance.StageShopItems(_selectedShop, _selectedShop.Items.Select(x => x.Id).ToList());
                ShopItemsListBox.Items.Refresh();
            }
        }
    }

    private void BtnMoveItemDown_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedShop == null) return;
        if (sender is Button btn && btn.Tag is RomShopItem item)
        {
            int idx = _selectedShop.Items.IndexOf(item);
            if (idx >= 0 && idx < _selectedShop.Items.Count - 1)
            {
                _selectedShop.Items.RemoveAt(idx);
                _selectedShop.Items.Insert(idx + 1, item);
                ShopEditorService.Instance.StageShopItems(_selectedShop, _selectedShop.Items.Select(x => x.Id).ToList());
                ShopItemsListBox.Items.Refresh();
            }
        }
    }

    private void BtnDeleteItem_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedShop == null) return;
        if (sender is Button btn && btn.Tag is RomShopItem item)
        {
            _selectedShop.Items.Remove(item);
            ShopEditorService.Instance.StageShopItems(_selectedShop, _selectedShop.Items.Select(x => x.Id).ToList());
            ShopItemsListBox.Items.Refresh();
            ShopsListBox.Items.Refresh();
        }
    }

    private void BtnResetShop_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedShop == null) return;
        // Reset this single shop
        ShopEditorService.Instance.DiscardAllChanges(new List<RomShop> { _selectedShop }, new List<RomItemPrice>());
        ShopItemsListBox.Items.Refresh();
        ShopsListBox.Items.Refresh();
    }
    #endregion

    #region Price Editor
    private void ApplyPricesFilter()
    {
        string filter = SearchPriceItemsTextBox?.Text?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrEmpty(filter))
        {
            _filteredItems = new List<RomItemPrice>(_allItems);
        }
        else
        {
            _filteredItems = _allItems.Where(it =>
                it.Name.ToLowerInvariant().Contains(filter) ||
                it.Id.ToString().Contains(filter) ||
                it.DisplayName.ToLowerInvariant().Contains(filter)).ToList();
        }

        PriceItemsListBox.ItemsSource = _filteredItems;
        FilteredPricesCountText.Text = $"{_filteredItems.Count} / {_allItems.Count} {LocalizationService.Pick("Objetos", "Items")}";
    }

    private void SearchPriceItemsTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyPricesFilter();
    }

    private void TxtItemBuyPrice_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb && tb.DataContext is RomItemPrice item)
        {
            if (int.TryParse(tb.Text, out int newPrice))
            {
                ShopEditorService.Instance.StageItemPrice(item, newPrice);
                PriceItemsListBox.Items.Refresh();
            }
            else
            {
                tb.Text = item.BuyPrice.ToString();
            }
        }
    }

    private void BtnBatchHalf_Click(object sender, RoutedEventArgs e)
    {
        ShopEditorService.Instance.ApplyPriceMultiplier(0.5, _filteredItems);
        PriceItemsListBox.Items.Refresh();
    }

    private void BtnBatchDouble_Click(object sender, RoutedEventArgs e)
    {
        ShopEditorService.Instance.ApplyPriceMultiplier(2.0, _filteredItems);
        PriceItemsListBox.Items.Refresh();
    }

    private void BtnBatchBalanced_Click(object sender, RoutedEventArgs e)
    {
        ShopEditorService.Instance.ApplyBalancedPricesFlag();
        MessageBox.Show("Se aplicarán los precios balanceados oficiales de PokeRandoZX al guardar la ROM.", "Precios Balanceados", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnBatchReset_Click(object sender, RoutedEventArgs e)
    {
        ShopEditorService.Instance.DiscardAllChanges(new List<RomShop>(), _allItems);
        PriceItemsListBox.Items.Refresh();
    }

    private void BtnBatchApplyCustom_Click(object sender, RoutedEventArgs e)
    {
        if (double.TryParse(CustomMultiplierTextBox.Text.Replace(",", "."), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double mult))
        {
            if (mult <= 0)
            {
                MessageBox.Show("El factor debe ser mayor a 0.", "Multiplicador Inválido", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ShopEditorService.Instance.ApplyPriceMultiplier(mult, _filteredItems);
            PriceItemsListBox.Items.Refresh();
        }
        else
        {
            MessageBox.Show("Introduce un número válido (ejemplo: 1.5 o 0.8)", "Formato Incorrecto", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
    #endregion

    #region Save & Discard
    private void BtnDiscardChanges_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show("¿Deseas descartar todas las modificaciones pendientes en tiendas y precios?", "Deshacer Todo", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm == MessageBoxResult.Yes)
        {
            ShopEditorService.Instance.DiscardAllChanges(_allShops, _allItems);
            ShopsListBox.Items.Refresh();
            ShopItemsListBox.Items.Refresh();
            PriceItemsListBox.Items.Refresh();
        }
    }

    private async void BtnSaveRomChanges_Click(object sender, RoutedEventArgs e)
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

        if (!ShopEditorService.Instance.HasPendingChanges)
        {
            MessageBox.Show("No hay cambios pendientes de tiendas o precios para guardar.", "Sin Cambios", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = MessageBox.Show($"¿Deseas guardar los cambios en la ROM?\n\nArchivo: {System.IO.Path.GetFileName(_romPath)}\nSe creará automáticamente una copia de seguridad (.bak).", "Confirmar Guardado", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        SavingOverlay.Visibility = Visibility.Visible;
        SavingProgressBar.Value = 10;
        SavingProgressText.Text = LocalizationService.Pick("Iniciando guardado...", "Starting save...");

        var progress = new Progress<(string message, int percent)>(report =>
        {
            Dispatcher.Invoke(() =>
            {
                SavingProgressText.Text = report.message;
                SavingProgressBar.Value = report.percent;
            });
        });

        try
        {
            var result = await ShopEditorService.Instance.SaveRomChangesAsync(_romPath, progress);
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
}
