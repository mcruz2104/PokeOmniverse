using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class SelectItemDialog : Window
{
    private readonly List<RomItemPrice> _allItems;
    private List<RomItemPrice> _filteredItems = new();

    public RomItemPrice? SelectedItem { get; private set; }

    public SelectItemDialog(IEnumerable<RomItemPrice> itemsList, int currentSelectedId = 0)
    {
        InitializeComponent();
        _allItems = itemsList?.OrderBy(i => i.Id).ToList() ?? new List<RomItemPrice>();
        ApplyFilter();

        if (currentSelectedId > 0)
        {
            var match = _filteredItems.FirstOrDefault(i => i.Id == currentSelectedId);
            if (match != null)
            {
                ItemsListBox.SelectedItem = match;
                ItemsListBox.ScrollIntoView(match);
            }
        }

        Loaded += (s, e) => SearchTextBox.Focus();
    }

    private void ApplyFilter()
    {
        string q = SearchTextBox?.Text.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrEmpty(q))
        {
            _filteredItems = _allItems;
        }
        else
        {
            _filteredItems = _allItems.Where(i =>
                i.Id.ToString().Contains(q) ||
                i.Name.ToLowerInvariant().Contains(q)).ToList();
        }

        ItemsListBox.ItemsSource = _filteredItems;
        ResultsCountText.Text = $"{_filteredItems.Count} {LocalizationService.Pick("objetos", "items")}";
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    private void ItemsListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsListBox.SelectedItem is RomItemPrice it)
        {
            SelectedItem = it;
            DialogResult = true;
            Close();
        }
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsListBox.SelectedItem is RomItemPrice it)
        {
            SelectedItem = it;
            DialogResult = true;
            Close();
        }
        else
        {
            MessageBox.Show("Por favor, selecciona un objeto de la lista.", "Seleccionar Objeto", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
