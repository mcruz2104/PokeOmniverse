using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using PKHeX.Core;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public class EditableInventoryItem
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public string SpriteUrl => SpriteCacheService.GetItemSpriteUrl(Index);
}

public partial class InventoryEditorPanel : UserControl
{
    private SaveEditorService? _saveEditor;
    private readonly Dictionary<InventoryType, ObservableCollection<EditableInventoryItem>> _pouchMap = new();
    private readonly Dictionary<InventoryType, int> _pouchCapacities = new();
    private InventoryType _currentType = InventoryType.Items;
    private bool _isUpdatingUi = false;

    public InventoryEditorPanel()
    {
        InitializeComponent();
    }

    public bool HasInventory => _saveEditor != null && _pouchMap.Count > 0;

    /// <summary>Carga (o recarga) el inventario de la partida abierta, descartando cambios sin aplicar.</summary>
    public void LoadFrom(SaveEditorService saveEditor)
    {
        _saveEditor = saveEditor;
        LoadInventory();
    }

    private void LoadInventory()
    {
        _pouchMap.Clear();
        _pouchCapacities.Clear();
        if (_saveEditor == null) return;
        var pouches = _saveEditor.GetInventoryPouches();
        foreach (var p in pouches)
        {
            var obs = new ObservableCollection<EditableInventoryItem>(
                p.Items.Select(i => new EditableInventoryItem
                {
                    Index = i.Index,
                    Name = i.Name,
                    Count = i.Count
                })
            );
            _pouchMap[p.Type] = obs;
            _pouchCapacities[p.Type] = p.MaxCapacity;
        }

        if (TabPouchItems.IsChecked == true) SwitchPouch(InventoryType.Items);
        else TabPouchItems.IsChecked = true;
    }

    private void SwitchPouch(InventoryType type)
    {
        _currentType = type;
        if (TxtFilterCurrent != null)
        {
            TxtFilterCurrent.Text = string.Empty;
        }

        if (_pouchMap.TryGetValue(type, out var list))
        {
            ItemsDataGrid.ItemsSource = list;
            ApplyFilter();
            if (list.Count > 0)
            {
                ItemsDataGrid.SelectedIndex = 0;
            }
        }
        else
        {
            ItemsDataGrid.ItemsSource = null;
        }

        UpdateSlotsCount();
    }

