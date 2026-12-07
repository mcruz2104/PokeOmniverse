using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class SelectPokemonDialog : Window
{
    private readonly List<RomPokemon> _allSpecies;
    private List<RomPokemon> _filteredSpecies = new();

    public RomPokemon? SelectedSpecies { get; private set; }

    public SelectPokemonDialog(IEnumerable<RomPokemon> speciesList, int currentSelectedId = 0)
    {
        InitializeComponent();
        _allSpecies = speciesList?.OrderBy(p => p.Id).ToList() ?? new List<RomPokemon>();
        ApplyFilter();

        if (currentSelectedId > 0)
        {
            var match = _filteredSpecies.FirstOrDefault(p => p.Id == currentSelectedId);
            if (match != null)
            {
                SpeciesListBox.SelectedItem = match;
                SpeciesListBox.ScrollIntoView(match);
            }
        }

        Loaded += (s, e) => SearchTextBox.Focus();
    }

    private void ApplyFilter()
    {
        string q = SearchTextBox?.Text.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrEmpty(q))
        {
            _filteredSpecies = _allSpecies;
        }
        else
        {
            _filteredSpecies = _allSpecies.Where(p =>
                p.Id.ToString().Contains(q) ||
                p.Name.ToLowerInvariant().Contains(q) ||
                p.Type1.ToLowerInvariant().Contains(q) ||
                p.Type2.ToLowerInvariant().Contains(q)).ToList();
        }

        SpeciesListBox.ItemsSource = _filteredSpecies;
        ResultsCountText.Text = $"{_filteredSpecies.Count} {LocalizationService.Pick("especies", "species")}";
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    private void SpeciesListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SpeciesListBox.SelectedItem is RomPokemon p)
        {
            SelectedSpecies = p;
            DialogResult = true;
            Close();
        }
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        if (SpeciesListBox.SelectedItem is RomPokemon p)
        {
            SelectedSpecies = p;
            DialogResult = true;
            Close();
        }
        else
        {
            MessageBox.Show("Por favor, selecciona un Pokémon de la lista.", "Seleccionar Especie", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
