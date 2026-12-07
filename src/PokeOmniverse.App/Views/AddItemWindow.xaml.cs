using System;
using PokeOmniverse.App.Controls;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PKHeX.Core;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public class AddItemDisplayModel
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public string SpriteUrl => SpriteCacheService.GetItemSpriteUrl(Index, Name);
    public int InBagCount { get; set; }
    public Visibility InBagVisibility => InBagCount > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string InBagText => $"En bolsa: {InBagCount}";
}

public partial class AddItemWindow : Window
{
    private readonly InventoryType _pouchType;
    private readonly ObservableCollection<EditableInventoryItem> _currentItems;
    private readonly int _maxCapacity;
    private readonly List<AddItemDisplayModel> _allItems = new();
    private List<AddItemDisplayModel> _filteredItems = new();
    private bool _isKeyItem;

    public bool ItemAdded { get; private set; } = false;
    public EditableInventoryItem? LastAddedItem { get; private set; }

    public AddItemWindow(
        SaveEditorService saveEditor,
        InventoryType pouchType,
        string pouchDisplayName,
        ObservableCollection<EditableInventoryItem> currentItems,
        int maxCapacity)
    {
        InitializeComponent();
        _pouchType = pouchType;
        _currentItems = currentItems;
        _maxCapacity = maxCapacity > 0 ? maxCapacity : 999;
        _isKeyItem = pouchType == InventoryType.KeyItems;

        PixelText.SetText(TxtPouchTitle, LocalizationService.Pick($"🎒 Añadir Objeto a: {pouchDisplayName}", $"🎒 Add Item to: {pouchDisplayName}"));
        UpdateSlotsDisplay();

        if (_isKeyItem)
        {
            TxtQuantity.Text = "1";
            TxtQuantity.IsEnabled = false;
        }

        // Load available items
        var available = saveEditor.GetAvailableItemsForPouch(pouchType);
        foreach (var it in available)
        {
            var inBag = currentItems.FirstOrDefault(c => c.Index == it.Index);
            _allItems.Add(new AddItemDisplayModel
            {
                Index = it.Index,
                Name = it.Name,
                InBagCount = inBag?.Count ?? 0
            });
        }

        _filteredItems = _allItems.ToList();
        LstAvailableItems.ItemsSource = _filteredItems;

        if (_filteredItems.Count > 0)
        {
            LstAvailableItems.SelectedIndex = 0;
        }

        Loaded += (s, e) =>
        {
            TxtSearch.Focus();
            TxtSearch.SelectAll();
        };
    }

    private void UpdateSlotsDisplay()
    {
        string fmt = LocalizationService.Instance.GetString("Loc_InvSlotsCount");
        TxtPouchSlots.Text = string.Format(fmt, _currentItems.Count, _maxCapacity);
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        string query = TxtSearch.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            _filteredItems = _allItems.ToList();
        }
        else
        {
            _filteredItems = _allItems.Where(item =>
                item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Index.ToString().Contains(query)
            ).ToList();
        }

        LstAvailableItems.ItemsSource = _filteredItems;
        if (_filteredItems.Count > 0)
        {
            LstAvailableItems.SelectedIndex = 0;
        }
    }

    private void TxtSearch_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            LstAvailableItems.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            AddSelected();
            e.Handled = true;
        }
    }

    private void LstAvailableItems_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddSelected();
            e.Handled = true;
        }
    }

    private void LstAvailableItems_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        PixelText.SetText(TxtFeedback, string.Empty);
    }

    private void LstAvailableItems_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        AddSelected();
    }

    private void QtyDown_Click(object sender, RoutedEventArgs e)
    {
        if (_isKeyItem) return;
        if (int.TryParse(TxtQuantity.Text, out int q))
        {
            TxtQuantity.Text = Math.Max(1, q - 1).ToString();
        }
    }

    private void QtyUp_Click(object sender, RoutedEventArgs e)
    {
        if (_isKeyItem) return;
        if (int.TryParse(TxtQuantity.Text, out int q))
        {
            TxtQuantity.Text = Math.Min(999, q + 1).ToString();
        }
    }

    private void PresetQty_Click(object sender, RoutedEventArgs e)
    {
        if (_isKeyItem) return;
        if (sender is Button b && int.TryParse(b.Tag?.ToString(), out int target))
        {
            TxtQuantity.Text = target.ToString();
        }
    }

    private void TxtQuantity_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isKeyItem)
        {
            if (TxtQuantity.Text != "1") TxtQuantity.Text = "1";
            return;
        }

        if (int.TryParse(TxtQuantity.Text, out int val))
        {
            int clamped = Math.Clamp(val, 1, 999);
            if (val != clamped)
            {
                TxtQuantity.Text = clamped.ToString();
            }
        }
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        AddSelected();
    }

    private void AddSelected()
    {
        if (LstAvailableItems.SelectedItem is not AddItemDisplayModel item)
        {
            MessageBox.Show(
                "Selecciona un objeto de la lista para añadirlo.",
                "Selección Requerida",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        int quantity = 1;
        if (!_isKeyItem && int.TryParse(TxtQuantity.Text, out int parsed))
        {
            quantity = Math.Clamp(parsed, 1, 999);
        }

        // Check if item already exists in currentItems
        var existing = _currentItems.FirstOrDefault(c => c.Index == item.Index);
        if (existing != null)
        {
            int maxAllowed = _isKeyItem ? 1 : 999;
            existing.Count = Math.Clamp(existing.Count + quantity, 1, maxAllowed);
            item.InBagCount = existing.Count;
            LstAvailableItems.Items.Refresh();
            LastAddedItem = existing;
            ItemAdded = true;

            string msg = string.Format(
                LocalizationService.Instance.GetString("Loc_InvAlreadyInPouch"),
                existing.Count);
            PixelText.SetText(TxtFeedback, LocalizationService.Pick($"✓ Actualizado: {item.Name} ({existing.Count})", $"✓ Updated: {item.Name} ({existing.Count})"));

            DialogResult = true;
            Close();
            return;
        }

        // Check maximum capacity of pouch
        if (_currentItems.Count >= _maxCapacity)
        {
            string fmt = LocalizationService.Instance.GetString("Loc_InvPouchFull");
            string fullMsg = string.Format(fmt, _maxCapacity);
            MessageBox.Show(fullMsg, "Bolsa Llena", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var newItem = new EditableInventoryItem
        {
            Index = item.Index,
            Name = item.Name,
            Count = quantity
        };

        _currentItems.Add(newItem);
        item.InBagCount = quantity;
        LstAvailableItems.Items.Refresh();
        UpdateSlotsDisplay();

        LastAddedItem = newItem;
        ItemAdded = true;
        PixelText.SetText(TxtFeedback, LocalizationService.Pick($"✓ ¡Añadido {item.Name} (x{quantity})!", $"✓ Added {item.Name} (x{quantity})!"));

        DialogResult = true;
        Close();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = ItemAdded;
        Close();
    }
}