    private void ApplyFilter()
    {
        if (ItemsDataGrid.ItemsSource == null) return;
        var view = CollectionViewSource.GetDefaultView(ItemsDataGrid.ItemsSource);
        if (view == null) return;

        string filter = TxtFilterCurrent?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(filter))
        {
            view.Filter = null;
        }
        else
        {
            view.Filter = obj =>
            {
                if (obj is EditableInventoryItem item)
                {
                    return item.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                           item.Index.ToString().Contains(filter);
                }
                return false;
            };
        }
    }

    private void TxtFilterCurrent_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    private void UpdateSlotsCount()
    {
        if (TxtSlotsCount == null) return;
        int current = _pouchMap.TryGetValue(_currentType, out var list) ? list.Count : 0;
        int cap = _pouchCapacities.TryGetValue(_currentType, out int maxCap) ? maxCap : current;
        string fmt = LocalizationService.Instance.GetString("Loc_InvSlotsCount");
        if (string.IsNullOrWhiteSpace(fmt)) fmt = "{0} / {1} ranuras ocupadas";
        TxtSlotsCount.Text = string.Format(fmt, current, cap);
    }

    private string GetPouchDisplayName(InventoryType type)
    {
        return type switch
        {
            InventoryType.Items => LocalizationService.Instance.GetString("Loc_InvTabItems"),
            InventoryType.KeyItems => LocalizationService.Instance.GetString("Loc_InvTabKey"),
            InventoryType.TMHMs => LocalizationService.Instance.GetString("Loc_InvTabTm"),
            InventoryType.Medicine => LocalizationService.Instance.GetString("Loc_InvTabMedicine"),
            InventoryType.Berries => LocalizationService.Instance.GetString("Loc_InvTabBerries"),
            _ => type.ToString()
        };
    }

    private void AddItem_Click(object sender, RoutedEventArgs e)
    {
        if (_saveEditor == null || !_pouchMap.TryGetValue(_currentType, out var list)) return;
        int maxCap = _pouchCapacities.TryGetValue(_currentType, out int cap) ? cap : 999;

        var addWindow = new AddItemWindow(
            _saveEditor,
            _currentType,
            GetPouchDisplayName(_currentType),
            list,
            maxCap)
        {
            Owner = Window.GetWindow(this)
        };

        if (addWindow.ShowDialog() == true && addWindow.LastAddedItem != null)
        {
            ApplyFilter();
            ItemsDataGrid.SelectedItem = addWindow.LastAddedItem;
            ItemsDataGrid.ScrollIntoView(addWindow.LastAddedItem);
            UpdateSlotsCount();
        }
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsDataGrid.SelectedItem is not EditableInventoryItem selected)
        {
            MessageBox.Show(
                "Selecciona un objeto de la lista para quitarlo.",
                "Selección requerida",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        if (_pouchMap.TryGetValue(_currentType, out var list))
        {
            var res = MessageBox.Show(
                $"¿Estás seguro de que deseas quitar \"{selected.Name}\" de la bolsa?",
                "Confirmar eliminación",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (res == MessageBoxResult.Yes)
            {
                int index = list.IndexOf(selected);
                list.Remove(selected);
                UpdateSlotsCount();

                if (list.Count > 0)
                {
                    int nextIdx = Math.Clamp(index, 0, list.Count - 1);
                    ItemsDataGrid.SelectedIndex = nextIdx;
                }
            }
        }
    }

    private void PouchTab_Checked(object sender, RoutedEventArgs e)
    {
        if (TabPouchItems == null || TabPouchKey == null || TabPouchTm == null || TabPouchMedicine == null || TabPouchBerries == null)
            return;

        if (TabPouchItems.IsChecked == true) SwitchPouch(InventoryType.Items);
        else if (TabPouchKey.IsChecked == true) SwitchPouch(InventoryType.KeyItems);
        else if (TabPouchTm.IsChecked == true) SwitchPouch(InventoryType.TMHMs);
        else if (TabPouchMedicine.IsChecked == true) SwitchPouch(InventoryType.Medicine);
        else if (TabPouchBerries.IsChecked == true) SwitchPouch(InventoryType.Berries);
    }

    private void ItemsDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ItemsDataGrid.SelectedItem is EditableInventoryItem item)
        {
            _isUpdatingUi = true;
            try
            {
                TxtItemCount.Text = item.Count.ToString();
            }
            finally
            {
                _isUpdatingUi = false;
            }
        }
        else
        {
            _isUpdatingUi = true;
            try
            {
                TxtItemCount.Text = "0";
            }
            finally
            {
                _isUpdatingUi = false;
            }
        }
    }

    private void TxtItemCount_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        if (ItemsDataGrid.SelectedItem is EditableInventoryItem item)
        {
            if (int.TryParse(TxtItemCount.Text, out int count))
            {
                int maxAllowed = _currentType == InventoryType.KeyItems ? 1 : 999;
                item.Count = Math.Clamp(count, 1, maxAllowed);
                ItemsDataGrid.Items.Refresh();
            }
        }
    }

    private void CountUp_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsDataGrid.SelectedItem is EditableInventoryItem item)
        {
            int maxAllowed = _currentType == InventoryType.KeyItems ? 1 : 999;
            item.Count = Math.Min(maxAllowed, item.Count + 1);
            TxtItemCount.Text = item.Count.ToString();
            ItemsDataGrid.Items.Refresh();
        }
    }

    private void CountDown_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsDataGrid.SelectedItem is EditableInventoryItem item)
        {
            item.Count = Math.Max(1, item.Count - 1);
            TxtItemCount.Text = item.Count.ToString();
            ItemsDataGrid.Items.Refresh();
        }
    }

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        if (_pouchMap.TryGetValue(_currentType, out var list))
        {
            var sorted = list.OrderBy(i => i.Name).ToList();
            list.Clear();
            foreach (var item in sorted)
            {
                list.Add(item);
            }
            ApplyFilter();
            ItemsDataGrid.Items.Refresh();
        }
    }

    private void MaxAll_Click(object sender, RoutedEventArgs e)
    {
        if (_pouchMap.TryGetValue(_currentType, out var list))
        {
            int target = _currentType == InventoryType.KeyItems ? 1 : 995;
            foreach (var item in list)
            {
                item.Count = target;
            }
            ItemsDataGrid.Items.Refresh();
            if (ItemsDataGrid.SelectedItem is EditableInventoryItem selected)
            {
                TxtItemCount.Text = selected.Count.ToString();
            }
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_saveEditor == null) return;
        foreach (var kvp in _pouchMap)
        {
            var rawList = kvp.Value.Select(i => (i.Index, i.Count)).ToList();
            _saveEditor.SaveInventoryPouch(kvp.Key, rawList);
        }

        // Recarga desde la partida para mostrar exactamente lo que ha quedado guardado.
        LoadInventory();
        MessageBox.Show(
            "Inventario aplicado a la partida.\n\nPulsa \"Guardar en Disco\" para escribirlo en el archivo .sav.",
            "Inventario", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Discard_Click(object sender, RoutedEventArgs e)
    {
        LoadInventory();
    }
}
