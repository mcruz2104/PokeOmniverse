using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PokeOmniverse.App.Controls;
using PokeOmniverse.App.Services;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class RomPokedexView : UserControl
{
    public static readonly DependencyProperty SearchableMovesProperty =
        DependencyProperty.Register(nameof(SearchableMoves), typeof(IReadOnlyList<SearchPickerItem>), typeof(RomPokedexView), new PropertyMetadata(null));

    public IReadOnlyList<SearchPickerItem>? SearchableMoves
    {
        get => (IReadOnlyList<SearchPickerItem>?)GetValue(SearchableMovesProperty);
        set => SetValue(SearchableMovesProperty, value);
    }

    public static readonly DependencyProperty IsDevModeProperty =
        DependencyProperty.Register(nameof(IsDevMode), typeof(bool), typeof(RomPokedexView), new PropertyMetadata(false, OnIsDevModeChanged));

    public bool IsDevMode
    {
        get => (bool)GetValue(IsDevModeProperty);
        set => SetValue(IsDevModeProperty, value);
    }

    public bool IsReadOnlyMode => !IsDevMode;

    private static void OnIsDevModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RomPokedexView view)
        {
            view.ApplyDevModeUI((bool)e.NewValue);
        }
    }

    public IReadOnlyList<SearchPickerItem>? SearchableAbilities { get; private set; }

    private List<RomPokemon> _allPokemon = new();
    private List<RomPokemon> _filteredPokemon = new();
    private RomPokemon? _currentMon;
    private List<RomStaticPokemon> _allStatics = new();
    private List<RomStaticPokemon> _filteredStatics = new();
    private string _selectedStaticCategory = "Todos";
    private string _activeRomPath = string.Empty;
    private bool _isInitialized = false;
    private bool _isLoadingPokemon = false;

    public event EventHandler<string>? RomModified;

    public RomPokedexView()
    {
        InitializeComponent();
        _isInitialized = true;
        UpdateEmptyState();
        UpdatePendingUI();
        UpdateStaticsPendingUI();

        RomEditorService.Instance.PendingChangesChanged += (s, e) =>
        {
            Dispatcher.Invoke(UpdatePendingUI);
        };

        StaticEditorService.Instance.PendingChangesChanged += (s, e) =>
        {
            Dispatcher.Invoke(UpdateStaticsPendingUI);
        };

        LocalizationService.Instance.LanguageChanged += (lang) =>
        {
            Dispatcher.Invoke(() =>
            {
                ReloadCatalogs();
                if (_currentMon != null)
                {
                    LoadPokemonDetails(_currentMon);
                }
                UpdatePendingUI();
                UpdateStaticsPendingUI();
            });
        };

        SetDevMode(DevModeService.IsDevMode);
    }

    public void SetDevMode(bool isDev)
    {
        IsDevMode = isDev;
        ApplyDevModeUI(isDev);
    }

    public void ApplyDevModeUI(bool isDev)
    {
        // Subtab switcher & Statics tab
        if (PokedexSubtabsSwitcher != null)
        {
            PokedexSubtabsSwitcher.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
        }
        if (SubtabPokedexStatics != null)
        {
            SubtabPokedexStatics.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
            if (!isDev && SubtabPokedexStatics.IsChecked == true && SubtabPokedexSpecies != null)
            {
                SubtabPokedexSpecies.IsChecked = true;
            }
        }

        // ROM Editor Bar & Action Buttons
        if (RomEditorBar != null) RomEditorBar.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
        if (BtnSaveRomChanges != null) BtnSaveRomChanges.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
        if (BtnSaveRomChangesInline != null) BtnSaveRomChangesInline.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
        if (BtnDiscardChanges != null && !isDev) BtnDiscardChanges.Visibility = Visibility.Collapsed;
        if (PendingEditsBadge != null && !isDev) PendingEditsBadge.Visibility = Visibility.Collapsed;

        // Abilities Editor Elements
        if (AbilitySearchHint != null) AbilitySearchHint.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
        if (PickerAbility1 != null) { PickerAbility1.IsHitTestVisible = isDev; PickerAbility1.Focusable = isDev; }
        if (PickerAbility2 != null) { PickerAbility2.IsHitTestVisible = isDev; PickerAbility2.Focusable = isDev; }
        if (PickerAbilityHidden != null) { PickerAbilityHidden.IsHitTestVisible = isDev; PickerAbilityHidden.Focusable = isDev; }

        // Learnset Editor Elements
        if (BtnAddMove != null) BtnAddMove.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
        if (BtnSortLearnset != null) BtnSortLearnset.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;

        // Statics Editor Elements
        if (BtnSaveStaticsRom != null) BtnSaveStaticsRom.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;
        if (BtnDiscardStatics != null && !isDev) BtnDiscardStatics.Visibility = Visibility.Collapsed;
        if (PendingStaticsBadge != null && !isDev) PendingStaticsBadge.Visibility = Visibility.Collapsed;

        UpdatePendingUI();
        UpdateStaticsPendingUI();
    }

    public void SetPokedexData(List<RomPokemon>? pokedex, string gameInfo = "", string romPath = "", List<RomStaticPokemon>? statics = null)
    {
        if (!string.IsNullOrEmpty(romPath))
        {
            _activeRomPath = romPath;
        }

        if (statics != null)
        {
            _allStatics = statics;
            StaticEditorService.Instance.Initialize(_allStatics);
            ApplyStaticsFilter();
            UpdateStaticsPendingUI();
        }

        if (pokedex == null || pokedex.Count == 0)
        {
            _allPokemon.Clear();
            _filteredPokemon.Clear();
            _currentMon = null;
            UpdateEmptyState();
            UpdatePendingUI();
            return;
        }

        _allPokemon = pokedex;
        UpdateEmptyState();

        if (!string.IsNullOrEmpty(gameInfo))
        {
            PokedexSubtitleText.Text = LocalizationService.Pick($"{gameInfo} • {pokedex.Count} especies registradas en esta entrega", $"{gameInfo} • {pokedex.Count} species in this game");
        }

        TotalPokemonBadgeText.Text = LocalizationService.Pick($"{pokedex.Count} Pokémon cargados", $"{pokedex.Count} Pokémon loaded");

        ReloadCatalogs();
        ApplyFilter();

        if (_filteredPokemon.Count > 0)
        {
            PokemonListBox.SelectedIndex = 0;
        }

        UpdatePendingUI();
    }

    public void SetActiveRomPath(string romPath)
    {
        _activeRomPath = romPath;
    }

    private void ReloadCatalogs()
    {
        var rawMoves = RomEditorService.Instance.GetMoveCatalog();
        SearchableMoves = rawMoves.Select(m => new SearchPickerItem
        {
            Id = m.Id,
            Name = m.Name,
            DisplayText = m.DisplayText
        }).ToList();

        var rawAbilities = RomEditorService.Instance.GetAbilityCatalog();
        SearchableAbilities = rawAbilities.Select(a => new SearchPickerItem
        {
            Id = a.Id,
            Name = a.Name,
            DisplayText = a.DisplayText
        }).ToList();

        PickerAbility1.ItemsSource = SearchableAbilities;
        PickerAbility2.ItemsSource = SearchableAbilities;
        PickerAbilityHidden.ItemsSource = SearchableAbilities;
    }

    private void UpdateEmptyState()
    {
        bool hasData = _allPokemon.Count > 0 || _allStatics.Count > 0;
        EmptyStateCard.Visibility = hasData ? Visibility.Collapsed : Visibility.Visible;
        if (!hasData)
        {
            MainContentGrid.Visibility = Visibility.Collapsed;
            StaticsContentGrid.Visibility = Visibility.Collapsed;
        }
        else
        {
            if (SubtabPokedexStatics?.IsChecked == true)
            {
                MainContentGrid.Visibility = Visibility.Collapsed;
                StaticsContentGrid.Visibility = Visibility.Visible;
                if (SpeciesHeaderActions != null) SpeciesHeaderActions.Visibility = Visibility.Collapsed;
            }
            else
            {
                MainContentGrid.Visibility = Visibility.Visible;
                StaticsContentGrid.Visibility = Visibility.Collapsed;
                if (SpeciesHeaderActions != null) SpeciesHeaderActions.Visibility = Visibility.Visible;
            }
        }
    }

    private void UpdatePendingUI()
    {
        int count = RomEditorService.Instance.PendingChangesCount;
        bool hasPending = count > 0;

        PendingEditsBadge.Visibility = (IsDevMode && hasPending) ? Visibility.Visible : Visibility.Collapsed;
        BtnDiscardChanges.Visibility = (IsDevMode && hasPending) ? Visibility.Visible : Visibility.Collapsed;
        BtnSaveRomChanges.Visibility = IsDevMode ? Visibility.Visible : Visibility.Collapsed;
        BtnSaveRomChangesInline.Visibility = IsDevMode ? Visibility.Visible : Visibility.Collapsed;

        if (hasPending)
        {
            string fmt = LocalizationService.Instance.GetString("Loc_RomEditPending");
            PixelText.SetText(PendingEditsText, string.Format(fmt, count));

            string saveText = $"💾 Guardar Cambios en la ROM ({count})";
            BtnSaveRomChanges.Content = saveText;
            BtnSaveRomChangesInline.Content = saveText;

            try
            {
                BtnSaveRomChanges.Style = (Style)FindResource("EmeraldButton");
                BtnSaveRomChangesInline.Style = (Style)FindResource("EmeraldButton");
            }
            catch { }

            PixelText.SetText(RomStatusText, LocalizationService.Pick($"⚠️ Tienes {count} Pokémon con cambios pendientes de guardar en la ROM.", $"⚠️ {count} Pokémon have changes waiting to be saved to the ROM."));
            try { RomStatusText.SetResourceReference(TextBlock.ForegroundProperty, "BrushAmber"); } catch { }
        }
        else
        {
            string saveText = LocalizationService.Instance.GetString("Loc_RomEditSaveRom");
            BtnSaveRomChanges.Content = saveText;
            BtnSaveRomChangesInline.Content = saveText;

            try
            {
                BtnSaveRomChanges.Style = (Style)FindResource("ModernButton");
                BtnSaveRomChangesInline.Style = (Style)FindResource("ModernButton");
            }
            catch { }

            PixelText.SetText(RomStatusText, LocalizationService.Pick("Modifica habilidades o movimientos y pulsa Guardar para reconstruir la ROM.", "Change abilities or moves and press Save to rebuild the ROM."));
            try { RomStatusText.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary"); } catch { }
        }

        if (_currentMon != null)
        {
            EditedMonBadge.Visibility = _currentMon.IsEdited ? Visibility.Visible : Visibility.Collapsed;
            BtnDiscardCurrentMon.Visibility = _currentMon.IsEdited ? Visibility.Visible : Visibility.Collapsed;
        }

        PokemonListBox.Items.Refresh();
    }

    private void SearchPokemonTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized) return;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (SearchPokemonTextBox == null || PokemonListBox == null) return;
        string query = SearchPokemonTextBox.Text.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(query))
        {
            _filteredPokemon = _allPokemon.ToList();
        }
        else
        {
            _filteredPokemon = _allPokemon.Where(p =>
                p.Name.ToLowerInvariant().Contains(query) ||
                p.Id.ToString().Contains(query) ||
                p.FormattedId.ToLowerInvariant().Contains(query) ||
                p.Type1.ToLowerInvariant().Contains(query) ||
                p.Type2.ToLowerInvariant().Contains(query) ||
                p.Type1Es.ToLowerInvariant().Contains(query) ||
                p.Type2Es.ToLowerInvariant().Contains(query)
            ).ToList();
        }

        PokemonListBox.ItemsSource = _filteredPokemon;
        if (FilteredCountText != null)
            FilteredCountText.Text = $"{_filteredPokemon.Count} / {_allPokemon.Count}";

        if (_filteredPokemon.Count > 0)
        {
            if (PokemonListBox.SelectedItem == null || !_filteredPokemon.Contains((RomPokemon)PokemonListBox.SelectedItem))
            {
                PokemonListBox.SelectedIndex = 0;
            }
        }
    }

    private void PokemonListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        if (PokemonListBox.SelectedItem is RomPokemon mon)
        {
            LoadPokemonDetails(mon);
        }
    }

    private void LoadPokemonDetails(RomPokemon mon)
    {
        _isLoadingPokemon = true;
        _currentMon = mon;

        try
        {
            MonIdText.Text = mon.FormattedId;
            MonNameText.Text = mon.Name;
            MonBstText.Text = mon.Stats.Bst.ToString();
            MonAbilitiesSummary.Text = mon.AbilitiesDisplay;

            // Icono pixel (mismo marco que en el resto del programa)
            PokeIcon.SetSpecies(MonArtworkImage, mon.Id);

            // Types
            string t1 = !string.IsNullOrEmpty(mon.Type1Es) ? mon.Type1Es : mon.Type1;
            MonType1Badge.Type = t1;

            if (mon.HasType2)
            {
                MonType2Badge.Visibility = Visibility.Visible;
                string t2 = !string.IsNullOrEmpty(mon.Type2Es) ? mon.Type2Es : mon.Type2;
                MonType2Badge.Type = t2;
            }
            else
            {
                MonType2Badge.Visibility = Visibility.Collapsed;
            }

            // Stats
            StatHpVal.Text = mon.Stats.Hp.ToString();
            StatHpBar.Value = mon.Stats.Hp;

            StatAtkVal.Text = mon.Stats.Atk.ToString();
            StatAtkBar.Value = mon.Stats.Atk;

            StatDefVal.Text = mon.Stats.Def.ToString();
            StatDefBar.Value = mon.Stats.Def;

            StatSpaVal.Text = mon.Stats.SpA.ToString();
            StatSpaBar.Value = mon.Stats.SpA;

            StatSpdVal.Text = mon.Stats.SpD.ToString();
            StatSpdBar.Value = mon.Stats.SpD;

            StatSpeVal.Text = mon.Stats.Spe.ToString();
            StatSpeBar.Value = mon.Stats.Spe;

            // Characteristics
            double catchPct = Math.Round((mon.CatchRate / 255.0) * 100, 1);
            MonCatchRateText.Text = $"{mon.CatchRate} ({catchPct}%)";
            MonBaseExpText.Text = $"{mon.BaseExp} exp";
            MonGrowthRateText.Text = mon.GrowthRate;

            if (mon.GenderRatio == 255)
            {
                PixelText.SetText(MonGenderText, LocalizationService.Pick("Sin género", "Genderless"));
            }
            else if (mon.GenderRatio == 254)
            {
                PixelText.SetText(MonGenderText, "100% ♀");
            }
            else if (mon.GenderRatio == 0)
            {
                PixelText.SetText(MonGenderText, "100% ♂");
            }
            else
            {
                // El ratio va de 0 a 254 (proporción de hembras); los valores habituales son 1/8, 1/4, 1/2, 3/4 y 7/8.
                double femalePct = mon.GenderRatio switch
                {
                    31 => 12.5, 63 => 25.0, 127 => 50.0, 191 => 75.0, 225 => 87.5,
                    _ => Math.Round(mon.GenderRatio / 254.0 * 100.0, 1)
                };
                double malePct = 100.0 - femalePct;
                PixelText.SetText(MonGenderText, $"{malePct:0.#}% ♂ / {femalePct:0.#}% ♀");
            }

            // Evolutions
            EvolutionsItemsControl.ItemsSource = mon.Evolutions;

            // Searchable Abilities Pickers
            PickerAbility1.SelectedId = mon.Ability1Id;
            PickerAbility2.SelectedId = mon.Ability2Id;
            PickerAbilityHidden.SelectedId = mon.AbilityHiddenId;

            // Learnset Moves
            LearnsetItemsControl.ItemsSource = null;
            LearnsetItemsControl.ItemsSource = mon.Learnset;

            // Status badges
            EditedMonBadge.Visibility = mon.IsEdited ? Visibility.Visible : Visibility.Collapsed;
            BtnDiscardCurrentMon.Visibility = mon.IsEdited ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _isLoadingPokemon = false;
        }
    }

    private void AbilityPicker_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoadingPokemon || _currentMon == null || !IsDevMode) return;

        int ab1 = PickerAbility1.SelectedId;
        int ab2 = PickerAbility2.SelectedId;
        int abH = PickerAbilityHidden.SelectedId;

        if (_currentMon.Ability1Id != ab1 || _currentMon.Ability2Id != ab2 || _currentMon.AbilityHiddenId != abH)
        {
            RomEditorService.Instance.StagePokemonAbilities(_currentMon, ab1, ab2, abH);
            MonAbilitiesSummary.Text = _currentMon.AbilitiesDisplay;
            EditedMonBadge.Visibility = Visibility.Visible;
            BtnDiscardCurrentMon.Visibility = Visibility.Visible;
            UpdatePendingUI();
        }
    }

    private void MovePicker_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoadingPokemon || _currentMon == null || !IsDevMode) return;
        if (sender is SearchPickerButton picker && picker.DataContext is RomLearnsetMove move)
        {
            int newMoveId = picker.SelectedId;
            // Because of TwoWay binding, move.MoveId might already be updated,
            // but we still need to update the Name and stage the changes!
            move.MoveId = newMoveId; 
            move.MoveName = RomAnalysisService.GetLocalizedMove(newMoveId);
            
            var uiLearnset = LearnsetItemsControl.ItemsSource as List<RomLearnsetMove> ?? _currentMon.Learnset;
            RomEditorService.Instance.StagePokemonLearnset(_currentMon, uiLearnset);
            EditedMonBadge.Visibility = Visibility.Visible;
            BtnDiscardCurrentMon.Visibility = Visibility.Visible;
            UpdatePendingUI();
        }
    }

    private void MoveLevel_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isLoadingPokemon || _currentMon == null || !IsDevMode) return;
        if (sender is TextBox tb && tb.DataContext is RomLearnsetMove move)
        {
            if (int.TryParse(tb.Text, out int lvl))
            {
                int clamped = Math.Clamp(lvl, 0, 100);
                // Due to TwoWay binding, move.Level is already updated
                move.Level = clamped;
                tb.Text = clamped.ToString();
                
                var uiLearnset = LearnsetItemsControl.ItemsSource as List<RomLearnsetMove> ?? _currentMon.Learnset;
            RomEditorService.Instance.StagePokemonLearnset(_currentMon, uiLearnset);
                EditedMonBadge.Visibility = Visibility.Visible;
                BtnDiscardCurrentMon.Visibility = Visibility.Visible;
                UpdatePendingUI();
            }
        }
    }

    private void BtnAddMove_Click(object sender, RoutedEventArgs e)
    {
        if (_currentMon == null || !IsDevMode) return;

        int nextLvl = _currentMon.Learnset.Count > 0 ? _currentMon.Learnset.Max(m => m.Level) : 1;
        var newMove = new RomLearnsetMove
        {
            Level = nextLvl,
            MoveId = 1,
            MoveName = RomAnalysisService.GetLocalizedMove(1)
        };

        _currentMon.Learnset.Add(newMove);
        LearnsetItemsControl.ItemsSource = null;
        LearnsetItemsControl.ItemsSource = _currentMon.Learnset;

        RomEditorService.Instance.StagePokemonLearnset(_currentMon, LearnsetItemsControl.ItemsSource as List<RomLearnsetMove> ?? _currentMon.Learnset);
        EditedMonBadge.Visibility = Visibility.Visible;
        BtnDiscardCurrentMon.Visibility = Visibility.Visible;
        UpdatePendingUI();
    }

    private void BtnDeleteMove_Click(object sender, RoutedEventArgs e)
    {
        if (_currentMon == null || !IsDevMode) return;
        if (sender is Button b && b.Tag is RomLearnsetMove move)
        {
            _currentMon.Learnset.Remove(move);
            LearnsetItemsControl.ItemsSource = null;
            LearnsetItemsControl.ItemsSource = _currentMon.Learnset;

            var uiLearnset = LearnsetItemsControl.ItemsSource as List<RomLearnsetMove> ?? _currentMon.Learnset;
            RomEditorService.Instance.StagePokemonLearnset(_currentMon, uiLearnset);
            EditedMonBadge.Visibility = Visibility.Visible;
            BtnDiscardCurrentMon.Visibility = Visibility.Visible;
            UpdatePendingUI();
        }
    }

    private void BtnSortLearnset_Click(object sender, RoutedEventArgs e)
    {
        if (_currentMon == null || !IsDevMode) return;

        _currentMon.Learnset = _currentMon.Learnset.OrderBy(m => m.Level).ThenBy(m => m.MoveName).ToList();
        LearnsetItemsControl.ItemsSource = null;
        LearnsetItemsControl.ItemsSource = _currentMon.Learnset;

        RomEditorService.Instance.StagePokemonLearnset(_currentMon, LearnsetItemsControl.ItemsSource as List<RomLearnsetMove> ?? _currentMon.Learnset);
    }

    private void BtnDiscardCurrentMon_Click(object sender, RoutedEventArgs e)
    {
        if (_currentMon == null) return;

        var res = MessageBox.Show(
            $"¿Deseas revertir todos los cambios de {_currentMon.Name} a sus valores originales de la ROM?",
            "Revertir Pokémon",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res == MessageBoxResult.Yes)
        {
            RomEditorService.Instance.DiscardSpeciesChanges(_currentMon);
            LoadPokemonDetails(_currentMon);
            UpdatePendingUI();
        }
    }

    private void BtnDiscardChanges_Click(object sender, RoutedEventArgs e)
    {
        var res = MessageBox.Show(
            "¿Deseas descartar todas las modificaciones pendientes y restaurar los datos originales de la ROM?",
            "Descartar Todos los Cambios",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res == MessageBoxResult.Yes)
        {
            RomEditorService.Instance.DiscardAllChanges(_allPokemon);
            if (_currentMon != null)
            {
                LoadPokemonDetails(_currentMon);
            }
            UpdatePendingUI();
        }
    }

    private async void BtnSaveRomChanges_Click(object sender, RoutedEventArgs e)
    {
        if (SwitchRomService.IsSwitchRomPath(_activeRomPath))
        {
            MessageBox.Show(SwitchRomService.NoDirectEditMessage, "PokeOmniverse", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (RomEditorService.Instance.PendingChangesCount == 0)
        {
            MessageBox.Show(
                "No hay modificaciones pendientes en este momento.\n\nModifica alguna habilidad o movimiento de cualquier especie y pulsa este botón para guardar y reconstruir la ROM.",
                "PokeOmniverse - Guardar ROM",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrEmpty(_activeRomPath) || !File.Exists(_activeRomPath))
        {
            var ofd = new OpenFileDialog
            {
                Title = LocalizationService.Pick("Selecciona el archivo de la ROM para aplicar los cambios y reconstruir", "Select the ROM file to apply the changes and rebuild"),
                Filter = "ROMs Pokémon (*.nds;*.3ds;*.gba;*.gbc;*.gb;*.nsp;*.xci)|*.nds;*.3ds;*.gba;*.gbc;*.gb;*.nsp;*.xci|Todos los archivos (*.*)|*.*"
            };
            if (ofd.ShowDialog() == true)
            {
                _activeRomPath = ofd.FileName;
            }
            else
            {
                return;
            }
        }

        string fmt = LocalizationService.Instance.GetString("Loc_RomEditConfirmDesc");
        string msg = string.Format(fmt, Path.GetFileName(_activeRomPath));

        var confirm = MessageBox.Show(
            msg,
            LocalizationService.Instance.GetString("Loc_RomEditConfirmTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        SavingOverlay.Visibility = Visibility.Visible;
        SavingOverlayStatus.Text = LocalizationService.Pick("Iniciando proceso...", "Starting...");

        var progress = new Progress<(string status, double percent)>(p =>
        {
            SavingOverlayStatus.Text = p.status;
        });

        try
        {
            var result = await RomEditorService.Instance.SaveRomChangesAsync(_activeRomPath, progress);

            SavingOverlay.Visibility = Visibility.Collapsed;

            if (result.Success)
            {
                MessageBox.Show(
                    result.Message,
                    "PokeOmniverse",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                UpdatePendingUI();

                // Notify parent that ROM was modified to reload analysis
                RomModified?.Invoke(this, _activeRomPath);
            }
            else
            {
                MessageBox.Show(
                    result.Message,
                    "Error al Guardar ROM",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            SavingOverlay.Visibility = Visibility.Collapsed;
            MessageBox.Show(
                $"Error durante el proceso: {ex.Message}",
                "Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    #region Static Encounters & Starters

    private void SubtabPokedexSpecies_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;
        if (MainContentGrid != null) MainContentGrid.Visibility = Visibility.Visible;
        if (StaticsContentGrid != null) StaticsContentGrid.Visibility = Visibility.Collapsed;
        if (SpeciesHeaderActions != null) SpeciesHeaderActions.Visibility = Visibility.Visible;
    }

    private void SubtabPokedexStatics_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;
        if (MainContentGrid != null) MainContentGrid.Visibility = Visibility.Collapsed;
        if (StaticsContentGrid != null) StaticsContentGrid.Visibility = Visibility.Visible;
        if (SpeciesHeaderActions != null) SpeciesHeaderActions.Visibility = Visibility.Collapsed;
        ApplyStaticsFilter();
        UpdateStaticsPendingUI();
    }

    private void StaticCatFilter_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb)
        {
            _selectedStaticCategory = rb.Name switch
            {
                "StaticCatStarters" => "Inicial",
                "StaticCatLegends" => "Legendario",
                "StaticCatGifts" => "Regalo",
                "StaticCatFossils" => "Fosil",
                "StaticCatTrades" => "Intercambio",
                "StaticCatOthers" => "Otro",
                _ => "Todos"
            };
            ApplyStaticsFilter();
        }
    }

    private void SearchStaticsTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyStaticsFilter();
    }

    private void ApplyStaticsFilter()
    {
        if (_allStatics == null) return;
        string query = SearchStaticsTextBox?.Text.Trim().ToLowerInvariant() ?? string.Empty;

        _filteredStatics = _allStatics.Where(s =>
        {
            if (_selectedStaticCategory != "Todos")
            {
                if (_selectedStaticCategory == "Inicial" && !s.Category.Contains("Inic", StringComparison.OrdinalIgnoreCase)) return false;
                if (_selectedStaticCategory == "Legendario" && !s.Category.Contains("Leg", StringComparison.OrdinalIgnoreCase)) return false;
                if (_selectedStaticCategory == "Regalo" && !s.Category.Contains("Regal", StringComparison.OrdinalIgnoreCase)) return false;
                if (_selectedStaticCategory == "Fosil" && !s.Category.StartsWith("F", StringComparison.OrdinalIgnoreCase)) return false;
                if (_selectedStaticCategory == "Intercambio" && !s.Category.Contains("Interc", StringComparison.OrdinalIgnoreCase)) return false;
                if (_selectedStaticCategory == "Otro" && (s.Category.Contains("Inic", StringComparison.OrdinalIgnoreCase) || s.Category.Contains("Leg", StringComparison.OrdinalIgnoreCase) || s.Category.Contains("Regal", StringComparison.OrdinalIgnoreCase) || s.Category.StartsWith("F", StringComparison.OrdinalIgnoreCase) || s.Category.Contains("Interc", StringComparison.OrdinalIgnoreCase))) return false;
            }

            if (!string.IsNullOrEmpty(query))
            {
                bool matchCurrent = s.CurrentSpeciesName.ToLowerInvariant().Contains(query) || s.CurrentSpeciesId.ToString().Contains(query);
                bool matchOriginal = s.OriginalSpeciesName.ToLowerInvariant().Contains(query) || s.OriginalSpeciesId.ToString().Contains(query);
                bool matchLocation = s.Location.ToLowerInvariant().Contains(query);
                if (!matchCurrent && !matchOriginal && !matchLocation) return false;
            }

            return true;
        }).ToList();

        if (StaticsItemsControl != null)
        {
            StaticsItemsControl.ItemsSource = null;
            StaticsItemsControl.ItemsSource = _filteredStatics;
        }

        if (StaticsCountBadgeText != null)
        {
            StaticsCountBadgeText.Text = $"{_filteredStatics.Count} / {_allStatics.Count} {LocalizationService.Pick("estáticos", "statics")}";
        }
    }

    private void UpdateStaticsPendingUI()
    {
        int count = StaticEditorService.Instance.PendingChangesCount;
        bool hasPending = count > 0;

        if (PendingStaticsBadge != null)
            PendingStaticsBadge.Visibility = (IsDevMode && hasPending) ? Visibility.Visible : Visibility.Collapsed;
        if (BtnDiscardStatics != null)
            BtnDiscardStatics.Visibility = (IsDevMode && hasPending) ? Visibility.Visible : Visibility.Collapsed;
        if (BtnSaveStaticsRom != null)
            BtnSaveStaticsRom.Visibility = IsDevMode ? Visibility.Visible : Visibility.Collapsed;

        if (PendingStaticsBadge != null)
            PendingStaticsBadge.Visibility = hasPending ? Visibility.Visible : Visibility.Collapsed;
        if (PendingStaticsBadgeText != null)
            PixelText.SetText(PendingStaticsBadgeText, LocalizationService.Pick($"⚠️ {count} cambio{(count > 1 ? "s" : "")} pendiente{(count > 1 ? "s" : "")}", $"⚠️ {count} pending change{(count > 1 ? "s" : "")}"));
        if (BtnDiscardStatics != null)
            BtnDiscardStatics.Visibility = hasPending ? Visibility.Visible : Visibility.Collapsed;

        if (BtnSaveStaticsRom != null)
        {
            BtnSaveStaticsRom.Content = hasPending ? $"💾 Guardar Estáticos en ROM ({count})" : "💾 Guardar Estáticos en ROM";
        }
    }

    private void ChangeStaticPokemon_Click(object sender, RoutedEventArgs e)
    {
        if (!IsDevMode) return;
        if (sender is Button btn && btn.Tag is RomStaticPokemon item)
        {
            var speciesList = (_allPokemon != null && _allPokemon.Count > 0)
                ? _allPokemon
                : Enumerable.Range(1, 721).Select(id => new RomPokemon
                {
                    Id = id,
                    Name = RomAnalysisService.GetLocalizedSpecies(id, $"Pokémon #{id}"),
                    Type1 = "Normal"
                }).ToList();

            var dialog = new SelectPokemonDialog(speciesList, item.CurrentSpeciesId)
            {
                Owner = Window.GetWindow(this)
            };

            if (dialog.ShowDialog() == true && dialog.SelectedSpecies != null)
            {
                StaticEditorService.Instance.StageStatic(item, dialog.SelectedSpecies.Id);
                ApplyStaticsFilter();
                UpdateStaticsPendingUI();
            }
        }
    }

    private void ResetStaticToVanilla_Click(object sender, RoutedEventArgs e)
    {
        if (!IsDevMode) return;
        if (sender is Button btn && btn.Tag is RomStaticPokemon item)
        {
            if (item.OriginalSpeciesId > 0)
            {
                StaticEditorService.Instance.StageStatic(item, item.OriginalSpeciesId, item.OriginalLevel > 0 ? item.OriginalLevel : -1);
                ApplyStaticsFilter();
                UpdateStaticsPendingUI();
            }
        }
    }

    private void BtnDiscardStatics_Click(object sender, RoutedEventArgs e)
    {
        var res = MessageBox.Show(
            "¿Deseas descartar todas las modificaciones no guardadas de los Pokémon estáticos?",
            "Descartar Cambios",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res == MessageBoxResult.Yes)
        {
            StaticEditorService.Instance.DiscardAll();
            ApplyStaticsFilter();
            UpdateStaticsPendingUI();
        }
    }

    private async void BtnSaveStaticsRom_Click(object sender, RoutedEventArgs e)
    {
        if (SwitchRomService.IsSwitchRomPath(_activeRomPath))
        {
            MessageBox.Show(SwitchRomService.NoDirectEditMessage, "PokeOmniverse", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!StaticEditorService.Instance.HasPendingChanges)
        {
            MessageBox.Show("No hay cambios pendientes de Pokémon estáticos para guardar.", "Información", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrEmpty(_activeRomPath) || !File.Exists(_activeRomPath))
        {
            MessageBox.Show("No se encontró la ruta del archivo ROM activo.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var confirm = MessageBox.Show(
            $"Se guardarán {StaticEditorService.Instance.PendingChangesCount} modificaciones de Pokémon estáticos/iniciales directamente en la ROM:\n\n{Path.GetFileName(_activeRomPath)}\n\n¿Deseas continuar?",
            "Guardar Estáticos en ROM",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        SavingOverlay.Visibility = Visibility.Visible;
        SavingOverlayTitle.Text = LocalizationService.Pick("Guardando Pokémon Estáticos...", "Saving static Pokémon...");
        SavingOverlayStatus.Text = LocalizationService.Pick("Reconstruyendo ROM con motor PokeRandoZX...", "Rebuilding ROM with the PokeRandoZX engine...");

        var progress = new Progress<(string status, double percent)>(p =>
        {
            SavingOverlayStatus.Text = p.status;
        });

        try
        {
            var (success, message, startersUpdated, staticsUpdated) = await StaticEditorService.Instance.SaveToRomAsync(_activeRomPath, progress);

            SavingOverlay.Visibility = Visibility.Collapsed;

            if (success)
            {
                MessageBox.Show(
                    $"¡Guardado exitoso!\n\n{message}\n\n• Iniciales modificados: {startersUpdated}\n• Estáticos modificados: {staticsUpdated}",
                    "PokeOmniverse",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                UpdateStaticsPendingUI();
                RomModified?.Invoke(this, _activeRomPath);
            }
            else
            {
                MessageBox.Show(message, "Error al Guardar ROM", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            SavingOverlay.Visibility = Visibility.Collapsed;
            MessageBox.Show($"Error durante el proceso: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    #endregion
}

