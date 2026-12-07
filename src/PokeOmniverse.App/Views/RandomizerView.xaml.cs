using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

public partial class RandomizerView : UserControl
{
    public event EventHandler<DetectedRom>? RomLoaded;
    private bool _isInitialized = false;
    private DetectedRom? _activeRom;
    private bool _isRaceMode = false;

    public RandomizerView()
    {
        InitializeComponent();
        HookAvailabilityEvents();
        InitializeSpeciesDropdowns();
        _isInitialized = true;
        InitializeDefaultState();

        LocalizationService.Instance.LanguageChanged += (lang) =>
        {
            InitializeSpeciesDropdowns();
            UpdateActiveRomNotice();
            UpdatePresetComboLanguage();
        };
    }

    private void InitializeSpeciesDropdowns()
    {
        try
        {
            var speciesNames = LocalizationService.Instance.CurrentLanguage == AppLanguage.English
                ? PKHeX.Core.GameInfo.GetStrings("en").Species
                : PKHeX.Core.GameInfo.GetStrings("es").Species;

            int sel1 = Starter1Combo?.SelectedIndex >= 0 ? Starter1Combo.SelectedIndex : 0;
            int sel2 = Starter2Combo?.SelectedIndex >= 0 ? Starter2Combo.SelectedIndex : 3;
            int sel3 = Starter3Combo?.SelectedIndex >= 0 ? Starter3Combo.SelectedIndex : 6;

            var items = new List<string>();
            int count = Math.Min(speciesNames.Count, IsSwitchRom(_activeRom) ? 899 : 808); // Switch: hasta Calyrex
            for (int i = 1; i < count; i++)
            {
                items.Add($"#{i:D3} - {speciesNames[i]}");
            }

            if (Starter1Combo != null)
            {
                Starter1Combo.ItemsSource = items.ToList();
                Starter1Combo.SelectedIndex = Math.Clamp(sel1, 0, items.Count - 1);
            }
            if (Starter2Combo != null)
            {
                Starter2Combo.ItemsSource = items.ToList();
                Starter2Combo.SelectedIndex = Math.Clamp(sel2, 0, items.Count - 1);
            }
            if (Starter3Combo != null)
            {
                Starter3Combo.ItemsSource = items.ToList();
                Starter3Combo.SelectedIndex = Math.Clamp(sel3, 0, items.Count - 1);
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Warning("RANDOMIZER", $"Error initializing species dropdowns: {ex.Message}");
        }
    }

    private void InitializeDefaultState()
    {
        if (string.IsNullOrWhiteSpace(SeedInput.Text))
        {
            SeedInput.Text = Random.Shared.Next(100000, 999999).ToString();
        }

        UpdateTabPanels(PanelTabTraits);
        UpdateStarterCombosEnabled();
        UpdateMovesetsControlsEnabled();
        LoadPresetsIntoCombo();
        UpdateOptionAvailability();
    }

    public void SetActiveRom(DetectedRom? rom)
    {
        bool wasSwitch = IsSwitchRom(_activeRom);
        _activeRom = rom;
        if (wasSwitch != IsSwitchRom(rom)) InitializeSpeciesDropdowns(); // Switch llega hasta la especie 898
        UpdateActiveRomNotice();
    }

    private static bool IsSwitchRom(DetectedRom? rom)
        => rom != null && rom.IsValid && rom.Platform?.StartsWith("Switch", StringComparison.OrdinalIgnoreCase) == true;

    private void UpdateActiveRomNotice()
    {
        var loc = LocalizationService.Instance;
        bool isSwitch = IsSwitchRom(_activeRom);
        if (_activeRom != null && _activeRom.IsValid)
        {
            string targetText = loc.GetString("Loc_RandRomNoticePrefix");
            ActiveRomNotice.Text = isSwitch
                ? $"{targetText} {_activeRom.GameTitle} (Nintendo Switch) — Mod LayeredFS para Ryujinx y Atmosphère"
                : $"{targetText} {_activeRom.GameTitle} ({_activeRom.Platform}, {_activeRom.FileSizeMb:F1} MB) — {System.IO.Path.GetFileName(_activeRom.FilePath)}";
        }
        else
        {
            ActiveRomNotice.Text = loc.GetString("Loc_RandNoRomNotice");
        }

        // Switch usa las mismas pestañas que el resto; solo cambia la salida (un mod) y
        // se apagan las opciones que no existen en la 8.ª generación.
        if (SwitchNoticeBanner != null) SwitchNoticeBanner.Visibility = isSwitch ? Visibility.Visible : Visibility.Collapsed;
        if (BtnOpenPkNx != null) BtnOpenPkNx.Visibility = isSwitch ? Visibility.Visible : Visibility.Collapsed;
        if (BtnExecuteRandomize != null) BtnExecuteRandomize.Content = isSwitch ? "🎮 Generar Mod LayeredFS" : loc.GetString("Loc_BtnExecuteRandomize");
        UpdateOptionAvailability();

        if (isSwitch && SwitchTxtTargetDir != null && string.IsNullOrWhiteSpace(SwitchTxtTargetDir.Text))
            SwitchTxtTargetDir.Text = DefaultSwitchModDir(_activeRom!);
        if (isSwitch && TxtSwitchBannerDetail != null)
            TxtSwitchBannerDetail.Text = SwitchBridgeService.IsSupported(_activeRom!.GameCode)
                ? "Mismas opciones que el resto de juegos. Las que salen en gris no existen en la 8.ª generación. Objetos del suelo: Poké Balls y destellos; las MT de suelo, regalos de líderes y tiendas cambian por otras MT al azar."
                : "Este juego de Switch todavía no se puede randomizar (de momento solo Espada y Escudo).";
    }

    private static string DefaultSwitchModDir(DetectedRom rom)
        => SwitchRandomizerService.GetRyujinxModDirectory(rom.GameCode)
           ?? Path.Combine(Path.GetDirectoryName(rom.FilePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "PokeOmniverse_Mod");

    private const string SwitchOffTip = "No existe en Espada/Escudo: esta opción no se aplica en los juegos de Switch.";
    private const string SwitchTmTip = "En Espada/Escudo, qué movimiento enseña cada MT y DT está dentro del ejecutable del juego, no en sus archivos de datos, y el mod LayeredFS solo puede cambiar los datos. Lo que sí se puede aleatorizar es la compatibilidad (quién aprende cada MT/DT).";
    private const string SwitchTutorTip = "En Espada/Escudo, los movimientos de los tutores también están dentro del ejecutable del juego, así que el mod no puede cambiarlos. La compatibilidad sí se puede aleatorizar.";
    private const string SwitchHmTip = "Espada y Escudo no tienen MO: las sustituyó el Pokémon Rider y ya no hay movimientos de campo.";

    /// <summary>Por qué una opción está apagada en Switch (las MT, tutores y MO tienen su propio motivo).</summary>
    private string SwitchTipFor(Control c)
    {
        if (c == ChkFullHMCompat) return SwitchHmTip;
        if (c == RadioTmsRandom || c == ChkKeepFieldMoveTMs || c == ChkTmLevelUpMoveSanity || c == ChkTmsForceGoodDamaging
            || c == SliderTmsGoodDamaging || c == ChkBlockBrokenTMMoves) return SwitchTmTip;
        if (c == RadioTutorsRandom || c == ChkKeepFieldMoveTutors || c == ChkTutorLevelUpMoveSanity || c == ChkTutorsForceGoodDamaging
            || c == SliderTutorsGoodDamaging || c == ChkBlockBrokenTutorMoves) return SwitchTutorTip;
        return SwitchOffTip;
    }

    /// <summary>Opciones que no tienen equivalente en Espada/Escudo y, si es un botón de opción, a cuál se vuelve.</summary>
    private (Control Control, ToggleButton? Fallback)[] SwitchUnsupportedControls() => new (Control, ToggleButton?)[]
    {
        (ChkBaseStatsFollowMegas, null), (ChkAssignEvoStatsRandomly, null), (ChkUpdateBaseStats, null), (CmbUpdateBaseStatsGen, null),
        (ChkTypesFollowMegas, null), (ChkWeighDuplicateAbilities, null), (ChkAbilitiesFollowMegas, null), (ChkEvosAllowAltFormes, null),
        (ChkStarterAllowAltFormes, null), (ChkLimitMainGameLegendaries, null), (ChkStaticAllowAltFormes, null), (ChkSwapStaticMegas, null),
        (ChkCorrectStaticMusic, null), (ChkTradesNicknames, null), (ChkTradesOTs, null),
        (ChkUpdateMoves, null), (CmbUpdateMovesGen, null), (ChkMovesetsBanHMs, null), (ChkEvolutionMovesForAll, null),
        (ChkDoubleBattleMode, null), (ChkWeightTypesByPokemon, null), (ChkTrainerAllowAltFormes, null), (ChkSwapTrainerMegas, null),
        (ChkRandomizeTrainerNames, null),
        (ChkRandomizeTrainerClassNames, null), (ChkPokemonLeagueUnique, null), (CmbE4UniqueNumber, null),
        (RadioTotemRandom, RadioTotemUnchanged), (RadioTotemSimilarStrength, RadioTotemUnchanged),
        (RadioAllyRandom, RadioAllyUnchanged), (RadioAllySimilarStrength, RadioAllyUnchanged),
        (RadioAuraRandom, RadioAuraUnchanged), (RadioAuraSameStrength, RadioAuraUnchanged),
        (ChkRandomizeTotemHeldItems, null), (ChkTotemAllowAltFormes, null), (ChkTotemLevelsModified, null), (SliderTotemLevelModifier, null),
        (ChkUseTimeBasedEncounters, null), (ChkBalanceShakingGrass, null), (ChkWildAllowAltFormes, null),
        (RadioTmsRandom, RadioTmsUnchanged), (ChkKeepFieldMoveTMs, null), (ChkTmLevelUpMoveSanity, null), (ChkTmsForceGoodDamaging, null),
        (SliderTmsGoodDamaging, null), (ChkBlockBrokenTMMoves, null), (ChkFullHMCompat, null),
        (RadioTutorsRandom, RadioTutorsUnchanged), (ChkKeepFieldMoveTutors, null), (ChkTutorLevelUpMoveSanity, null),
        (ChkTutorsForceGoodDamaging, null), (SliderTutorsGoodDamaging, null), (ChkBlockBrokenTutorMoves, null),
        (RadioPickupRandom, RadioPickupUnchanged), (ChkBanBadPickupItems, null), (ChkBalanceShopPrices, null),
    };

    private void OpenPkNx_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        bool launched = SwitchRandomizerService.LaunchPkNx();
        if (!launched)
        {
            System.Windows.MessageBox.Show("No se encontró pkNX.exe en 'ROM_Tools/pkNX/net10.0-windows/'.", "pkNX", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
    }

    private void SwitchBrowseDir_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Seleccionar carpeta donde exportar el mod LayeredFS",
            InitialDirectory = Directory.Exists(SwitchTxtTargetDir.Text) ? SwitchTxtTargetDir.Text : Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };
        if (dlg.ShowDialog() == true)
        {
            SwitchTxtTargetDir.Text = Path.Combine(dlg.FolderName, "PokeOmniverse_Mod");
        }
    }

    private void LoadPresetsIntoCombo(string? selectPresetId = null)
    {
        var presets = PresetService.Instance.GetPresets();
        PresetCombo.ItemsSource = null; // fuerza a repintar los nombres traducidos
        PresetCombo.ItemsSource = presets;
        if (presets.Count > 0)
        {
            int idx = 0;
            if (!string.IsNullOrEmpty(selectPresetId))
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    if (presets[i].Id.Equals(selectPresetId, StringComparison.OrdinalIgnoreCase))
                    {
                        idx = i;
                        break;
                    }
                }
            }
            PresetCombo.SelectedIndex = idx;
        }
    }

    private void UpdatePresetComboLanguage()
    {
        string? curId = (PresetCombo?.SelectedItem as RandomizerPreset)?.Id;
        // Solo cambia el idioma de los nombres: no se vuelve a aplicar el preset
        // (eso borraria lo que el usuario haya tocado a mano).
        bool wasInit = _isInitialized;
        _isInitialized = false;
        try { LoadPresetsIntoCombo(curId); }
        finally { _isInitialized = wasInit; }
    }

    #region Tab Navigation

    private void TabNav_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;

        if (sender == TabBtnTraits) UpdateTabPanels(PanelTabTraits);
        else if (sender == TabBtnStarters) UpdateTabPanels(PanelTabStarters);
        else if (sender == TabBtnMoves) UpdateTabPanels(PanelTabMoves);
        else if (sender == TabBtnTrainers) UpdateTabPanels(PanelTabTrainers);
        else if (sender == TabBtnWild) UpdateTabPanels(PanelTabWild);
        else if (sender == TabBtnTms) UpdateTabPanels(PanelTabTms);
        else if (sender == TabBtnItems) UpdateTabPanels(PanelTabItems);
    }

    private void UpdateTabPanels(StackPanel activePanel)
    {
        if (PanelTabTraits == null) return;

        PanelTabTraits.Visibility = (activePanel == PanelTabTraits) ? Visibility.Visible : Visibility.Collapsed;
        PanelTabStarters.Visibility = (activePanel == PanelTabStarters) ? Visibility.Visible : Visibility.Collapsed;
        PanelTabMoves.Visibility = (activePanel == PanelTabMoves) ? Visibility.Visible : Visibility.Collapsed;
        PanelTabTrainers.Visibility = (activePanel == PanelTabTrainers) ? Visibility.Visible : Visibility.Collapsed;
        PanelTabWild.Visibility = (activePanel == PanelTabWild) ? Visibility.Visible : Visibility.Collapsed;
        PanelTabTms.Visibility = (activePanel == PanelTabTms) ? Visibility.Visible : Visibility.Collapsed;
        PanelTabItems.Visibility = (activePanel == PanelTabItems) ? Visibility.Visible : Visibility.Collapsed;
    }

    #endregion

    #region Starter Event Handlers

    private void RadioStarters_Checked(object sender, RoutedEventArgs e)
    {
        UpdateStarterCombosEnabled();
    }

    private void UpdateStarterCombosEnabled()
    {
        if (Starter1Combo == null || Starter2Combo == null || Starter3Combo == null) return;

        bool isCustom = RadioStartersCustom?.IsChecked == true;
        Starter1Combo.IsEnabled = isCustom;
        Starter2Combo.IsEnabled = isCustom;
        Starter3Combo.IsEnabled = isCustom;
    }

    #endregion

    #region Slider ValueChanged Handlers

    private void SliderStaticLevelModifier_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtStaticLevelVal != null)
            TxtStaticLevelVal.Text = $"{(int)e.NewValue}%";
    }

    private void SliderGuaranteedMoves_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtGuaranteedMovesVal != null)
            TxtGuaranteedMovesVal.Text = $"{(int)e.NewValue}";
    }

    private void SliderMovesetsGoodDamaging_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtMovesetsGoodDamagingVal != null)
            TxtMovesetsGoodDamagingVal.Text = $"{(int)e.NewValue}%";
    }

    private void SliderMovesetsStabPercent_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtMovesetsStabVal != null)
            TxtMovesetsStabVal.Text = $"{(int)e.NewValue}%";
    }

    private void RadioMovesets_Changed(object sender, RoutedEventArgs e)
    {
        UpdateMovesetsControlsEnabled();
    }

    private void UpdateMovesetsControlsEnabled()
    {
        if (PanelMovesetsStabProbability == null) return;
        // El % de STAB solo lo usa "Escalado lógico" (y en Switch también "Preferir mismo tipo").
        bool isRandom = (RadioMovesetsLogicalScaled?.IsChecked == true)
                     || (IsSwitchRom(_activeRom) && RadioMovesetsPreferSTAB?.IsChecked == true);
        PanelMovesetsStabProbability.IsEnabled = isRandom;
        PanelMovesetsStabProbability.Opacity = isRandom ? 1.0 : 0.45;
    }

    private void SliderForceFullyEvolved_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtForceFullyEvolvedVal != null)
            TxtForceFullyEvolvedVal.Text = $"{(int)e.NewValue}";
    }

    private void SliderTrainerLevelModifier_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtTrainerLevelVal != null)
            TxtTrainerLevelVal.Text = $"{(int)e.NewValue}%";
    }

    private void SliderTotemLevelModifier_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtTotemLevelVal != null)
            TxtTotemLevelVal.Text = $"{(int)e.NewValue}%";
    }

    private void SliderCatchRate_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtCatchRateVal != null)
            TxtCatchRateVal.Text = $"{(int)e.NewValue}";
    }

    private void SliderWildLevelsModifier_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtWildLevelVal != null)
            TxtWildLevelVal.Text = $"{(int)e.NewValue}%";
    }

    private void SliderTmsGoodDamaging_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtTmsGoodDamagingVal != null)
            TxtTmsGoodDamagingVal.Text = $"{(int)e.NewValue}%";
    }

    private void SliderTutorsGoodDamaging_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtTutorsGoodDamagingVal != null)
            TxtTutorsGoodDamagingVal.Text = $"{(int)e.NewValue}%";
    }

    #endregion

    #region Preset Handling

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;

        if (PresetCombo.SelectedItem is RandomizerPreset preset)
        {
            if (preset.Id == "preset_baseline") ApplyBaselinePreset();
            else if (preset.Id == "preset_dualocke") ApplyDualockePreset();
            else if (preset.Id == "preset_chaos") ApplyChaosPreset();
            else if (preset.Id == "preset_themed") ApplyThemedGymsPreset();
            else if (preset.Id == "preset_race") ApplyRaceModePreset();
            else if (preset.Properties != null && preset.Properties.Count > 0)
            {
                ApplyPropertiesToUi(preset.Properties);
            }
        }
        UpdateOptionAvailability(); // un preajuste puede marcar opciones que este juego no tiene
    }

    private void BtnSaveNewPreset_Click(object sender, RoutedEventArgs e)
    {
        var loc = LocalizationService.Instance;
        string? name = PromptDialog.Show(Window.GetWindow(this), "Nuevo Preset", loc.GetString("Loc_PresetNamePrompt"), "Mi Preset");
        if (!string.IsNullOrWhiteSpace(name))
        {
            var props = CollectPropertiesFromUi();
            var newPreset = PresetService.Instance.CreatePreset(name, props);
            LoadPresetsIntoCombo(newPreset.Id);
            MessageBox.Show(loc.GetString("Loc_PresetSaved"), "Preset", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnUpdatePreset_Click(object sender, RoutedEventArgs e)
    {
        if (PresetCombo.SelectedItem is RandomizerPreset preset)
        {
            var loc = LocalizationService.Instance;
            var props = CollectPropertiesFromUi();
            PresetService.Instance.UpdatePreset(preset.Id, props);
            MessageBox.Show(loc.GetString("Loc_PresetUpdated"), "Preset", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnDeletePreset_Click(object sender, RoutedEventArgs e)
    {
        if (PresetCombo.SelectedItem is RandomizerPreset preset)
        {
            var loc = LocalizationService.Instance;
            string msg = string.Format(loc.GetString("Loc_PresetDeleteConfirm"), preset.Name);
            if (MessageBox.Show(msg, "Preset", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                PresetService.Instance.DeletePreset(preset.Id);
                LoadPresetsIntoCombo();
                MessageBox.Show(loc.GetString("Loc_PresetDeleted"), "Preset", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }

    private void ApplyBaselinePreset()
    {
        ClearGateState();
        // Tab 1
        RadioBaseStatsUnchanged.IsChecked = true;
        ChkBaseStatsFollowEvolutions.IsChecked = false;
        ChkBaseStatsFollowMegas.IsChecked = false;
        ChkAssignEvoStatsRandomly.IsChecked = false;
        ChkUpdateBaseStats.IsChecked = false;
        CmbUpdateBaseStatsGen.SelectedIndex = 1; // Gen 7 default
        ChkStandardizeExpCurves.IsChecked = false;

        RadioTypesUnchanged.IsChecked = true;
        ChkTypesFollowMegas.IsChecked = false;
        ChkDualTypeOnly.IsChecked = false;

        RadioAbilitiesUnchanged.IsChecked = true;
        ChkAllowWonderGuard.IsChecked = true;
        ChkAbilitiesFollowEvolutions.IsChecked = false;
        ChkBanTrappingAbilities.IsChecked = false;
        ChkWeighDuplicateAbilities.IsChecked = false;
        ChkAbilitiesFollowMegas.IsChecked = false;
        ChkBanNegativeAbilities.IsChecked = false;
        ChkEnsureTwoAbilities.IsChecked = false;
        ChkBanBadAbilities.IsChecked = false;

        RadioEvosUnchanged.IsChecked = true;
        ChkEvosSimilarStrength.IsChecked = false;
        ChkEvosSameTyping.IsChecked = false;
        ChkEvosMaxThreeStages.IsChecked = false;
        ChkEvosForceChange.IsChecked = false;
        ChkEvosAllowAltFormes.IsChecked = false;
        ChkChangeImpossibleEvos.IsChecked = true;
        ChkMakeEvosEasier.IsChecked = false;
        ChkRemoveTimeBasedEvos.IsChecked = false;

        // Tab 2
        RadioStartersUnchanged.IsChecked = true;
        ChkStartersHeldItems.IsChecked = false;
        ChkBanBadStarterItems.IsChecked = false;
        ChkStarterAllowAltFormes.IsChecked = false;

        RadioStaticUnchanged.IsChecked = true;
        ChkStaticLimit600.IsChecked = false;
        ChkLimitMainGameLegendaries.IsChecked = false;
        ChkStaticAllowAltFormes.IsChecked = false;
        ChkSwapStaticMegas.IsChecked = false;
        ChkCorrectStaticMusic.IsChecked = true;
        ChkStaticLevelModified.IsChecked = false;
        SliderStaticLevelModifier.Value = 0;

        RadioTradesUnchanged.IsChecked = true;
        RadioTradesGivenOnly.IsChecked = false;
        RadioTradesGivenAndReq.IsChecked = false;
        RadioTradesAny.IsChecked = false;
        ChkTradesNicknames.IsChecked = false;
        ChkTradesOTs.IsChecked = false;
        ChkTradesIVs.IsChecked = false;
        ChkTradesItems.IsChecked = false;

        // Tab 3
        ChkRandomizeMovePowers.IsChecked = false;
        ChkRandomizeMoveAccuracies.IsChecked = false;
        ChkRandomizeMovePPs.IsChecked = false;
        ChkRandomizeMoveTypes.IsChecked = false;
        ChkRandomizeMoveCategory.IsChecked = false;
        ChkUpdateMoves.IsChecked = false;
        CmbUpdateMovesGen.SelectedIndex = 1; // Gen 7 default

        RadioMovesetsUnchanged.IsChecked = true;
        SliderMovesetsStabPercent.Value = 40;
        UpdateMovesetsControlsEnabled();
        ChkStartWithGuaranteedMoves.IsChecked = false;
        SliderGuaranteedMoves.Value = 2;
        ChkReorderDamagingMoves.IsChecked = false;
        ChkBlockBrokenMovesetMoves.IsChecked = false;
        ChkMovesetsForceGoodDamaging.IsChecked = false;
        SliderMovesetsGoodDamaging.Value = 0;
        ChkEvolutionMovesForAll.IsChecked = false;
        ChkMovesetsBanZAndMaxMoves.IsChecked = true;
        ChkMovesetsBanHMs.IsChecked = true;

        // Tab 4
        CmbTrainerMode.SelectedIndex = 0;
        ChkDoubleBattleMode.IsChecked = false;
        ChkBetterTrainerMovesets.IsChecked = false;
        ChkAddBossPk.IsChecked = false;
        ChkAddImportantPk.IsChecked = false;
        ChkAddRegularPk.IsChecked = false;
        ChkHeldBoss.IsChecked = false;
        ChkHeldImportant.IsChecked = false;
        ChkHeldRegular.IsChecked = false;
        ChkHeldConsumableOnly.IsChecked = false;
        ChkSensibleItemsOnly.IsChecked = false;
        ChkHeldHighestLevelOnly.IsChecked = false;
        ChkRivalCarriesStarter.IsChecked = true;
        ChkTrainersSimilarStrength.IsChecked = false;
        ChkWeightTypesByPokemon.IsChecked = false;
        ChkTrainersBlockLegendaries.IsChecked = true;
        ChkTrainersBlockEarlyWonderGuard.IsChecked = true;
        ChkTrainerAllowAltFormes.IsChecked = false;
        ChkSwapTrainerMegas.IsChecked = false;
        ChkTrainerRandomShiny.IsChecked = false;
        ChkRandomizeTrainerNames.IsChecked = false;
        ChkRandomizeTrainerClassNames.IsChecked = false;
        ChkTrainersForceFullyEvolved.IsChecked = false;
        SliderForceFullyEvolved.Value = 30;
        ChkTrainersSmartLevelScaling.IsChecked = false;
        ChkTrainersEarlyGameProtection.IsChecked = true;
        ChkNoDynamax.IsChecked = false;
        ChkRemoveDynamaxBand.IsChecked = false;
        ChkRemoveVisibleWild.IsChecked = false;
        ChkTrainersLevelModified.IsChecked = false;
        SliderTrainerLevelModifier.Value = 0;
        ChkPokemonLeagueUnique.IsChecked = false;

        RadioTotemUnchanged.IsChecked = true;
        RadioAllyUnchanged.IsChecked = true;
        RadioAuraUnchanged.IsChecked = true;
        ChkRandomizeTotemHeldItems.IsChecked = false;
        ChkTotemAllowAltFormes.IsChecked = false;
        ChkTotemLevelsModified.IsChecked = false;
        SliderTotemLevelModifier.Value = 0;

        // Tab 5
        RadioWildUnchanged.IsChecked = true;
        RadioWildRestrNone.IsChecked = true;
        ChkWildSmartLevelScaling.IsChecked = false;
        ChkUseTimeBasedEncounters.IsChecked = false;
        ChkBlockWildLegendaries.IsChecked = true;
        ChkUseMinimumCatchRate.IsChecked = false;
        SliderCatchRate.Value = 1;
        ChkRandomizeWildHeldItems.IsChecked = false;
        ChkBanBadWildHeldItems.IsChecked = false;
        ChkBalanceShakingGrass.IsChecked = false;
        ChkWildLevelsModified.IsChecked = false;
        SliderWildLevelsModifier.Value = 0;
        ChkWildAllowAltFormes.IsChecked = false;

        // Tab 6
        RadioTmsUnchanged.IsChecked = true;
        ChkKeepFieldMoveTMs.IsChecked = false;
        ChkTmLevelUpMoveSanity.IsChecked = false;
        ChkTmsForceGoodDamaging.IsChecked = false;
        SliderTmsGoodDamaging.Value = 0;
        ChkBlockBrokenTMMoves.IsChecked = false;
        RadioTmsCompatUnchanged.IsChecked = true;
        ChkFullHMCompat.IsChecked = false;
        ChkTmsCompatFollowEvos.IsChecked = false;

        RadioTutorsUnchanged.IsChecked = true;
        ChkKeepFieldMoveTutors.IsChecked = false;
        ChkTutorLevelUpMoveSanity.IsChecked = false;
        ChkTutorsForceGoodDamaging.IsChecked = false;
        SliderTutorsGoodDamaging.Value = 0;
        ChkBlockBrokenTutorMoves.IsChecked = false;
        RadioTutorsCompatUnchanged.IsChecked = true;
        ChkTutorsCompatFollowEvos.IsChecked = false;

        // Tab 7
        RadioFieldItemsUnchanged.IsChecked = true;
        ChkBanBadFieldItems.IsChecked = false;
        RadioShopItemsUnchanged.IsChecked = true;
        ChkBanOPShopItems.IsChecked = false;
        ChkBanBadShopItems.IsChecked = false;
        ChkBanRegularShopItems.IsChecked = false;
        ChkBalanceShopPrices.IsChecked = false;
        ChkGuaranteeEvoItems.IsChecked = true;
        ChkGuaranteeXItems.IsChecked = false;
        RadioPickupUnchanged.IsChecked = true;
        ChkBanBadPickupItems.IsChecked = false;

        _isRaceMode = false;

        UpdateStarterCombosEnabled();
        StatusMessageText.Text = LocalizationService.Pick("Preset 'Por Defecto (Baseline)' aplicado.", "'Default (Baseline)' preset applied.");
    }

    private void ApplyDualockePreset()
    {
        ApplyBaselinePreset();

        RadioBaseStatsShuffle.IsChecked = true;
        ChkBaseStatsFollowEvolutions.IsChecked = true;
        RadioAbilitiesRandomize.IsChecked = true;
        ChkAllowWonderGuard.IsChecked = false;
        ChkAbilitiesFollowEvolutions.IsChecked = true;
        ChkBanTrappingAbilities.IsChecked = true;
        ChkBanNegativeAbilities.IsChecked = true;

        RadioEvosRandom.IsChecked = true;
        ChkEvosSimilarStrength.IsChecked = true;
        ChkEvosSameTyping.IsChecked = true;
        ChkEvosMaxThreeStages.IsChecked = true;
        ChkChangeImpossibleEvos.IsChecked = true;

        RadioStartersTwoEvos.IsChecked = true;
        ChkStartersHeldItems.IsChecked = true;
        ChkBanBadStarterItems.IsChecked = true;

        RadioStaticSimilarStrength.IsChecked = true;
        CmbTrainerMode.SelectedIndex = 2; // Type Themed (Gyms & E4)
        ChkTrainersSimilarStrength.IsChecked = true;
        ChkTrainersBlockLegendaries.IsChecked = true;
        ChkTrainersBlockEarlyWonderGuard.IsChecked = true;
        ChkBetterTrainerMovesets.IsChecked = true;
        ChkTrainersSmartLevelScaling.IsChecked = true;

        RadioWildRandom.IsChecked = true;
        RadioWildRestrCatchEmAll.IsChecked = true;
        ChkBlockWildLegendaries.IsChecked = true;
        ChkWildSmartLevelScaling.IsChecked = true;
        ChkUseMinimumCatchRate.IsChecked = true;
        SliderCatchRate.Value = 3;

        RadioTmsRandom.IsChecked = true;
        RadioTmsCompatPreferType.IsChecked = true;
        RadioFieldItemsShuffle.IsChecked = true;
        ChkBanBadFieldItems.IsChecked = true;
        RadioShopItemsShuffle.IsChecked = true;
        ChkGuaranteeEvoItems.IsChecked = true;

        StatusMessageText.Text = LocalizationService.Pick("Preset 'Dualocke / Nuzlocke Equilibrado' aplicado.", "'Balanced Dualocke / Nuzlocke' preset applied.");
    }

    private void ApplyChaosPreset()
    {
        ApplyBaselinePreset();

        RadioBaseStatsRandom.IsChecked = true;
        RadioTypesCompletelyRandom.IsChecked = true;
        ChkDualTypeOnly.IsChecked = true;
        RadioAbilitiesRandomize.IsChecked = true;
        ChkAllowWonderGuard.IsChecked = true;
        RadioEvosRandom.IsChecked = true;
        ChkEvosForceChange.IsChecked = true;
        RadioStartersCompletelyRandom.IsChecked = true;
        RadioStaticCompletelyRandom.IsChecked = true;
        RadioTradesGivenAndReq.IsChecked = true;
        ChkRandomizeMovePowers.IsChecked = true;
        RadioMovesetsCompletelyRandom.IsChecked = true;
        CmbTrainerMode.SelectedIndex = 1; // Random
        RadioWildRandom.IsChecked = true;
        RadioTmsRandom.IsChecked = true;
        RadioTmsCompatFull.IsChecked = true;
        RadioFieldItemsRandom.IsChecked = true;
        RadioShopItemsRandom.IsChecked = true;
        RadioPickupRandom.IsChecked = true;

        StatusMessageText.Text = LocalizationService.Pick("Preset 'Caos Total' aplicado.", "'Total Chaos' preset applied.");
    }

    private void ApplyThemedGymsPreset()
    {
        ApplyBaselinePreset();
        CmbTrainerMode.SelectedIndex = 2; // Type-Themed (Gyms & E4)
        ChkWeightTypesByPokemon.IsChecked = true;
        ChkTrainersSimilarStrength.IsChecked = true;
        ChkBetterTrainerMovesets.IsChecked = true;
        ChkTrainersSmartLevelScaling.IsChecked = true;
        ChkWildSmartLevelScaling.IsChecked = true;
        StatusMessageText.Text = LocalizationService.Pick("Preset 'Líderes de Gimnasio Temáticos' aplicado.", "'Themed Gym Leaders' preset applied.");
    }

    private void ApplyRaceModePreset()
    {
        ApplyBaselinePreset();
        _isRaceMode = true;
        ChkMakeLog.IsChecked = false;
        ChkTrainersSmartLevelScaling.IsChecked = true;
        ChkWildSmartLevelScaling.IsChecked = true;
        StatusMessageText.Text = LocalizationService.Pick("Preset 'Modo Carrera (Anti-Cheat)' aplicado.", "'Race Mode (Anti-Cheat)' preset applied.");
    }

    #endregion

    #region Serialization: CollectPropertiesFromUi & ApplyPropertiesToUi

    public Dictionary<string, string> CollectPropertiesFromUi()
    {
        var p = new Dictionary<string, string>();

        // --- Tab 1: Pokemon Traits ---
        if (RadioBaseStatsShuffle.IsChecked == true) p["baseStatisticsMod"] = "SHUFFLE";
        else if (RadioBaseStatsRandom.IsChecked == true) p["baseStatisticsMod"] = "RANDOM";
        else p["baseStatisticsMod"] = "UNCHANGED";

        p["baseStatsFollowEvolutions"] = (ChkBaseStatsFollowEvolutions.IsChecked == true).ToString().ToLowerInvariant();
        p["baseStatsFollowMegaEvolutions"] = (ChkBaseStatsFollowMegas.IsChecked == true).ToString().ToLowerInvariant();
        p["assignEvoStatsRandomly"] = (ChkAssignEvoStatsRandomly.IsChecked == true).ToString().ToLowerInvariant();
        p["updateBaseStats"] = (ChkUpdateBaseStats.IsChecked == true).ToString().ToLowerInvariant();
        p["updateBaseStatsToGeneration"] = (CmbUpdateBaseStatsGen.SelectedIndex >= 0 ? CmbUpdateBaseStatsGen.SelectedIndex + 6 : 7).ToString();

        p["standardizeEXPCurves"] = (ChkStandardizeExpCurves.IsChecked == true).ToString().ToLowerInvariant();
        p["selectedEXPCurve"] = (CmbExpCurve.SelectedItem is ComboBoxItem expItem ? (expItem.Tag?.ToString() ?? expItem.Content?.ToString()) : "Medium Fast") ?? "Medium Fast";
        if (RadioExpStrongLegendariesSlow.IsChecked == true) p["expCurveMod"] = "STRONG_LEGENDARIES";
        else if (RadioExpAllPokemon.IsChecked == true) p["expCurveMod"] = "ALL_POKEMON";
        else p["expCurveMod"] = "LEGENDARIES";

        if (RadioTypesFollowEvolutions.IsChecked == true) p["typesMod"] = "RANDOM_FOLLOW_EVOLUTIONS";
        else if (RadioTypesCompletelyRandom.IsChecked == true) p["typesMod"] = "COMPLETELY_RANDOM";
        else p["typesMod"] = "UNCHANGED";

        p["typesFollowMegaEvolutions"] = (ChkTypesFollowMegas.IsChecked == true).ToString().ToLowerInvariant();
        p["dualTypeOnly"] = (ChkDualTypeOnly.IsChecked == true).ToString().ToLowerInvariant();

        p["abilitiesMod"] = (RadioAbilitiesRandomize.IsChecked == true) ? "RANDOMIZE" : "UNCHANGED";
        p["allowWonderGuard"] = (ChkAllowWonderGuard.IsChecked == true).ToString().ToLowerInvariant();
        p["abilitiesFollowEvolutions"] = (ChkAbilitiesFollowEvolutions.IsChecked == true).ToString().ToLowerInvariant();
        p["banTrappingAbilities"] = (ChkBanTrappingAbilities.IsChecked == true).ToString().ToLowerInvariant();
        p["weighDuplicateAbilitiesTogether"] = (ChkWeighDuplicateAbilities.IsChecked == true).ToString().ToLowerInvariant();
        p["abilitiesFollowMegaEvolutions"] = (ChkAbilitiesFollowMegas.IsChecked == true).ToString().ToLowerInvariant();
        p["banNegativeAbilities"] = (ChkBanNegativeAbilities.IsChecked == true).ToString().ToLowerInvariant();
        p["ensureTwoAbilities"] = (ChkEnsureTwoAbilities.IsChecked == true).ToString().ToLowerInvariant();
        p["banBadAbilities"] = (ChkBanBadAbilities.IsChecked == true).ToString().ToLowerInvariant();

        if (RadioEvosRandom.IsChecked == true) p["evolutionsMod"] = "RANDOM";
        else if (RadioEvosRandomEveryLevel.IsChecked == true) p["evolutionsMod"] = "RANDOM_EVERY_LEVEL";
        else p["evolutionsMod"] = "UNCHANGED";

        p["evosSimilarStrength"] = (ChkEvosSimilarStrength.IsChecked == true).ToString().ToLowerInvariant();
        p["evosSameTyping"] = (ChkEvosSameTyping.IsChecked == true).ToString().ToLowerInvariant();
        p["evosMaxThreeStages"] = (ChkEvosMaxThreeStages.IsChecked == true).ToString().ToLowerInvariant();
        p["evosForceChange"] = (ChkEvosForceChange.IsChecked == true).ToString().ToLowerInvariant();
        p["evosAllowAltFormes"] = (ChkEvosAllowAltFormes.IsChecked == true).ToString().ToLowerInvariant();
        p["changeImpossibleEvolutions"] = (ChkChangeImpossibleEvos.IsChecked == true).ToString().ToLowerInvariant();
        p["makeEvolutionsEasier"] = (ChkMakeEvosEasier.IsChecked == true).ToString().ToLowerInvariant();
        p["removeTimeBasedEvolutions"] = (ChkRemoveTimeBasedEvos.IsChecked == true).ToString().ToLowerInvariant();

        // --- Tab 2: Starters, Statics & Trades ---
        if (RadioStartersCustom.IsChecked == true) p["startersMod"] = "CUSTOM";
        else if (RadioStartersCompletelyRandom.IsChecked == true) p["startersMod"] = "COMPLETELY_RANDOM";
        else if (RadioStartersTwoEvos.IsChecked == true) p["startersMod"] = "RANDOM_WITH_TWO_EVOLUTIONS";
        else p["startersMod"] = "UNCHANGED";

        int s1 = Starter1Combo.SelectedIndex >= 0 ? Starter1Combo.SelectedIndex + 1 : 1;
        int s2 = Starter2Combo.SelectedIndex >= 0 ? Starter2Combo.SelectedIndex + 1 : 4;
        int s3 = Starter3Combo.SelectedIndex >= 0 ? Starter3Combo.SelectedIndex + 1 : 7;
        p["customStarters"] = $"{s1},{s2},{s3}";

        p["randomizeStartersHeldItems"] = (ChkStartersHeldItems.IsChecked == true).ToString().ToLowerInvariant();
        p["banBadRandomStarterHeldItems"] = (ChkBanBadStarterItems.IsChecked == true).ToString().ToLowerInvariant();
        p["allowStarterAltFormes"] = (ChkStarterAllowAltFormes.IsChecked == true).ToString().ToLowerInvariant();

        if (RadioStaticLegendaryMatching.IsChecked == true) p["staticPokemonMod"] = "RANDOM_MATCHING";
        else if (RadioStaticCompletelyRandom.IsChecked == true) p["staticPokemonMod"] = "COMPLETELY_RANDOM";
        else if (RadioStaticSimilarStrength.IsChecked == true) p["staticPokemonMod"] = "SIMILAR_STRENGTH";
        else p["staticPokemonMod"] = "UNCHANGED";

        p["limit600"] = (ChkStaticLimit600.IsChecked == true).ToString().ToLowerInvariant();
        p["limitMainGameLegendaries"] = (ChkLimitMainGameLegendaries.IsChecked == true).ToString().ToLowerInvariant();
        p["allowStaticAltFormes"] = (ChkStaticAllowAltFormes.IsChecked == true).ToString().ToLowerInvariant();
        p["swapStaticMegaEvos"] = (ChkSwapStaticMegas.IsChecked == true).ToString().ToLowerInvariant();
        p["correctStaticMusic"] = (ChkCorrectStaticMusic.IsChecked == true).ToString().ToLowerInvariant();
        p["staticLevelModified"] = (ChkStaticLevelModified.IsChecked == true).ToString().ToLowerInvariant();
        p["staticLevelModifier"] = ((int)SliderStaticLevelModifier.Value).ToString();

        if (RadioTradesGivenOnly.IsChecked == true) p["inGameTradesMod"] = "RANDOMIZE_GIVEN";
        else if (RadioTradesGivenAndReq.IsChecked == true) p["inGameTradesMod"] = "RANDOMIZE_GIVEN_AND_REQUESTED";
        else if (RadioTradesAny.IsChecked == true) p["inGameTradesMod"] = "RANDOMIZE_GIVEN_ANY_REQUESTED";
        else p["inGameTradesMod"] = "UNCHANGED";

        p["randomizeInGameTradesNicknames"] = (ChkTradesNicknames.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeInGameTradesOTs"] = (ChkTradesOTs.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeInGameTradesIVs"] = (ChkTradesIVs.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeInGameTradesItems"] = (ChkTradesItems.IsChecked == true).ToString().ToLowerInvariant();

        // --- Tab 3: Moves & Movesets ---
        p["randomizeMovePowers"] = (ChkRandomizeMovePowers.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeMoveAccuracies"] = (ChkRandomizeMoveAccuracies.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeMovePPs"] = (ChkRandomizeMovePPs.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeMoveTypes"] = (ChkRandomizeMoveTypes.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeMoveCategory"] = (ChkRandomizeMoveCategory.IsChecked == true).ToString().ToLowerInvariant();
        p["updateMoves"] = (ChkUpdateMoves.IsChecked == true).ToString().ToLowerInvariant();
        p["updateMovesToGeneration"] = (CmbUpdateMovesGen.SelectedIndex >= 0 ? CmbUpdateMovesGen.SelectedIndex + 6 : 7).ToString();

        if (RadioMovesetsPreferSTAB.IsChecked == true) p["movesetsMod"] = "RANDOM_PREFER_SAME_TYPE";
        else if (RadioMovesetsCompletelyRandom.IsChecked == true) p["movesetsMod"] = "COMPLETELY_RANDOM";
        else if (RadioMovesetsLogicalScaled.IsChecked == true) p["movesetsMod"] = "LOGICAL_SCALED";
        else if (RadioMovesetsMetronomeOnly.IsChecked == true) p["movesetsMod"] = "METRONOME_ONLY";
        else p["movesetsMod"] = "UNCHANGED";

        p["startWithGuaranteedMoves"] = (ChkStartWithGuaranteedMoves.IsChecked == true).ToString().ToLowerInvariant();
        p["guaranteedMoveCount"] = ((int)SliderGuaranteedMoves.Value).ToString();
        p["reorderDamagingMoves"] = (ChkReorderDamagingMoves.IsChecked == true).ToString().ToLowerInvariant();
        p["blockBrokenMovesetMoves"] = (ChkBlockBrokenMovesetMoves.IsChecked == true).ToString().ToLowerInvariant();
        p["movesetsForceGoodDamaging"] = (ChkMovesetsForceGoodDamaging.IsChecked == true).ToString().ToLowerInvariant();
        p["movesetsGoodDamagingPercent"] = ((int)SliderMovesetsGoodDamaging.Value).ToString();
        p["movesetsStabPercent"] = ((int)SliderMovesetsStabPercent.Value).ToString();
        p["evolutionMovesForAll"] = (ChkEvolutionMovesForAll.IsChecked == true).ToString().ToLowerInvariant();
        p["movesetsBanZAndMaxMoves"] = (ChkMovesetsBanZAndMaxMoves.IsChecked == true).ToString().ToLowerInvariant();
        p["movesetsBanHMs"] = (ChkMovesetsBanHMs.IsChecked == true).ToString().ToLowerInvariant();

        // --- Tab 4: Foe Pokemon ---
        switch (CmbTrainerMode.SelectedIndex)
        {
            case 1: p["trainersMod"] = "RANDOM"; break;
            case 2: p["trainersMod"] = "TYPE_THEMED_ELITE4_GYMS"; break;
            case 3: p["trainersMod"] = "TYPE_THEMED"; break;
            case 4: p["trainersMod"] = "DISTRIBUTED"; break;
            case 5: p["trainersMod"] = "MAINPLAYTHROUGH"; break;
            default: p["trainersMod"] = "UNCHANGED"; break;
        }

        p["doubleBattleMode"] = (ChkDoubleBattleMode.IsChecked == true).ToString().ToLowerInvariant();
        p["betterTrainerMovesets"] = (ChkBetterTrainerMovesets.IsChecked == true).ToString().ToLowerInvariant();

        p["additionalBossTrainerPokemon"] = (ChkAddBossPk.IsChecked == true ? CmbAddBossPk.SelectedIndex + 1 : 0).ToString();
        p["additionalImportantTrainerPokemon"] = (ChkAddImportantPk.IsChecked == true ? CmbAddImportantPk.SelectedIndex + 1 : 0).ToString();
        p["additionalRegularTrainerPokemon"] = (ChkAddRegularPk.IsChecked == true ? CmbAddRegularPk.SelectedIndex + 1 : 0).ToString();

        p["randomizeHeldItemsForBossTrainerPokemon"] = (ChkHeldBoss.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeHeldItemsForImportantTrainerPokemon"] = (ChkHeldImportant.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeHeldItemsForRegularTrainerPokemon"] = (ChkHeldRegular.IsChecked == true).ToString().ToLowerInvariant();
        p["consumableItemsOnlyForTrainerPokemon"] = (ChkHeldConsumableOnly.IsChecked == true).ToString().ToLowerInvariant();
        p["sensibleItemsOnlyForTrainerPokemon"] = (ChkSensibleItemsOnly.IsChecked == true).ToString().ToLowerInvariant();
        p["highestLevelOnlyGetsItemsForTrainerPokemon"] = (ChkHeldHighestLevelOnly.IsChecked == true).ToString().ToLowerInvariant();

        p["rivalCarriesStarterThroughout"] = (ChkRivalCarriesStarter.IsChecked == true).ToString().ToLowerInvariant();
        p["trainersUsePokemonOfSimilarStrength"] = (ChkTrainersSimilarStrength.IsChecked == true).ToString().ToLowerInvariant();
        p["trainersMatchTypingDistribution"] = (ChkWeightTypesByPokemon.IsChecked == true).ToString().ToLowerInvariant();
        p["trainersBlockLegendaries"] = (ChkTrainersBlockLegendaries.IsChecked == true).ToString().ToLowerInvariant();
        p["trainersBlockEarlyWonderGuard"] = (ChkTrainersBlockEarlyWonderGuard.IsChecked == true).ToString().ToLowerInvariant();
        p["allowTrainerAlternateFormes"] = (ChkTrainerAllowAltFormes.IsChecked == true).ToString().ToLowerInvariant();
        p["swapTrainerMegaEvos"] = (ChkSwapTrainerMegas.IsChecked == true).ToString().ToLowerInvariant();
        p["shinyChance"] = (ChkTrainerRandomShiny.IsChecked == true).ToString().ToLowerInvariant();

        p["randomizeTrainerNames"] = (ChkRandomizeTrainerNames.IsChecked == true).ToString().ToLowerInvariant();
        p["randomizeTrainerClassNames"] = (ChkRandomizeTrainerClassNames.IsChecked == true).ToString().ToLowerInvariant();
        p["trainersForceFullyEvolved"] = (ChkTrainersForceFullyEvolved.IsChecked == true).ToString().ToLowerInvariant();
        p["trainersForceFullyEvolvedLevel"] = ((int)SliderForceFullyEvolved.Value).ToString();
        p["trainersLevelModified"] = (ChkTrainersLevelModified.IsChecked == true).ToString().ToLowerInvariant();
        p["trainersLevelModifier"] = ((int)SliderTrainerLevelModifier.Value).ToString();
        p["trainersSmartLevelScaling"] = (ChkTrainersSmartLevelScaling.IsChecked == true).ToString().ToLowerInvariant();
        p["smartLevelScalingTrainers"] = p["trainersSmartLevelScaling"];
        p["trainersEarlyGameProtection"] = (ChkTrainersEarlyGameProtection.IsChecked == true).ToString().ToLowerInvariant();
        p["noDynamax"] = (ChkNoDynamax.IsChecked == true).ToString().ToLowerInvariant();
        p["removeDynamaxBand"] = (ChkRemoveDynamaxBand.IsChecked == true).ToString().ToLowerInvariant();
        p["eliteFourUniquePokemonNumber"] = (ChkPokemonLeagueUnique.IsChecked == true ? CmbE4UniqueNumber.SelectedIndex + 1 : 0).ToString();

        // Totem
        if (RadioTotemRandom.IsChecked == true) p["totemPokemonMod"] = "RANDOM";
        else if (RadioTotemSimilarStrength.IsChecked == true) p["totemPokemonMod"] = "SIMILAR_STRENGTH";
        else p["totemPokemonMod"] = "UNCHANGED";

        if (RadioAllyRandom.IsChecked == true) p["allyPokemonMod"] = "RANDOM";
        else if (RadioAllySimilarStrength.IsChecked == true) p["allyPokemonMod"] = "SIMILAR_STRENGTH";
        else p["allyPokemonMod"] = "UNCHANGED";

        if (RadioAuraRandom.IsChecked == true) p["auraMod"] = "RANDOM";
        else if (RadioAuraSameStrength.IsChecked == true) p["auraMod"] = "SAME_STRENGTH";
        else p["auraMod"] = "UNCHANGED";

        p["randomizeTotemHeldItems"] = (ChkRandomizeTotemHeldItems.IsChecked == true).ToString().ToLowerInvariant();
        p["allowTotemAltFormes"] = (ChkTotemAllowAltFormes.IsChecked == true).ToString().ToLowerInvariant();
        p["totemLevelsModified"] = (ChkTotemLevelsModified.IsChecked == true).ToString().ToLowerInvariant();
        p["totemLevelModifier"] = ((int)SliderTotemLevelModifier.Value).ToString();

        // --- Tab 5: Wild Pokemon ---
        if (RadioWildRandom.IsChecked == true) p["wildPokemonMod"] = "RANDOM";
        else if (RadioWildAreaMapping.IsChecked == true) p["wildPokemonMod"] = "AREA_MAPPING";
        else if (RadioWildGlobalMapping.IsChecked == true) p["wildPokemonMod"] = "GLOBAL_MAPPING";
        else p["wildPokemonMod"] = "UNCHANGED";

        if (RadioWildRestrSimilarStrength.IsChecked == true) p["wildPokemonRestrictionMod"] = "SIMILAR_STRENGTH";
        else if (RadioWildRestrCatchEmAll.IsChecked == true) p["wildPokemonRestrictionMod"] = "CATCH_EM_ALL";
        else if (RadioWildRestrTypeTheme.IsChecked == true) p["wildPokemonRestrictionMod"] = "TYPE_THEME_AREAS";
        else p["wildPokemonRestrictionMod"] = "NONE";

        p["useTimeBasedEncounters"] = (ChkUseTimeBasedEncounters.IsChecked == true).ToString().ToLowerInvariant();
        p["blockWildLegendaries"] = (ChkBlockWildLegendaries.IsChecked == true).ToString().ToLowerInvariant();
        p["useMinimumCatchRate"] = (ChkUseMinimumCatchRate.IsChecked == true).ToString().ToLowerInvariant();
        p["minimumCatchRateLevel"] = ((int)SliderCatchRate.Value).ToString();
        p["randomizeWildPokemonHeldItems"] = (ChkRandomizeWildHeldItems.IsChecked == true).ToString().ToLowerInvariant();
        p["banBadRandomWildPokemonHeldItems"] = (ChkBanBadWildHeldItems.IsChecked == true).ToString().ToLowerInvariant();
        p["balanceShakingGrass"] = (ChkBalanceShakingGrass.IsChecked == true).ToString().ToLowerInvariant();
        p["wildLevelsModified"] = (ChkWildLevelsModified.IsChecked == true).ToString().ToLowerInvariant();
        p["wildLevelModifier"] = ((int)SliderWildLevelsModifier.Value).ToString();
        p["allowWildAltFormes"] = (ChkWildAllowAltFormes.IsChecked == true).ToString().ToLowerInvariant();
        p["wildSmartLevelScaling"] = (ChkWildSmartLevelScaling.IsChecked == true).ToString().ToLowerInvariant();
        p["removeVisibleWild"] = (ChkRemoveVisibleWild.IsChecked == true).ToString().ToLowerInvariant();
        p["smartLevelScalingWild"] = p["wildSmartLevelScaling"];

        // --- Tab 6: TM/HMs & Tutors ---
        p["tmsMod"] = (RadioTmsRandom.IsChecked == true) ? "RANDOM" : "UNCHANGED";
        p["keepFieldMoveTMs"] = (ChkKeepFieldMoveTMs.IsChecked == true).ToString().ToLowerInvariant();
        p["tmLevelUpMoveSanity"] = (ChkTmLevelUpMoveSanity.IsChecked == true).ToString().ToLowerInvariant();
        p["tmsForceGoodDamaging"] = (ChkTmsForceGoodDamaging.IsChecked == true).ToString().ToLowerInvariant();
        p["tmsGoodDamagingPercent"] = ((int)SliderTmsGoodDamaging.Value).ToString();
        p["blockBrokenTMMoves"] = (ChkBlockBrokenTMMoves.IsChecked == true).ToString().ToLowerInvariant();

        if (RadioTmsCompatPreferType.IsChecked == true) p["tmsHmsCompatibilityMod"] = "RANDOM_PREFER_TYPE";
        else if (RadioTmsCompatCompletelyRandom.IsChecked == true) p["tmsHmsCompatibilityMod"] = "COMPLETELY_RANDOM";
        else if (RadioTmsCompatFull.IsChecked == true) p["tmsHmsCompatibilityMod"] = "FULL";
        else p["tmsHmsCompatibilityMod"] = "UNCHANGED";

        p["fullHMCompat"] = (ChkFullHMCompat.IsChecked == true).ToString().ToLowerInvariant();
        p["tmsFollowEvolutions"] = (ChkTmsCompatFollowEvos.IsChecked == true).ToString().ToLowerInvariant();

        p["moveTutorMovesMod"] = (RadioTutorsRandom.IsChecked == true) ? "RANDOM" : "UNCHANGED";
        p["keepFieldMoveTutors"] = (ChkKeepFieldMoveTutors.IsChecked == true).ToString().ToLowerInvariant();
        p["tutorLevelUpMoveSanity"] = (ChkTutorLevelUpMoveSanity.IsChecked == true).ToString().ToLowerInvariant();
        p["tutorsForceGoodDamaging"] = (ChkTutorsForceGoodDamaging.IsChecked == true).ToString().ToLowerInvariant();
        p["tutorsGoodDamagingPercent"] = ((int)SliderTutorsGoodDamaging.Value).ToString();
        p["blockBrokenTutorMoves"] = (ChkBlockBrokenTutorMoves.IsChecked == true).ToString().ToLowerInvariant();

        if (RadioTutorsCompatPreferType.IsChecked == true) p["moveTutorsCompatibilityMod"] = "RANDOM_PREFER_TYPE";
        else if (RadioTutorsCompatFull.IsChecked == true) p["moveTutorsCompatibilityMod"] = "FULL";
        else p["moveTutorsCompatibilityMod"] = "UNCHANGED";

        p["tutorFollowEvolutions"] = (ChkTutorsCompatFollowEvos.IsChecked == true).ToString().ToLowerInvariant();

        // --- Tab 7: Items ---
        if (RadioFieldItemsShuffle.IsChecked == true) p["fieldItemsMod"] = "SHUFFLE";
        else if (RadioFieldItemsRandom.IsChecked == true) p["fieldItemsMod"] = "RANDOM";
        else if (RadioFieldItemsRandomEven.IsChecked == true) p["fieldItemsMod"] = "RANDOM_EVEN";
        else p["fieldItemsMod"] = "UNCHANGED";

        p["banBadRandomFieldItems"] = (ChkBanBadFieldItems.IsChecked == true).ToString().ToLowerInvariant();

        if (RadioShopItemsShuffle.IsChecked == true) p["shopItemsMod"] = "SHUFFLE";
        else if (RadioShopItemsRandom.IsChecked == true) p["shopItemsMod"] = "RANDOM";
        else p["shopItemsMod"] = "UNCHANGED";

        p["banOPShopItems"] = (ChkBanOPShopItems.IsChecked == true).ToString().ToLowerInvariant();
        p["banBadRandomShopItems"] = (ChkBanBadShopItems.IsChecked == true).ToString().ToLowerInvariant();
        p["banRegularShopItems"] = (ChkBanRegularShopItems.IsChecked == true).ToString().ToLowerInvariant();
        p["balanceShopPrices"] = (ChkBalanceShopPrices.IsChecked == true).ToString().ToLowerInvariant();
        p["guaranteeEvolutionItems"] = (ChkGuaranteeEvoItems.IsChecked == true).ToString().ToLowerInvariant();
        p["guaranteeXItems"] = (ChkGuaranteeXItems.IsChecked == true).ToString().ToLowerInvariant();

        p["pickupItemsMod"] = (RadioPickupRandom.IsChecked == true) ? "RANDOM" : "UNCHANGED";
        p["banBadRandomPickupItems"] = (ChkBanBadPickupItems.IsChecked == true).ToString().ToLowerInvariant();

        // --- Otros ---
        p["raceMode"] = _isRaceMode.ToString().ToLowerInvariant();

        // Ajustes Varios (Misc Tweaks de PokeRandoZX) eliminados: nunca se aplica ninguno.
        p["currentMiscTweaks"] = "0";

        return p;
    }

    private void ApplyPropertiesToUi(Dictionary<string, string> props)
    {
        ClearGateState();
        bool GetBool(string key, bool def = false)
        {
            if (props.TryGetValue(key, out string? v) && bool.TryParse(v, out bool r)) return r;
            return def;
        }

        string GetStr(string key, string def = "")
        {
            if (props.TryGetValue(key, out string? v)) return v;
            return def;
        }

        int GetInt(string key, int def = 0)
        {
            if (props.TryGetValue(key, out string? v) && int.TryParse(v, out int r)) return r;
            return def;
        }

        // --- Tab 1 ---
        string baseStats = GetStr("baseStatisticsMod", "UNCHANGED");
        RadioBaseStatsShuffle.IsChecked = baseStats.Equals("SHUFFLE", StringComparison.OrdinalIgnoreCase);
        RadioBaseStatsRandom.IsChecked = baseStats.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioBaseStatsUnchanged.IsChecked = (!RadioBaseStatsShuffle.IsChecked.Value && !RadioBaseStatsRandom.IsChecked.Value);

        ChkBaseStatsFollowEvolutions.IsChecked = GetBool("baseStatsFollowEvolutions");
        ChkBaseStatsFollowMegas.IsChecked = GetBool("baseStatsFollowMegaEvolutions");
        ChkAssignEvoStatsRandomly.IsChecked = GetBool("assignEvoStatsRandomly");
        ChkUpdateBaseStats.IsChecked = GetBool("updateBaseStats");
        int uGen = GetInt("updateBaseStatsToGeneration", 7);
        if (uGen >= 6 && uGen <= 9) CmbUpdateBaseStatsGen.SelectedIndex = uGen - 6;

        ChkStandardizeExpCurves.IsChecked = GetBool("standardizeEXPCurves");
        string selExp = GetStr("selectedEXPCurve", "Medium Fast");
        for (int i = 0; i < CmbExpCurve.Items.Count; i++)
        {
            if (CmbExpCurve.Items[i] is ComboBoxItem item &&
                (string.Equals(item.Tag?.ToString(), selExp, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(item.Content?.ToString(), selExp, StringComparison.OrdinalIgnoreCase)))
            {
                CmbExpCurve.SelectedIndex = i;
                break;
            }
        }
        string expMod = GetStr("expCurveMod", "LEGENDARIES");
        RadioExpStrongLegendariesSlow.IsChecked = expMod.Equals("STRONG_LEGENDARIES", StringComparison.OrdinalIgnoreCase);
        RadioExpAllPokemon.IsChecked = expMod.Equals("ALL_POKEMON", StringComparison.OrdinalIgnoreCase) || expMod.Equals("ALL", StringComparison.OrdinalIgnoreCase); // "ALL" en los .rnqs de PokeRandoZX
        RadioExpLegendariesSlow.IsChecked = (!RadioExpStrongLegendariesSlow.IsChecked.Value && !RadioExpAllPokemon.IsChecked.Value);

        string types = GetStr("typesMod", "UNCHANGED");
        RadioTypesFollowEvolutions.IsChecked = types.Equals("RANDOM_FOLLOW_EVOLUTIONS", StringComparison.OrdinalIgnoreCase);
        RadioTypesCompletelyRandom.IsChecked = types.Equals("COMPLETELY_RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioTypesUnchanged.IsChecked = (!RadioTypesFollowEvolutions.IsChecked.Value && !RadioTypesCompletelyRandom.IsChecked.Value);

        ChkTypesFollowMegas.IsChecked = GetBool("typesFollowMegaEvolutions");
        ChkDualTypeOnly.IsChecked = GetBool("dualTypeOnly");

        string abilities = GetStr("abilitiesMod", "UNCHANGED");
        RadioAbilitiesRandomize.IsChecked = abilities.Equals("RANDOMIZE", StringComparison.OrdinalIgnoreCase);
        RadioAbilitiesUnchanged.IsChecked = !RadioAbilitiesRandomize.IsChecked.Value;

        ChkAllowWonderGuard.IsChecked = GetBool("allowWonderGuard", true);
        ChkAbilitiesFollowEvolutions.IsChecked = GetBool("abilitiesFollowEvolutions");
        ChkBanTrappingAbilities.IsChecked = GetBool("banTrappingAbilities");
        ChkWeighDuplicateAbilities.IsChecked = GetBool("weighDuplicateAbilitiesTogether");
        ChkAbilitiesFollowMegas.IsChecked = GetBool("abilitiesFollowMegaEvolutions");
        ChkBanNegativeAbilities.IsChecked = GetBool("banNegativeAbilities");
        ChkEnsureTwoAbilities.IsChecked = GetBool("ensureTwoAbilities");
        ChkBanBadAbilities.IsChecked = GetBool("banBadAbilities");

        string evos = GetStr("evolutionsMod", "UNCHANGED");
        RadioEvosRandom.IsChecked = evos.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioEvosRandomEveryLevel.IsChecked = evos.Equals("RANDOM_EVERY_LEVEL", StringComparison.OrdinalIgnoreCase);
        RadioEvosUnchanged.IsChecked = (!RadioEvosRandom.IsChecked.Value && !RadioEvosRandomEveryLevel.IsChecked.Value);

        ChkEvosSimilarStrength.IsChecked = GetBool("evosSimilarStrength");
        ChkEvosSameTyping.IsChecked = GetBool("evosSameTyping");
        ChkEvosMaxThreeStages.IsChecked = GetBool("evosMaxThreeStages");
        ChkEvosForceChange.IsChecked = GetBool("evosForceChange");
        ChkEvosAllowAltFormes.IsChecked = GetBool("evosAllowAltFormes");
        ChkChangeImpossibleEvos.IsChecked = GetBool("changeImpossibleEvolutions", true);
        ChkMakeEvosEasier.IsChecked = GetBool("makeEvolutionsEasier");
        ChkRemoveTimeBasedEvos.IsChecked = GetBool("removeTimeBasedEvolutions");

        // --- Tab 2 ---
        string starters = GetStr("startersMod", "UNCHANGED");
        RadioStartersCustom.IsChecked = starters.Equals("CUSTOM", StringComparison.OrdinalIgnoreCase);
        RadioStartersCompletelyRandom.IsChecked = starters.Equals("COMPLETELY_RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioStartersTwoEvos.IsChecked = starters.Equals("RANDOM_WITH_TWO_EVOLUTIONS", StringComparison.OrdinalIgnoreCase);
        RadioStartersUnchanged.IsChecked = (!RadioStartersCustom.IsChecked.Value && !RadioStartersCompletelyRandom.IsChecked.Value && !RadioStartersTwoEvos.IsChecked.Value);

        if (props.TryGetValue("customStarters", out string? cs) && !string.IsNullOrEmpty(cs))
        {
            var parts = cs.Split(',');
            if (parts.Length >= 3)
            {
                if (int.TryParse(parts[0], out int p1) && p1 > 0 && p1 <= Starter1Combo.Items.Count) Starter1Combo.SelectedIndex = p1 - 1;
                if (int.TryParse(parts[1], out int p2) && p2 > 0 && p2 <= Starter2Combo.Items.Count) Starter2Combo.SelectedIndex = p2 - 1;
                if (int.TryParse(parts[2], out int p3) && p3 > 0 && p3 <= Starter3Combo.Items.Count) Starter3Combo.SelectedIndex = p3 - 1;
            }
        }
        UpdateStarterCombosEnabled();

        ChkStartersHeldItems.IsChecked = GetBool("randomizeStartersHeldItems");
        ChkBanBadStarterItems.IsChecked = GetBool("banBadRandomStarterHeldItems");
        ChkStarterAllowAltFormes.IsChecked = GetBool("allowStarterAltFormes");

        string statics = GetStr("staticPokemonMod", "UNCHANGED");
        RadioStaticLegendaryMatching.IsChecked = statics.Equals("RANDOM_MATCHING", StringComparison.OrdinalIgnoreCase);
        RadioStaticCompletelyRandom.IsChecked = statics.Equals("COMPLETELY_RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioStaticSimilarStrength.IsChecked = statics.Equals("SIMILAR_STRENGTH", StringComparison.OrdinalIgnoreCase);
        RadioStaticUnchanged.IsChecked = (!RadioStaticLegendaryMatching.IsChecked.Value && !RadioStaticCompletelyRandom.IsChecked.Value && !RadioStaticSimilarStrength.IsChecked.Value);

        ChkStaticLimit600.IsChecked = GetBool("limit600");
        ChkLimitMainGameLegendaries.IsChecked = GetBool("limitMainGameLegendaries");
        ChkStaticAllowAltFormes.IsChecked = GetBool("allowStaticAltFormes");
        ChkSwapStaticMegas.IsChecked = GetBool("swapStaticMegaEvos");
        ChkCorrectStaticMusic.IsChecked = GetBool("correctStaticMusic", true);
        ChkStaticLevelModified.IsChecked = GetBool("staticLevelModified");
        SliderStaticLevelModifier.Value = GetInt("staticLevelModifier", 0);

        string trades = GetStr("inGameTradesMod", "UNCHANGED");
        RadioTradesGivenOnly.IsChecked = trades.Equals("RANDOMIZE_GIVEN", StringComparison.OrdinalIgnoreCase);
        RadioTradesGivenAndReq.IsChecked = trades.Equals("RANDOMIZE_GIVEN_AND_REQUESTED", StringComparison.OrdinalIgnoreCase);
        RadioTradesAny.IsChecked = trades.Equals("RANDOMIZE_GIVEN_ANY_REQUESTED", StringComparison.OrdinalIgnoreCase) || trades.Equals("ANY_POKEMON", StringComparison.OrdinalIgnoreCase);
        RadioTradesUnchanged.IsChecked = (!RadioTradesGivenOnly.IsChecked.Value && !RadioTradesGivenAndReq.IsChecked.Value && !RadioTradesAny.IsChecked.Value);

        ChkTradesNicknames.IsChecked = GetBool("randomizeInGameTradesNicknames");
        ChkTradesOTs.IsChecked = GetBool("randomizeInGameTradesOTs");
        ChkTradesIVs.IsChecked = GetBool("randomizeInGameTradesIVs");
        ChkTradesItems.IsChecked = GetBool("randomizeInGameTradesItems");

        // --- Tab 3 ---
        ChkRandomizeMovePowers.IsChecked = GetBool("randomizeMovePowers");
        ChkRandomizeMoveAccuracies.IsChecked = GetBool("randomizeMoveAccuracies");
        ChkRandomizeMovePPs.IsChecked = GetBool("randomizeMovePPs");
        ChkRandomizeMoveTypes.IsChecked = GetBool("randomizeMoveTypes");
        ChkRandomizeMoveCategory.IsChecked = GetBool("randomizeMoveCategory");
        ChkUpdateMoves.IsChecked = GetBool("updateMoves");
        int uMoveGen = GetInt("updateMovesToGeneration", 7);
        if (uMoveGen >= 6 && uMoveGen <= 9) CmbUpdateMovesGen.SelectedIndex = uMoveGen - 6;

        string movesets = GetStr("movesetsMod", "UNCHANGED");
        RadioMovesetsPreferSTAB.IsChecked = movesets.Equals("RANDOM_PREFER_SAME_TYPE", StringComparison.OrdinalIgnoreCase);
        RadioMovesetsCompletelyRandom.IsChecked = movesets.Equals("COMPLETELY_RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioMovesetsLogicalScaled.IsChecked = movesets.Equals("LOGICAL_SCALED", StringComparison.OrdinalIgnoreCase);
        RadioMovesetsMetronomeOnly.IsChecked = movesets.Equals("METRONOME_ONLY", StringComparison.OrdinalIgnoreCase);
        RadioMovesetsUnchanged.IsChecked = (!RadioMovesetsPreferSTAB.IsChecked.Value && !RadioMovesetsCompletelyRandom.IsChecked.Value && !RadioMovesetsLogicalScaled.IsChecked.Value && !RadioMovesetsMetronomeOnly.IsChecked.Value);

        ChkStartWithGuaranteedMoves.IsChecked = GetBool("startWithGuaranteedMoves");
        SliderGuaranteedMoves.Value = Math.Clamp(GetInt("guaranteedMoveCount", 2), 2, 4);
        ChkReorderDamagingMoves.IsChecked = GetBool("reorderDamagingMoves");
        ChkBlockBrokenMovesetMoves.IsChecked = GetBool("blockBrokenMovesetMoves");
        ChkMovesetsForceGoodDamaging.IsChecked = GetBool("movesetsForceGoodDamaging");
        SliderMovesetsGoodDamaging.Value = Math.Clamp(GetInt("movesetsGoodDamagingPercent", 0), 0, 100);
        SliderMovesetsStabPercent.Value = Math.Clamp(GetInt("movesetsStabPercent", 40), 0, 100);
        UpdateMovesetsControlsEnabled();
        ChkEvolutionMovesForAll.IsChecked = GetBool("evolutionMovesForAll");
        ChkMovesetsBanZAndMaxMoves.IsChecked = GetBool("movesetsBanZAndMaxMoves", true);
        ChkMovesetsBanHMs.IsChecked = GetBool("movesetsBanHMs", true);

        // --- Tab 4 ---
        string trMode = GetStr("trainersMod", "UNCHANGED");
        if (trMode.Equals("RANDOM", StringComparison.OrdinalIgnoreCase)) CmbTrainerMode.SelectedIndex = 1;
        else if (trMode.Equals("TYPE_THEMED_ELITE4_GYMS", StringComparison.OrdinalIgnoreCase)) CmbTrainerMode.SelectedIndex = 2;
        else if (trMode.Equals("TYPE_THEMED", StringComparison.OrdinalIgnoreCase)) CmbTrainerMode.SelectedIndex = 3;
        else if (trMode.Equals("DISTRIBUTED", StringComparison.OrdinalIgnoreCase)) CmbTrainerMode.SelectedIndex = 4;
        else if (trMode.Equals("MAINPLAYTHROUGH", StringComparison.OrdinalIgnoreCase)) CmbTrainerMode.SelectedIndex = 5;
        else CmbTrainerMode.SelectedIndex = 0;

        ChkDoubleBattleMode.IsChecked = GetBool("doubleBattleMode");
        ChkBetterTrainerMovesets.IsChecked = GetBool("betterTrainerMovesets");

        int addBoss = GetInt("additionalBossTrainerPokemon", 0);
        ChkAddBossPk.IsChecked = addBoss > 0;
        if (addBoss > 0) CmbAddBossPk.SelectedIndex = Math.Clamp(addBoss - 1, 0, 4);

        int addImp = GetInt("additionalImportantTrainerPokemon", 0);
        ChkAddImportantPk.IsChecked = addImp > 0;
        if (addImp > 0) CmbAddImportantPk.SelectedIndex = Math.Clamp(addImp - 1, 0, 4);

        int addReg = GetInt("additionalRegularTrainerPokemon", 0);
        ChkAddRegularPk.IsChecked = addReg > 0;
        if (addReg > 0) CmbAddRegularPk.SelectedIndex = Math.Clamp(addReg - 1, 0, 4);

        ChkHeldBoss.IsChecked = GetBool("randomizeHeldItemsForBossTrainerPokemon");
        ChkHeldImportant.IsChecked = GetBool("randomizeHeldItemsForImportantTrainerPokemon");
        ChkHeldRegular.IsChecked = GetBool("randomizeHeldItemsForRegularTrainerPokemon");
        ChkHeldConsumableOnly.IsChecked = GetBool("consumableItemsOnlyForTrainerPokemon");
        ChkSensibleItemsOnly.IsChecked = GetBool("sensibleItemsOnlyForTrainerPokemon");
        ChkHeldHighestLevelOnly.IsChecked = GetBool("highestLevelOnlyGetsItemsForTrainerPokemon");

        ChkRivalCarriesStarter.IsChecked = GetBool("rivalCarriesStarterThroughout", true);
        ChkTrainersSimilarStrength.IsChecked = GetBool("trainersUsePokemonOfSimilarStrength");
        ChkWeightTypesByPokemon.IsChecked = GetBool("trainersMatchTypingDistribution");
        ChkTrainersBlockLegendaries.IsChecked = GetBool("trainersBlockLegendaries", true);
        ChkTrainersBlockEarlyWonderGuard.IsChecked = GetBool("trainersBlockEarlyWonderGuard", true);
        ChkTrainerAllowAltFormes.IsChecked = GetBool("allowTrainerAlternateFormes");
        ChkSwapTrainerMegas.IsChecked = GetBool("swapTrainerMegaEvos");
        ChkTrainerRandomShiny.IsChecked = GetBool("shinyChance");

        ChkRandomizeTrainerNames.IsChecked = GetBool("randomizeTrainerNames");
        ChkRandomizeTrainerClassNames.IsChecked = GetBool("randomizeTrainerClassNames");
        ChkTrainersForceFullyEvolved.IsChecked = GetBool("trainersForceFullyEvolved");
        SliderForceFullyEvolved.Value = Math.Clamp(GetInt("trainersForceFullyEvolvedLevel", 30), 30, 65);
        ChkTrainersSmartLevelScaling.IsChecked = GetBool("trainersSmartLevelScaling", false) || GetBool("smartLevelScalingTrainers", false);
        ChkTrainersEarlyGameProtection.IsChecked = GetBool("trainersEarlyGameProtection", true);
        ChkNoDynamax.IsChecked = GetBool("noDynamax", false);
        ChkRemoveDynamaxBand.IsChecked = GetBool("removeDynamaxBand", false);
        ChkRemoveVisibleWild.IsChecked = GetBool("removeVisibleWild", false);
        ChkTrainersLevelModified.IsChecked = GetBool("trainersLevelModified");
        SliderTrainerLevelModifier.Value = Math.Clamp(GetInt("trainersLevelModifier", 0), -50, 50);

        int e4Unique = GetInt("eliteFourUniquePokemonNumber", 0);
        ChkPokemonLeagueUnique.IsChecked = e4Unique > 0;
        if (e4Unique > 0) CmbE4UniqueNumber.SelectedIndex = Math.Clamp(e4Unique - 1, 0, 5);

        // Totem
        string totem = GetStr("totemPokemonMod", "UNCHANGED");
        RadioTotemRandom.IsChecked = totem.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioTotemSimilarStrength.IsChecked = totem.Equals("SIMILAR_STRENGTH", StringComparison.OrdinalIgnoreCase);
        RadioTotemUnchanged.IsChecked = (!RadioTotemRandom.IsChecked.Value && !RadioTotemSimilarStrength.IsChecked.Value);

        string ally = GetStr("allyPokemonMod", "UNCHANGED");
        RadioAllyRandom.IsChecked = ally.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioAllySimilarStrength.IsChecked = ally.Equals("SIMILAR_STRENGTH", StringComparison.OrdinalIgnoreCase);
        RadioAllyUnchanged.IsChecked = (!RadioAllyRandom.IsChecked.Value && !RadioAllySimilarStrength.IsChecked.Value);

        string aura = GetStr("auraMod", "UNCHANGED");
        RadioAuraRandom.IsChecked = aura.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioAuraSameStrength.IsChecked = aura.Equals("SAME_STRENGTH", StringComparison.OrdinalIgnoreCase);
        RadioAuraUnchanged.IsChecked = (!RadioAuraRandom.IsChecked.Value && !RadioAuraSameStrength.IsChecked.Value);

        ChkRandomizeTotemHeldItems.IsChecked = GetBool("randomizeTotemHeldItems");
        ChkTotemAllowAltFormes.IsChecked = GetBool("allowTotemAltFormes");
        ChkTotemLevelsModified.IsChecked = GetBool("totemLevelsModified");
        SliderTotemLevelModifier.Value = Math.Clamp(GetInt("totemLevelModifier", 0), -50, 50);

        // --- Tab 5 ---
        string wild = GetStr("wildPokemonMod", "UNCHANGED");
        RadioWildRandom.IsChecked = wild.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioWildAreaMapping.IsChecked = wild.Equals("AREA_MAPPING", StringComparison.OrdinalIgnoreCase);
        RadioWildGlobalMapping.IsChecked = wild.Equals("GLOBAL_MAPPING", StringComparison.OrdinalIgnoreCase);
        RadioWildUnchanged.IsChecked = (!RadioWildRandom.IsChecked.Value && !RadioWildAreaMapping.IsChecked.Value && !RadioWildGlobalMapping.IsChecked.Value);

        string wildRestr = GetStr("wildPokemonRestrictionMod", "NONE");
        RadioWildRestrSimilarStrength.IsChecked = wildRestr.Equals("SIMILAR_STRENGTH", StringComparison.OrdinalIgnoreCase);
        RadioWildRestrCatchEmAll.IsChecked = wildRestr.Equals("CATCH_EM_ALL", StringComparison.OrdinalIgnoreCase);
        RadioWildRestrTypeTheme.IsChecked = wildRestr.Equals("TYPE_THEME_AREAS", StringComparison.OrdinalIgnoreCase);
        RadioWildRestrNone.IsChecked = (!RadioWildRestrSimilarStrength.IsChecked.Value && !RadioWildRestrCatchEmAll.IsChecked.Value && !RadioWildRestrTypeTheme.IsChecked.Value);

        ChkWildSmartLevelScaling.IsChecked = GetBool("wildSmartLevelScaling", false) || GetBool("smartLevelScalingWild", false);
        ChkUseTimeBasedEncounters.IsChecked = GetBool("useTimeBasedEncounters");
        ChkBlockWildLegendaries.IsChecked = GetBool("blockWildLegendaries", true);
        ChkUseMinimumCatchRate.IsChecked = GetBool("useMinimumCatchRate");
        SliderCatchRate.Value = Math.Clamp(GetInt("minimumCatchRateLevel", 1), 1, 5);
        ChkRandomizeWildHeldItems.IsChecked = GetBool("randomizeWildPokemonHeldItems");
        ChkBanBadWildHeldItems.IsChecked = GetBool("banBadRandomWildPokemonHeldItems");
        ChkBalanceShakingGrass.IsChecked = GetBool("balanceShakingGrass");
        ChkWildLevelsModified.IsChecked = GetBool("wildLevelsModified");
        SliderWildLevelsModifier.Value = Math.Clamp(GetInt("wildLevelModifier", 0), -50, 50);
        ChkWildAllowAltFormes.IsChecked = GetBool("allowWildAltFormes");

        // --- Tab 6 ---
        string tms = GetStr("tmsMod", "UNCHANGED");
        RadioTmsRandom.IsChecked = tms.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioTmsUnchanged.IsChecked = !RadioTmsRandom.IsChecked.Value;

        ChkKeepFieldMoveTMs.IsChecked = GetBool("keepFieldMoveTMs");
        ChkTmLevelUpMoveSanity.IsChecked = GetBool("tmLevelUpMoveSanity");
        ChkTmsForceGoodDamaging.IsChecked = GetBool("tmsForceGoodDamaging");
        SliderTmsGoodDamaging.Value = Math.Clamp(GetInt("tmsGoodDamagingPercent", 0), 0, 100);
        ChkBlockBrokenTMMoves.IsChecked = GetBool("blockBrokenTMMoves");

        string tmsCompat = GetStr("tmsHmsCompatibilityMod", "UNCHANGED");
        RadioTmsCompatPreferType.IsChecked = tmsCompat.Equals("RANDOM_PREFER_TYPE", StringComparison.OrdinalIgnoreCase);
        RadioTmsCompatCompletelyRandom.IsChecked = tmsCompat.Equals("COMPLETELY_RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioTmsCompatFull.IsChecked = tmsCompat.Equals("FULL", StringComparison.OrdinalIgnoreCase);
        RadioTmsCompatUnchanged.IsChecked = (!RadioTmsCompatPreferType.IsChecked.Value && !RadioTmsCompatCompletelyRandom.IsChecked.Value && !RadioTmsCompatFull.IsChecked.Value);

        ChkFullHMCompat.IsChecked = GetBool("fullHMCompat");
        ChkTmsCompatFollowEvos.IsChecked = GetBool("tmsFollowEvolutions");

        string tutors = GetStr("moveTutorMovesMod", "UNCHANGED");
        RadioTutorsRandom.IsChecked = tutors.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioTutorsUnchanged.IsChecked = !RadioTutorsRandom.IsChecked.Value;

        ChkKeepFieldMoveTutors.IsChecked = GetBool("keepFieldMoveTutors");
        ChkTutorLevelUpMoveSanity.IsChecked = GetBool("tutorLevelUpMoveSanity");
        ChkTutorsForceGoodDamaging.IsChecked = GetBool("tutorsForceGoodDamaging");
        SliderTutorsGoodDamaging.Value = Math.Clamp(GetInt("tutorsGoodDamagingPercent", 0), 0, 100);
        ChkBlockBrokenTutorMoves.IsChecked = GetBool("blockBrokenTutorMoves");

        string tutorsCompat = GetStr("moveTutorsCompatibilityMod", "UNCHANGED");
        RadioTutorsCompatPreferType.IsChecked = tutorsCompat.Equals("RANDOM_PREFER_TYPE", StringComparison.OrdinalIgnoreCase);
        RadioTutorsCompatFull.IsChecked = tutorsCompat.Equals("FULL", StringComparison.OrdinalIgnoreCase);
        RadioTutorsCompatUnchanged.IsChecked = (!RadioTutorsCompatPreferType.IsChecked.Value && !RadioTutorsCompatFull.IsChecked.Value);
        ChkTutorsCompatFollowEvos.IsChecked = GetBool("tutorFollowEvolutions");

        // --- Tab 7 ---
        string fieldItems = GetStr("fieldItemsMod", "UNCHANGED");
        RadioFieldItemsShuffle.IsChecked = fieldItems.Equals("SHUFFLE", StringComparison.OrdinalIgnoreCase);
        RadioFieldItemsRandom.IsChecked = fieldItems.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioFieldItemsRandomEven.IsChecked = fieldItems.Equals("RANDOM_EVEN", StringComparison.OrdinalIgnoreCase);
        RadioFieldItemsUnchanged.IsChecked = (!RadioFieldItemsShuffle.IsChecked.Value && !RadioFieldItemsRandom.IsChecked.Value && !RadioFieldItemsRandomEven.IsChecked.Value);
        ChkBanBadFieldItems.IsChecked = GetBool("banBadRandomFieldItems");

        string shopItems = GetStr("shopItemsMod", "UNCHANGED");
        RadioShopItemsShuffle.IsChecked = shopItems.Equals("SHUFFLE", StringComparison.OrdinalIgnoreCase);
        RadioShopItemsRandom.IsChecked = shopItems.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioShopItemsUnchanged.IsChecked = (!RadioShopItemsShuffle.IsChecked.Value && !RadioShopItemsRandom.IsChecked.Value);

        ChkBanOPShopItems.IsChecked = GetBool("banOPShopItems");
        ChkBanBadShopItems.IsChecked = GetBool("banBadRandomShopItems");
        ChkBanRegularShopItems.IsChecked = GetBool("banRegularShopItems");
        ChkBalanceShopPrices.IsChecked = GetBool("balanceShopPrices");
        ChkGuaranteeEvoItems.IsChecked = GetBool("guaranteeEvolutionItems", true);
        ChkGuaranteeXItems.IsChecked = GetBool("guaranteeXItems");

        string pickup = GetStr("pickupItemsMod", "UNCHANGED");
        RadioPickupRandom.IsChecked = pickup.Equals("RANDOM", StringComparison.OrdinalIgnoreCase);
        RadioPickupUnchanged.IsChecked = !RadioPickupRandom.IsChecked.Value;
        ChkBanBadPickupItems.IsChecked = GetBool("banBadRandomPickupItems");

        // --- Otros ---
        _isRaceMode = GetBool("raceMode");
    }

    #endregion

    #region Action Handlers

    private void RandomSeed_Click(object sender, RoutedEventArgs e)
    {
        SeedInput.Text = Random.Shared.Next(100000, 999999).ToString();
        SystemLogger.Instance.Info("RANDOMIZER", $"Nueva semilla generada: {SeedInput.Text}");
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        PresetCombo.SelectedIndex = 0;
        ApplyBaselinePreset();
        UpdateOptionAvailability(); // un preajuste puede marcar opciones que este juego no tiene
    }

    private async void LoadSettings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Cargar Archivo de Ajustes (.rnqs) o Archivo de Texto",
            Filter = "Ajustes PokeRandoZX (*.rnqs)|*.rnqs|Archivos de Texto / Properties (*.txt;*.properties)|*.txt;*.properties|Todos los archivos (*.*)|*.*"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                StatusMessageText.Text = LocalizationService.Pick($"Cargando ajustes desde: {Path.GetFileName(dlg.FileName)}...", $"Loading settings from: {Path.GetFileName(dlg.FileName)}...");
                var props = await RandomizerService.Instance.DumpSettingsAsync(dlg.FileName);
                if (props.Count > 0)
                {
                    ApplyPropertiesToUi(props);
                    UpdateOptionAvailability(); // un preajuste puede marcar opciones que este juego no tiene
                    StatusMessageText.Text = LocalizationService.Pick($"Ajustes cargados con éxito ({props.Count} propiedades reconocidas).", $"Settings loaded ({props.Count} properties recognised).");
                    MessageBox.Show($"Se han cargado correctamente {props.Count} opciones de randomización oficiales desde el archivo seleccionado.", "Ajustes Cargados", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show("No se pudieron extraer propiedades del archivo seleccionado.", "Error al Cargar", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al procesar el archivo de ajustes: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void SaveRnqs_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Guardar Archivo de Ajustes (.rnqs) Oficial de PokeRandoZX",
            DefaultExt = ".rnqs",
            Filter = "Ajustes PokeRandoZX (*.rnqs)|*.rnqs"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                var props = CollectPropertiesFromUi();
                string? settingsStr = await RandomizerService.Instance.BuildSettingsStringAsync(props, dlg.FileName);
                StatusMessageText.Text = LocalizationService.Pick($"Archivo .rnqs guardado con éxito en {Path.GetFileName(dlg.FileName)}", $".rnqs file saved to {Path.GetFileName(dlg.FileName)}");
                MessageBox.Show($"Archivo de configuración guardado con éxito:\n{dlg.FileName}", "Ajustes Guardados", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al guardar el archivo de ajustes: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void CopySettingsString_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var props = CollectPropertiesFromUi();
            string? settingsStr = await RandomizerService.Instance.BuildSettingsStringAsync(props);
            if (!string.IsNullOrEmpty(settingsStr))
            {
                Clipboard.SetText(settingsStr);
                StatusMessageText.Text = LocalizationService.Pick("String oficial de ajustes copiado al portapapeles.", "Official settings string copied to the clipboard.");
                MessageBox.Show($"String oficial de ajustes (Base64) copiado al portapapeles:\n\n{settingsStr}", "String Copiado", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("No se pudo generar el string de ajustes.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error al generar el string: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SelectRom_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Seleccionar ROM de Pokémon para Randomizar",
            Filter = "Todas las ROMs Compatibles (*.nds;*.3ds;*.cxi;*.nsp;*.xci;*.gba;*.gb;*.gbc)|*.nds;*.3ds;*.cxi;*.nsp;*.xci;*.gba;*.gb;*.gbc|Juegos de Nintendo Switch (*.nsp;*.xci)|*.nsp;*.xci|Juegos de NDS (*.nds)|*.nds|Juegos de 3DS (*.3ds;*.cxi)|*.3ds;*.cxi|Todos los archivos (*.*)|*.*"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                var detected = new RomDetector().Detect(dlg.FileName);
                SetActiveRom(detected);
                RomLoaded?.Invoke(this, detected);
                StatusMessageText.Text = $"{LocalizationService.Pick("ROM cargada", "ROM loaded")}: {Path.GetFileName(dlg.FileName)}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al cargar la ROM: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void ExecuteRandomize_Click(object sender, RoutedEventArgs e)
    {
        var loc = LocalizationService.Instance;
        if (_activeRom == null || !_activeRom.IsValid || !File.Exists(_activeRom.FilePath))
        {
            MessageBox.Show(loc.GetString("Loc_RandAlertNoRomMsg"),
                loc.GetString("Loc_RandAlertNoRomTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string ext = Path.GetExtension(_activeRom.FilePath);
        bool is3ds = ext.Equals(".3ds", StringComparison.OrdinalIgnoreCase) ||
                     ext.Equals(".cci", StringComparison.OrdinalIgnoreCase) ||
                     ext.Equals(".cxi", StringComparison.OrdinalIgnoreCase);
        bool isSwitch = ext.Equals(".nsp", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".xci", StringComparison.OrdinalIgnoreCase) ||
                        (_activeRom.Platform?.StartsWith("Switch", StringComparison.OrdinalIgnoreCase) == true);

        if (isSwitch)
        {
            string targetDir = !string.IsNullOrWhiteSpace(SwitchTxtTargetDir?.Text)
                ? SwitchTxtTargetDir.Text
                : DefaultSwitchModDir(_activeRom);

            long switchSeed = Random.Shared.NextInt64(100000000, 999999999999);
            if (long.TryParse(SeedInput.Text.Trim(), out long parsedSwitchSeed))
            {
                switchSeed = parsedSwitchSeed;
            }

            // Las mismas opciones que en el resto de juegos; el puente las traduce a la 8.ª generación.
            UpdateOptionAvailability();
            var switchOptions = new SwitchRandomizerOptions
            {
                Settings = CollectPropertiesFromUi(),
                CreateSpoilerLog = ChkMakeLog.IsChecked == true,
                CreateNuzlockeGuide = ChkMakeNuzlockeGuide.IsChecked == true,
                CreateEvolutionGuide = ChkMakeEvoGuide.IsChecked == true,
            };

            BtnExecuteRandomize.IsEnabled = false;
            ActionProgressBar.Visibility = Visibility.Visible;
            ActionProgressBar.IsIndeterminate = true;
            StatusMessageText.Text = LocalizationService.Pick("Generando Mod LayeredFS para Nintendo Switch...", "Generating LayeredFS mod for Nintendo Switch...");

            var switchProgress = new Progress<string>(msg =>
            {
                StatusMessageText.Text = msg;
            });

            try
            {
                var result = await SwitchRandomizerService.Instance.RandomizeSwitchRomAsync(
                    _activeRom.FilePath,
                    targetDir,
                    switchOptions,
                    switchSeed,
                    switchProgress
                );

                if (result.Success)
                {
                    StatusMessageText.Text = LocalizationService.Pick($"¡Mod LayeredFS generado con éxito! Semilla: {switchSeed}", $"LayeredFS mod generated! Seed: {switchSeed}");
                    var extras = new StringBuilder();
                    extras.AppendLine($"\n• Carpeta del Mod (LayeredFS):\n  {result.OutputDirectory}");
                    extras.AppendLine($"\n• Archivos modificados: {result.ChangedFiles.Count}");
                    if (result.Warnings.Count > 0)
                        extras.AppendLine("\n• Avisos:\n  " + string.Join("\n  ", result.Warnings));
                    if (!string.IsNullOrEmpty(result.LogFilePath))
                        extras.AppendLine($"\n• Registro Spoiler:\n  {result.LogFilePath}");
                    if (!string.IsNullOrEmpty(result.NuzlockeGuidePath))
                        extras.AppendLine($"\n• Guía Nuzlocke:\n  {result.NuzlockeGuidePath}");
                    if (!string.IsNullOrEmpty(result.EvolutionGuidePath))
                        extras.AppendLine($"\n• Guía de Evoluciones:\n  {result.EvolutionGuidePath}");

                    MessageBox.Show(
                        $"¡Randomización de Nintendo Switch completada!\n\n" +
                        $"El mod LayeredFS ha sido generado y está listo para ser cargado en Ryujinx o en tu consola Switch.\n" +
                        extras.ToString(),
                        "Randomización Exitosa", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show($"Error al generar el mod: {result.StatusMessage}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                BtnExecuteRandomize.IsEnabled = true;
                ActionProgressBar.Visibility = Visibility.Collapsed;
            }
            return;
        }

        string defaultExt = is3ds ? ".cxi" : ext;
        string defaultName = $"{Path.GetFileNameWithoutExtension(_activeRom.FilePath)}_Randomized{defaultExt}";
        string filter = is3ds
            ? "Ejecutable Nintendo 3DS (*.cxi)|*.cxi|Imagen de Cartucho (*.3ds)|*.3ds|Todos los archivos (*.*)|*.*"
            : $"Archivo de ROM (*{ext})|*{ext}|Todos los archivos (*.*)|*.*";

        var dlg = new SaveFileDialog
        {
            Title = loc.GetString("Loc_RandSaveRomTitle"),
            FileName = defaultName,
            DefaultExt = defaultExt,
            Filter = filter,
            InitialDirectory = Path.GetDirectoryName(_activeRom.FilePath) ?? ""
        };

        if (dlg.ShowDialog() != true) return;

        string targetRom = dlg.FileName;
        bool makeLog = ChkMakeLog.IsChecked == true;
        bool makeNuzlockeGuide = ChkMakeNuzlockeGuide.IsChecked == true;
        bool makeEvoGuide = ChkMakeEvoGuide.IsChecked == true;

        long seed = Random.Shared.NextInt64(100000000, 999999999999);
        if (long.TryParse(SeedInput.Text.Trim(), out long parsedSeed))
        {
            seed = parsedSeed;
        }

        var props = CollectPropertiesFromUi();

        BtnExecuteRandomize.IsEnabled = false;
        ActionProgressBar.Visibility = Visibility.Visible;
        ActionProgressBar.IsIndeterminate = true;
        StatusMessageText.Text = loc.GetString("Loc_RandStartingEngine");

        var progress = new Progress<string>(msg =>
        {
            StatusMessageText.Text = msg;
        });

        try
        {
            var result = await Task.Run(() => RandomizerService.Instance.RandomizeRomAsync(
                _activeRom.FilePath,
                targetRom,
                props,
                seed,
                makeLog,
                makeNuzlockeGuide,
                makeEvoGuide,
                progress
            ));

            if (result.Success)
            {
                StatusMessageText.Text = string.Format(loc.GetString("Loc_RandSuccessStatus"), result.Seed);
                var extras = new StringBuilder();
                if (!string.IsNullOrEmpty(result.LogFilePath))
                    extras.AppendLine($"\n• Spoiler Log:\n  {result.LogFilePath}");
                if (!string.IsNullOrEmpty(result.NuzlockeGuidePath))
                    extras.AppendLine($"\n• Guía Nuzlocke (Level Caps & Rutas):\n  {result.NuzlockeGuidePath}");
                if (!string.IsNullOrEmpty(result.EvolutionGuidePath))
                    extras.AppendLine($"\n• Guía de Evoluciones Fáciles/Modificadas:\n  {result.EvolutionGuidePath}");

                string extraInfo = extras.ToString();

                var ask = MessageBox.Show(
                    string.Format(loc.GetString("Loc_RandSuccessMsg"), result.TargetRomPath, result.Seed, extraInfo),
                    loc.GetString("Loc_RandSuccessTitle"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (ask == MessageBoxResult.Yes && File.Exists(result.TargetRomPath))
                {
                    Process.Start("explorer.exe", $"/select,\"{result.TargetRomPath}\"");
                }
            }
            else
            {
                StatusMessageText.Text = loc.GetString("Loc_RandErrorStatus");
                MessageBox.Show(
                    $"Error:\n\n{result.ErrorMessage}",
                    loc.GetString("Loc_RandErrorTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            StatusMessageText.Text = $"Error: {ex.Message}";
            MessageBox.Show($"Exception: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            BtnExecuteRandomize.IsEnabled = true;
            ActionProgressBar.Visibility = Visibility.Collapsed;
            ActionProgressBar.IsIndeterminate = false;
        }
    }

    #endregion
}

public static class PromptDialog
{
    public static string? Show(Window? owner, string title, string prompt, string defaultValue = "")
    {
        var win = new Window
        {
            Title = title,
            Width = 420,
            Height = 190,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.ToolWindow,
            Background = Application.Current.TryFindResource("BrushCardBg") as Brush ?? Brushes.DarkSlateGray
        };

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var txtPrompt = new TextBlock
        {
            Text = prompt,
            FontWeight = FontWeights.SemiBold,
            Foreground = Application.Current.TryFindResource("BrushTextPrimary") as Brush ?? Brushes.White,
            Margin = new Thickness(0, 0, 0, 10)
        };
        Grid.SetRow(txtPrompt, 0);
        grid.Children.Add(txtPrompt);

        var textBox = new TextBox
        {
            Text = defaultValue,
            Height = 32,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 14)
        };
        if (Application.Current.TryFindResource("ModernTextBox") is Style tbStyle)
            textBox.Style = tbStyle;
        Grid.SetRow(textBox, 1);
        grid.Children.Add(textBox);

        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        Grid.SetRow(btnPanel, 2);

        var btnStyle = Application.Current.TryFindResource("ModernButton") as Style;
        var btnCancel = new Button
        {
            Content = LocalizationService.Pick("Cancelar", "Cancel"),
            Height = 30,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(0, 0, 8, 0),
            IsCancel = true
        };
        if (btnStyle != null)
            btnCancel.Style = btnStyle;

        var btnOk = new Button
        {
            Content = LocalizationService.Pick("Aceptar", "OK"),
            Height = 30,
            Padding = new Thickness(14, 0, 14, 0),
            IsDefault = true
        };
        if (btnStyle != null)
            btnOk.Style = btnStyle;

        btnOk.Click += (s, e) => { win.DialogResult = true; win.Close(); };

        btnPanel.Children.Add(btnCancel);
        btnPanel.Children.Add(btnOk);
        grid.Children.Add(btnPanel);

        win.Content = grid;
        textBox.Focus();
        textBox.SelectAll();

        if (win.ShowDialog() == true)
        {
            return textBox.Text.Trim();
        }
        return null;
    }
}
