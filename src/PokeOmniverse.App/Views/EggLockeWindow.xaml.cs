using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class EggLockeWindow : Window
{
    private readonly SaveEditorService _saveEditor;
    private readonly int _currentBox;
    private readonly List<CheckBox> _boxCheckBoxes = new();

    public EggLockeWindow(SaveEditorService saveEditor, int currentBox = 0)
    {
        InitializeComponent();
        _saveEditor = saveEditor ?? throw new ArgumentNullException(nameof(saveEditor));
        _currentBox = currentBox;

        Loaded += EggLockeWindow_Loaded;
    }

    private void EggLockeWindow_Loaded(object sender, RoutedEventArgs e)
    {
        PopulateBoxes();
        UpdateSummary();
    }

    private void PopulateBoxes()
    {
        BoxesContainer.Children.Clear();
        _boxCheckBoxes.Clear();

        int totalBoxes = _saveEditor.GetBoxCount();
        bool anyChecked = false;

        for (int i = 0; i < totalBoxes; i++)
        {
            bool isEmpty = _saveEditor.IsBoxEmpty(i);

            var cb = new CheckBox
            {
                Tag = i,
                Margin = new Thickness(0, 3, 0, 3),
                FontWeight = FontWeights.SemiBold
            };

            var stack = new StackPanel { Orientation = Orientation.Horizontal };
            var txtTitle = new TextBlock
            {
                Text = $"Caja {i + 1} ",
                Foreground = (Brush)FindResource("BrushTextPrimary")
            };
            var txtStatus = new TextBlock
            {
                Text = isEmpty ? LocalizationService.Pick("(Vacía)", "(Empty)") : LocalizationService.Pick("(Con Pokémon)", "(Has Pokémon)"),
                Foreground = isEmpty ? (Brush)FindResource("BrushEmerald") : new SolidColorBrush(Color.FromRgb(243, 156, 18)),
            };

            stack.Children.Add(txtTitle);
            stack.Children.Add(txtStatus);
            cb.Content = stack;

            cb.Checked += (s, ev) => UpdateSummary();
            cb.Unchecked += (s, ev) => UpdateSummary();

            // Default selection logic: select current box if empty, or first empty box
            if (!anyChecked && (i == _currentBox && isEmpty))
            {
                cb.IsChecked = true;
                anyChecked = true;
            }

            _boxCheckBoxes.Add(cb);
            BoxesContainer.Children.Add(cb);
        }

        // If current box wasn't empty and nothing checked yet, select first empty box
        if (!anyChecked)
        {
            var firstEmpty = _boxCheckBoxes.FirstOrDefault(cb => _saveEditor.IsBoxEmpty((int)cb.Tag!));
            if (firstEmpty != null)
                firstEmpty.IsChecked = true;
        }
    }

    private void SelectEmptyBoxes_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cb in _boxCheckBoxes)
        {
            int boxIdx = (int)cb.Tag!;
            cb.IsChecked = _saveEditor.IsBoxEmpty(boxIdx);
        }
    }

    private void DeselectAllBoxes_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cb in _boxCheckBoxes)
            cb.IsChecked = false;
    }

    private void UpdateSummary()
    {
        int selected = _boxCheckBoxes.Count(cb => cb.IsChecked == true);
        int totalEggs = selected * 30;
        TxtBoxSelectionSummary.Text = LocalizationService.Pick($"{selected} cajas seleccionadas ({totalEggs} huevos)", $"{selected} boxes selected ({totalEggs} eggs)");

        if (BtnGenerate != null)
            BtnGenerate.IsEnabled = selected > 0;
    }

    private void AbilityMode_Changed(object sender, RoutedEventArgs e)
    {
        if (PanelCapsulesInjection != null)
        {
            PanelCapsulesInjection.Visibility = RbTruant.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void Generate_Click(object sender, RoutedEventArgs e)
    {
        var targetBoxes = _boxCheckBoxes
            .Where(cb => cb.IsChecked == true)
            .Select(cb => (int)cb.Tag!)
            .ToList();

        if (targetBoxes.Count == 0)
        {
            MessageBox.Show("Debes seleccionar al menos una caja para rellenar con huevos.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Check if any selected box has existing Pokémon
        bool hasNonEmpty = targetBoxes.Any(b => !_saveEditor.IsBoxEmpty(b));
        if (hasNonEmpty)
        {
            var confirm = MessageBox.Show(
                "Una o más de las cajas seleccionadas contienen Pokémon.\n\n" +
                "Si continúas, TODOS los Pokémon de esas cajas serán SOBREESCRITOS y eliminados para dar paso a los huevos.\n\n" +
                "¿Estás seguro de que deseas continuar?",
                "Confirmación de Sobreescritura",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes)
                return;
        }

        // Build settings
        var settings = new EggLockeSettings
        {
            TargetBoxes = targetBoxes,
            OnlyBaseStage = ChkOnlyBase.IsChecked == true,
            ExcludeMajorLegendaries = ChkExcludeMajor.IsChecked == true,
            ExcludeMinorLegendaries = ChkExcludeMinor.IsChecked == true,
            PerfectIvs = ChkPerfectIvs.IsChecked == true,
            RandomizeHeldItem = ChkHeldItem.IsChecked == true,
            HatchCycles = 1
        };

        // Ability mode
        if (RbTruant.IsChecked == true)
        {
            settings.AbilityMode = EggAbilityMode.TruantWithCapsules;
            if (int.TryParse(TxtCapsulesCount.Text.Trim(), out int capCount))
                settings.AbilityCapsulesToInject = Math.Max(0, capCount);
            else
                settings.AbilityCapsulesToInject = 30;
        }
        else if (RbRandomAbility.IsChecked == true)
        {
            settings.AbilityMode = EggAbilityMode.RandomAbility;
            settings.AbilityCapsulesToInject = 0;
        }
        else
        {
            settings.AbilityMode = EggAbilityMode.BaseGameAbility;
            settings.AbilityCapsulesToInject = 0;
        }

        // Moves mode
        if (RbTackleOnly.IsChecked == true)
            settings.MovesMode = EggMovesMode.TackleOnly;
        else if (RbRandomMoves.IsChecked == true)
            settings.MovesMode = EggMovesMode.RandomMoves;
        else
            settings.MovesMode = EggMovesMode.HatchDefaultMoves;

        // Shiny rate
        if (CmbShinyRate.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag)
        {
            var parts = tag.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out int num) && int.TryParse(parts[1], out int den))
            {
                settings.ShinyRateNumerator = num;
                settings.ShinyRateDenominator = den;
            }
        }

        // Seed
        if (!string.IsNullOrWhiteSpace(TxtSeed.Text) && int.TryParse(TxtSeed.Text.Trim(), out int customSeed))
        {
            settings.Seed = customSeed;
        }

        TxtStatus.Text = LocalizationService.Pick("Generando huevos y depositando en cajas...", "Generating eggs and placing them in boxes...");
        BtnGenerate.IsEnabled = false;

        try
        {
            var result = _saveEditor.GenerateEggs(settings);
            if (result.Success)
            {
                string msg = $"¡Generación de Egglocke exitosa!\n\n" +
                             $"• Huevos generados: {result.TotalEggsGenerated}\n" +
                             $"• Cajas rellenadas: {result.TotalBoxesFilled}\n" +
                             $"• Semilla utilizada: {result.SeedUsed}\n";

                if (result.CapsulesAdded > 0)
                {
                    msg += $"• Cápsulas Habilidad añadidas a la mochila: {result.CapsulesAdded}\n";
                }

                msg += "\nRecuerda guardar los cambios en tu partida pulsando 'Guardar Partida (SAV)' en PokeOmniverse.";

                MessageBox.Show(msg, "Egglocke Completado", MessageBoxButton.OK, MessageBoxImage.Information);

                DialogResult = true;
                Close();
            }
            else
            {
                MessageBox.Show(result.Message, "Error al generar huevos", MessageBoxButton.OK, MessageBoxImage.Error);
                TxtStatus.Text = result.Message;
                BtnGenerate.IsEnabled = true;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ocurrió un error inesperado: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            TxtStatus.Text = ex.Message;
            BtnGenerate.IsEnabled = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
