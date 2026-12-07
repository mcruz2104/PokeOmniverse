using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

/// <summary>
/// Busca Pokémon en el equipo y en todas las cajas de la partida abierta.
/// Al elegir un resultado, <see cref="SelectedResult"/> indica dónde está.
/// </summary>
public partial class BoxSearchWindow : Window
{
    private sealed class ResultRow
    {
        public required PokemonSearchResult Result { get; init; }
        public required string Title { get; init; }
        public required string Location { get; init; }
    }

    private readonly SaveEditorService _saveEditor;
    private readonly IReadOnlyList<string> _boxNames;

    public PokemonSearchResult? SelectedResult { get; private set; }

    public BoxSearchWindow(SaveEditorService saveEditor, IReadOnlyList<string> boxNames)
    {
        InitializeComponent();
        _saveEditor = saveEditor;
        _boxNames = boxNames;
        Loaded += (_, _) => TxtQuery.Focus();
        UpdateResults();
    }

    private void UpdateResults()
    {
        var results = _saveEditor.SearchPokemon(TxtQuery.Text);
        LstResults.ItemsSource = results.Select(r => new ResultRow
        {
            Result = r,
            Title = r.IsEgg
                ? $"Huevo de {r.SpeciesName}"
                : string.IsNullOrEmpty(r.Nickname) || r.Nickname == r.SpeciesName
                    ? $"{r.SpeciesName}  ·  Nv. {r.Level}"
                    : $"{r.SpeciesName} \"{r.Nickname}\"  ·  Nv. {r.Level}",
            Location = r.IsParty
                ? $"Equipo · posición {r.Slot + 1}"
                : $"{BoxName(r.Box)} · ranura {r.Slot + 1}"
        }).ToList();

        if (LstResults.Items.Count > 0) LstResults.SelectedIndex = 0;
        TxtCount.Text = string.IsNullOrWhiteSpace(TxtQuery.Text)
            ? ""
            : $"{LstResults.Items.Count} resultado(s)";
    }

    private string BoxName(int box) => box >= 0 && box < _boxNames.Count ? _boxNames[box] : $"Caja {box + 1}";

    private void TxtQuery_TextChanged(object sender, TextChangedEventArgs e) => UpdateResults();

    private void TxtQuery_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Accept();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && LstResults.Items.Count > 0)
        {
            LstResults.SelectedIndex = System.Math.Min(LstResults.SelectedIndex + 1, LstResults.Items.Count - 1);
            LstResults.ScrollIntoView(LstResults.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && LstResults.Items.Count > 0)
        {
            LstResults.SelectedIndex = System.Math.Max(LstResults.SelectedIndex - 1, 0);
            LstResults.ScrollIntoView(LstResults.SelectedItem);
            e.Handled = true;
        }
    }

    private void LstResults_MouseDoubleClick(object sender, MouseButtonEventArgs e) => Accept();

    private void LstResults_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Accept();
    }

    private void Go_Click(object sender, RoutedEventArgs e) => Accept();

    private void Accept()
    {
        if (LstResults.SelectedItem is not ResultRow row) return;
        SelectedResult = row.Result;
        DialogResult = true;
    }
}
