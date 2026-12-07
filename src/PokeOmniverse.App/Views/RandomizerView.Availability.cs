using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.App.Views;

/// <summary>
/// Que no haya opciones fantasma: cada opción que no hace nada con el juego cargado (no existe en esa
/// generación) o con lo que está marcado (depende de otra que está en "Sin cambios") sale en gris,
/// desmarcada y con el motivo. Cuando vuelve a tener efecto, recupera lo que tenía.
/// Las reglas salen de lo que leen de verdad PokeRandoZX (Gen 1–7) y el puente de Switch.
/// </summary>
public partial class RandomizerView
{
    private readonly Dictionary<Control, (bool? Checked, object? Tip)> _gateSaved = new();
    private bool _gating;

    /// <summary>Familia de juego, porque varias cosas cambian dentro de una misma generación.</summary>
    private enum GameFamily { None, Gen1, Gen2, Crystal, RubySapphire, Emerald, FireRedLeafGreen, DiamondPearl, Platinum, HeartGoldSoulSilver, BlackWhite, Black2White2, XY, OmegaRubyAlphaSapphire, SunMoon, UltraSunUltraMoon, Switch }

    private GameFamily Family()
    {
        var rom = _activeRom;
        if (rom == null || !rom.IsValid) return GameFamily.None;
        if (IsSwitchRom(rom)) return GameFamily.Switch;
        string code = (rom.GameCode ?? "").ToUpperInvariant();
        string title = (rom.GameTitle ?? "").ToLowerInvariant();
        if (code.StartsWith("CTR-P-"))
            return code switch
            {
                "CTR-P-EKJA" or "CTR-P-EK2A" => GameFamily.XY,
                "CTR-P-ECRA" or "CTR-P-ECLA" => GameFamily.OmegaRubyAlphaSapphire,
                "CTR-P-BNDA" or "CTR-P-BNEA" => GameFamily.SunMoon,
                "CTR-P-A2AA" or "CTR-P-A2BA" => GameFamily.UltraSunUltraMoon,
                _ => rom.Generation == 7 ? GameFamily.UltraSunUltraMoon : GameFamily.XY,
            };
        string prefix = code.Length >= 3 ? code[..3] : code;
        switch (prefix)
        {
            case "ADA": case "APA": return GameFamily.DiamondPearl;
            case "CPU": return GameFamily.Platinum;
            case "IPK": case "IPG": return GameFamily.HeartGoldSoulSilver;
            case "IRA": case "IRB": return GameFamily.BlackWhite;
            case "IRE": case "IRD": return GameFamily.Black2White2;
            case "AXV": case "AXP": return GameFamily.RubySapphire;
            case "BPE": return GameFamily.Emerald;
            case "BPR": case "BPG": return GameFamily.FireRedLeafGreen;
        }
        return rom.Generation switch
        {
            1 => GameFamily.Gen1,
            2 => title.Contains("crystal") || title.Contains("cristal") ? GameFamily.Crystal : GameFamily.Gen2,
            3 => title.Contains("emerald") || title.Contains("esmeralda") ? GameFamily.Emerald
               : title.Contains("fire") || title.Contains("leaf") || title.Contains("fuego") || title.Contains("hoja") ? GameFamily.FireRedLeafGreen
               : GameFamily.RubySapphire,
            4 => GameFamily.Platinum,
            5 => GameFamily.Black2White2,
            6 => GameFamily.XY,
            7 => GameFamily.UltraSunUltraMoon,
            _ => GameFamily.None,
        };
    }

    private static int GenOf(GameFamily f) => f switch
    {
        GameFamily.Gen1 => 1,
        GameFamily.Gen2 or GameFamily.Crystal => 2,
        GameFamily.RubySapphire or GameFamily.Emerald or GameFamily.FireRedLeafGreen => 3,
        GameFamily.DiamondPearl or GameFamily.Platinum or GameFamily.HeartGoldSoulSilver => 4,
        GameFamily.BlackWhite or GameFamily.Black2White2 => 5,
        GameFamily.XY or GameFamily.OmegaRubyAlphaSapphire => 6,
        GameFamily.SunMoon or GameFamily.UltraSunUltraMoon => 7,
        GameFamily.Switch => 8,
        _ => 0,
    };

    /// <summary>Engancha todos los botones de opción y casillas para recalcular al cambiar uno.</summary>
    private void HookAvailabilityEvents()
    {
        foreach (var panel in new FrameworkElement[] { PanelTabTraits, PanelTabStarters, PanelTabMoves, PanelTabTrainers, PanelTabWild, PanelTabTms, PanelTabItems })
            foreach (var t in Descendants<ToggleButton>(panel))
            {
                t.Checked += (_, _) => UpdateOptionAvailability();
                t.Unchecked += (_, _) => UpdateOptionAvailability();
            }
        if (CmbTrainerMode != null) CmbTrainerMode.SelectionChanged += (_, _) => UpdateOptionAvailability();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T t) yield return t;
            foreach (var d in Descendants<T>(child)) yield return d;
        }
    }

    /// <summary>Antes de aplicar un preajuste: todo disponible y sin recuerdos (el preajuste manda).</summary>
    private void ClearGateState()
    {
        foreach (var (c, saved) in _gateSaved)
        {
            c.IsEnabled = true;
            c.Opacity = 1.0;
            c.ToolTip = saved.Tip;
        }
        _gateSaved.Clear();
    }

    /// <summary>Apaga lo que no hace nada y enciende lo que vuelve a tener efecto.</summary>
    private void UpdateOptionAvailability()
    {
        if (_gating || PanelTabTraits == null) return;
        _gating = true;
        try
        {
            // Desmarcar una opción puede apagar otras que dependen de ella: se repite hasta que no cambia nada.
            for (int pass = 0; pass < 4; pass++)
            {
                var (reasons, fallbacks) = BuildReasons();
                bool changed = false;
                foreach (var c in reasons.Keys.Union(_gateSaved.Keys).ToList())
                {
                    if (reasons.TryGetValue(c, out string? why))
                    {
                        if (!_gateSaved.TryGetValue(c, out var saved))
                            saved = _gateSaved[c] = (c is ToggleButton tb0 ? tb0.IsChecked : null, c.ToolTip);
                        else if (c is ToggleButton tb1 && tb1.IsChecked == true)
                            _gateSaved[c] = saved = (true, saved.Tip); // un preajuste lo ha marcado mientras estaba apagado
                        if (c is ToggleButton t && t.IsChecked == true)
                        {
                            if (fallbacks.TryGetValue(c, out var fb)) fb.IsChecked = true;
                            else t.IsChecked = false;
                            changed = true;
                        }
                        c.IsEnabled = false;
                        c.Opacity = 0.45;
                        c.ToolTip = why;
                        ToolTipService.SetShowOnDisabled(c, true);
                    }
                    else if (_gateSaved.Remove(c, out var saved))
                    {
                        c.IsEnabled = true;
                        c.Opacity = 1.0;
                        c.ToolTip = saved.Tip;
                        if (c is ToggleButton t && saved.Checked == true && t.IsChecked != true) { t.IsChecked = true; changed = true; }
                    }
                }
                if (!changed) break;
            }

            // En Switch los movimientos Dinamax siempre se quitan: la casilla queda marcada y fija.
            bool sw = Family() == GameFamily.Switch;
            ChkMovesetsBanZAndMaxMoves.IsEnabled = !sw && !_gateSaved.ContainsKey(ChkMovesetsBanZAndMaxMoves);
            if (sw)
            {
                ChkMovesetsBanZAndMaxMoves.IsChecked = true;
                ChkMovesetsBanZAndMaxMoves.Opacity = 0.45;
                ChkMovesetsBanZAndMaxMoves.ToolTip = "En Espada/Escudo los movimientos Z y Dinamax siempre se quitan de los movimientos aprendidos: no hace falta marcarlo.";
                ToolTipService.SetShowOnDisabled(ChkMovesetsBanZAndMaxMoves, true);
            }
            else if (!_gateSaved.ContainsKey(ChkMovesetsBanZAndMaxMoves))
            {
                ChkMovesetsBanZAndMaxMoves.Opacity = 1.0;
                ChkMovesetsBanZAndMaxMoves.SetResourceReference(ToolTipProperty, "Loc_MovesetsBanZAndMaxMovesDesc");
            }

            UpdateGenerationCombos();
            UpdateStarterCombosEnabled();
            UpdateMovesetsControlsEnabled();
        }
        finally { _gating = false; }
    }

    /// <summary>"Actualizar a la generación X": solo sirven las generaciones posteriores a la del juego.</summary>
    private void UpdateGenerationCombos()
    {
        int gen = GenOf(Family());
        foreach (var combo in new[] { CmbUpdateBaseStatsGen, CmbUpdateMovesGen })
        {
            if (combo == null) continue;
            for (int i = 0; i < combo.Items.Count; i++)
                if (combo.Items[i] is ComboBoxItem item)
                    item.IsEnabled = gen == 0 || i + 6 > gen; // el primer elemento es la 6.ª generación
            if (combo.SelectedItem is ComboBoxItem { IsEnabled: false })
            {
                int first = Enumerable.Range(0, combo.Items.Count).FirstOrDefault(i => combo.Items[i] is ComboBoxItem { IsEnabled: true }, -1);
                if (first >= 0) combo.SelectedIndex = first;
            }
        }
    }

    private static bool Is(ToggleButton? t) => t?.IsChecked == true;

    /// <summary>Opción → por qué no hace nada ahora mismo. Y, para los botones de opción, a cuál se vuelve.</summary>
    private (Dictionary<Control, string> Reasons, Dictionary<Control, ToggleButton> Fallbacks) BuildReasons()
    {
        var reasons = new Dictionary<Control, string>();
        var fallbacks = new Dictionary<Control, ToggleButton>();
        void Off(Control? c, string why, ToggleButton? fallback = null)
        {
            if (c == null || reasons.ContainsKey(c)) return;
            reasons[c] = why;
            if (fallback != null) fallbacks[c] = fallback;
        }

        var fam = Family();
        bool sw = fam == GameFamily.Switch;
        int gen = GenOf(fam);
        string game = _activeRom?.GameTitle is { Length: > 0 } t ? t : "este juego";

        // ── 1. Lo que no existe en el juego cargado ────────────────────────────────────────
        if (sw)
        {
            foreach (var (c, fb) in SwitchUnsupportedControls()) Off(c, SwitchTipFor(c), fb);
        }
        else
        {
            const string onlySwitch = "Solo existe en Espada/Escudo (Switch).";
            Off(ChkNoDynamax, onlySwitch); Off(ChkRemoveDynamaxBand, onlySwitch); Off(ChkRemoveVisibleWild, onlySwitch);
        }

        if (gen > 0 && !sw)
        {
            string no(string what) => $"{game} no tiene {what}: esta opción no hace nada en este juego.";
            bool megas = gen is 6 or 7;
            bool totems = fam is GameFamily.SunMoon or GameFamily.UltraSunUltraMoon;
            bool tutors = fam is GameFamily.Crystal or GameFamily.Emerald or GameFamily.FireRedLeafGreen or GameFamily.Platinum
                or GameFamily.HeartGoldSoulSilver or GameFamily.Black2White2 or GameFamily.OmegaRubyAlphaSapphire or GameFamily.UltraSunUltraMoon;
            bool timeEnc = fam is GameFamily.Gen2 or GameFamily.Crystal or GameFamily.HeartGoldSoulSilver or GameFamily.BlackWhite
                or GameFamily.Black2White2 or GameFamily.SunMoon or GameFamily.UltraSunUltraMoon;
            bool starterItems = !(fam is GameFamily.Gen1 or GameFamily.HeartGoldSoulSilver or GameFamily.BlackWhite or GameFamily.Black2White2);
            bool trainerFormes = gen >= 5 || fam is GameFamily.Platinum or GameFamily.HeartGoldSoulSilver;
            // El arreglo de la música de los estáticos solo existe para HeartGold/SoulSilver en inglés.
            bool musicFix = fam == GameFamily.HeartGoldSoulSilver && (_activeRom?.GameCode ?? "").ToUpperInvariant().EndsWith("E");

            if (!megas)
            {
                foreach (var c in new Control[] { ChkBaseStatsFollowMegas, ChkTypesFollowMegas, ChkAbilitiesFollowMegas, ChkSwapStaticMegas, ChkSwapTrainerMegas })
                    Off(c, no("megaevoluciones"));
            }
            if (!totems)
            {
                Off(RadioTotemRandom, no("Pokémon dominantes"), RadioTotemUnchanged); Off(RadioTotemSimilarStrength, no("Pokémon dominantes"), RadioTotemUnchanged);
                Off(RadioAllyRandom, no("Pokémon dominantes"), RadioAllyUnchanged); Off(RadioAllySimilarStrength, no("Pokémon dominantes"), RadioAllyUnchanged);
                Off(RadioAuraRandom, no("Pokémon dominantes"), RadioAuraUnchanged); Off(RadioAuraSameStrength, no("Pokémon dominantes"), RadioAuraUnchanged);
                foreach (var c in new Control[] { ChkRandomizeTotemHeldItems, ChkTotemAllowAltFormes, ChkTotemLevelsModified, SliderTotemLevelModifier })
                    Off(c, no("Pokémon dominantes"));
            }
            if (!tutors)
            {
                Off(RadioTutorsRandom, no("tutores de movimientos"), RadioTutorsUnchanged);
                Off(RadioTutorsCompatPreferType, no("tutores de movimientos"), RadioTutorsCompatUnchanged);
                Off(RadioTutorsCompatFull, no("tutores de movimientos"), RadioTutorsCompatUnchanged);
                foreach (var c in new Control[] { ChkKeepFieldMoveTutors, ChkTutorLevelUpMoveSanity, ChkTutorsForceGoodDamaging, SliderTutorsGoodDamaging, ChkBlockBrokenTutorMoves, ChkTutorsCompatFollowEvos })
                    Off(c, no("tutores de movimientos"));
            }
            if (!timeEnc) Off(ChkUseTimeBasedEncounters, no("encuentros distintos según la hora o la estación"));
            if (gen != 5) Off(ChkBalanceShakingGrass, no("hierba que se mueve (solo la 5.ª generación)"));
            if (!starterItems) { Off(ChkStartersHeldItems, no("iniciales con objeto que se pueda cambiar")); Off(ChkBanBadStarterItems, no("iniciales con objeto que se pueda cambiar")); }
            if (gen < 6) { Off(ChkStarterAllowAltFormes, no("iniciales con otras formas")); Off(ChkStaticAllowAltFormes, no("estáticos con otras formas")); }
            if (gen < 5) Off(ChkWildAllowAltFormes, no("salvajes con otras formas"));
            if (!trainerFormes) Off(ChkTrainerAllowAltFormes, no("formas alternativas que sirvan en combate"));
            if (gen < 7)
            {
                Off(ChkEvosAllowAltFormes, no("formas con evoluciones distintas (solo la 7.ª generación)"));
                Off(ChkEvolutionMovesForAll, no("movimientos de evolución (llegaron en la 7.ª generación)"));
                Off(ChkMovesetsBanZAndMaxMoves, no("movimientos Z ni Dinamax"));
                Off(ChkTrainerRandomShiny, no("Pokémon variocolor en los entrenadores (solo la 7.ª generación)"));
            }
            if (gen >= 7)
            {
                Off(ChkFullHMCompat, no("MO"));
                Off(ChkMovesetsBanHMs, no("MO"));
            }
            if (!musicFix)
                Off(ChkCorrectStaticMusic, fam == GameFamily.HeartGoldSoulSilver
                    ? "Solo funciona con HeartGold/SoulSilver en inglés: en otros idiomas no se aplica."
                    : no("el arreglo de la música de los estáticos (solo HeartGold/SoulSilver en inglés)"));
            if (gen < 3)
            {
                Off(RadioAbilitiesRandomize, no("habilidades"), RadioAbilitiesUnchanged);
                Off(RadioPickupRandom, no("la habilidad Recogida"), RadioPickupUnchanged);
                Off(ChkBanBadPickupItems, no("la habilidad Recogida"));
                Off(ChkDoubleBattleMode, no("combates dobles"));
                Off(ChkTrainersBlockEarlyWonderGuard, no("habilidades"));
            }
            if (gen < 4) Off(ChkRandomizeMoveCategory, no("división física/especial de los movimientos"));
            if (gen < 2)
            {
                foreach (var c in new Control[] { ChkRandomizeWildHeldItems, ChkBanBadWildHeldItems, ChkHeldBoss, ChkHeldImportant, ChkHeldRegular, ChkTradesItems })
                    Off(c, no("objetos equipados"));
            }
        }

        // ── 2. Lo que depende de otra opción ───────────────────────────────────────────────
        string needs(string what) => $"Solo se aplica si {what}.";

        // Estadísticas, tipos, habilidades y evoluciones
        if (Is(RadioBaseStatsUnchanged))
            foreach (var c in new Control[] { ChkBaseStatsFollowEvolutions, ChkBaseStatsFollowMegas, ChkAssignEvoStatsRandomly })
                Off(c, needs("las estadísticas base no están en \"Sin cambios\""));
        if (Is(RadioBaseStatsShuffle)) Off(ChkAssignEvoStatsRandomly, needs("las estadísticas base son \"Aleatorio\" (no al barajar)"));
        if (!Is(ChkUpdateBaseStats)) Off(CmbUpdateBaseStatsGen, needs("está marcado \"Actualizar estadísticas base\""));
        if (!Is(ChkStandardizeExpCurves))
        {
            foreach (var c in new Control[] { CmbExpCurve, RadioExpLegendariesSlow, RadioExpStrongLegendariesSlow, RadioExpAllPokemon })
                Off(c, needs("está marcado \"Estandarizar curvas de EXP\""));
        }
        if (Is(RadioTypesUnchanged))
            foreach (var c in new Control[] { ChkTypesFollowMegas, ChkDualTypeOnly })
                Off(c, needs("los tipos no están en \"Sin cambios\""));
        if (!Is(RadioAbilitiesRandomize))
            foreach (var c in new Control[] { ChkAllowWonderGuard, ChkAbilitiesFollowEvolutions, ChkBanTrappingAbilities, ChkWeighDuplicateAbilities,
                                              ChkAbilitiesFollowMegas, ChkBanNegativeAbilities, ChkEnsureTwoAbilities, ChkBanBadAbilities })
                Off(c, needs("las habilidades se aleatorizan"));
        if (Is(RadioEvosUnchanged))
            foreach (var c in new Control[] { ChkEvosSimilarStrength, ChkEvosSameTyping, ChkEvosMaxThreeStages, ChkEvosForceChange, ChkEvosAllowAltFormes })
                Off(c, needs("las evoluciones no están en \"Sin cambios\""));
        if (Is(RadioEvosRandomEveryLevel))
        {
            Off(ChkEvosSimilarStrength, needs("las evoluciones son \"Aleatorio\" (con \"Aleatorio a cada nivel\" no se usa)"));
            Off(ChkEvosMaxThreeStages, needs("las evoluciones son \"Aleatorio\" (con \"Aleatorio a cada nivel\" no se usa)"));
            if (sw)
                foreach (var c in new Control[] { ChkEvosSameTyping, ChkEvosForceChange })
                    Off(c, needs("las evoluciones son \"Aleatorio\" (con \"Aleatorio a cada nivel\" no se usa)"));
        }

        // Iniciales, estáticos e intercambios
        if (Is(RadioStartersUnchanged)) Off(ChkStarterAllowAltFormes, needs("los iniciales no están en \"Sin cambios\""));
        if (!Is(ChkStartersHeldItems)) Off(ChkBanBadStarterItems, needs("está marcado \"Aleatorizar objetos equipados en iniciales\""));
        if (Is(RadioStaticUnchanged))
            foreach (var c in new Control[] { ChkStaticLimit600, ChkLimitMainGameLegendaries, ChkStaticAllowAltFormes, ChkSwapStaticMegas, ChkCorrectStaticMusic })
                Off(c, needs("los estáticos no están en \"Sin cambios\""));
        if (!Is(ChkStaticLevelModified)) Off(SliderStaticLevelModifier, needs("está marcado \"Modificador porcentual de nivel\""));
        if (Is(RadioTradesUnchanged))
        {
            foreach (var c in sw ? new Control[] { ChkTradesNicknames, ChkTradesOTs } : new Control[] { ChkTradesNicknames, ChkTradesOTs, ChkTradesIVs, ChkTradesItems })
                Off(c, needs("los intercambios no están en \"Sin cambios\""));
        }

        // Movimientos
        bool learnsets = !Is(RadioMovesetsUnchanged) && !Is(RadioMovesetsMetronomeOnly);
        if (!learnsets)
            foreach (var c in new Control[] { ChkStartWithGuaranteedMoves, SliderGuaranteedMoves, ChkBlockBrokenMovesetMoves, ChkMovesetsForceGoodDamaging,
                                              SliderMovesetsGoodDamaging, ChkEvolutionMovesForAll })
                Off(c, needs("los movimientos aprendidos se aleatorizan (no \"Sin cambios\" ni \"Modo Sólo Metrónomo\")"));
        if (!Is(ChkStartWithGuaranteedMoves)) Off(SliderGuaranteedMoves, needs("está marcado \"Movimientos garantizados a nivel 1\""));
        if (!Is(ChkMovesetsForceGoodDamaging)) Off(SliderMovesetsGoodDamaging, needs("está marcado \"Forzar % de buenos movimientos de daño\""));
        if (!Is(ChkUpdateMoves)) Off(CmbUpdateMovesGen, needs("está marcado \"Actualizar movimientos\""));

        // Entrenadores
        bool trainers = CmbTrainerMode?.SelectedIndex > 0; // el primero es "Sin cambios"
        if (!trainers)
        {
            var list = new List<Control> { ChkTrainersSimilarStrength, ChkWeightTypesByPokemon, ChkTrainersBlockLegendaries, ChkTrainersBlockEarlyWonderGuard,
                                           ChkTrainerAllowAltFormes, ChkSwapTrainerMegas, ChkPokemonLeagueUnique, CmbE4UniqueNumber };
            if (!sw) list.Add(ChkTrainerRandomShiny);
            foreach (var c in list) Off(c, needs("los entrenadores no están en \"Sin cambios\""));
        }
        if (!Is(ChkPokemonLeagueUnique)) Off(CmbE4UniqueNumber, needs("está marcado \"La Liga Pokémon tiene Pokémon únicos\""));
        bool startersChanged = !Is(RadioStartersUnchanged);
        if (sw ? !startersChanged : !(trainers || startersChanged))
            Off(ChkRivalCarriesStarter, needs(sw ? "los iniciales no están en \"Sin cambios\"" : "cambian los iniciales o los entrenadores"));
        if (!Is(ChkHeldBoss) && !Is(ChkHeldImportant) && !Is(ChkHeldRegular))
            foreach (var c in new Control[] { ChkHeldConsumableOnly, ChkSensibleItemsOnly, ChkHeldHighestLevelOnly })
                Off(c, needs("se da objeto a algún tipo de entrenador"));
        if (!Is(ChkAddBossPk)) Off(CmbAddBossPk, needs("está marcada la casilla de al lado"));
        if (!Is(ChkAddImportantPk)) Off(CmbAddImportantPk, needs("está marcada la casilla de al lado"));
        if (!Is(ChkAddRegularPk)) Off(CmbAddRegularPk, needs("está marcada la casilla de al lado"));
        if (!Is(ChkTrainersForceFullyEvolved)) Off(SliderForceFullyEvolved, needs("está marcado \"Forzar evolución completa al nivel\""));
        if (!Is(ChkTrainersLevelModified)) Off(SliderTrainerLevelModifier, needs("está marcado \"Modificador porcentual de nivel\""));
        if (Is(RadioTotemUnchanged) && Is(RadioAllyUnchanged) && Is(RadioAuraUnchanged))
            Off(ChkTotemAllowAltFormes, needs("se cambian los dominantes, sus aliados o sus auras"));
        if (!Is(ChkTotemLevelsModified)) Off(SliderTotemLevelModifier, needs("está marcado \"Modificador porcentual de nivel\""));

        // Salvajes
        if (Is(RadioWildUnchanged))
        {
            foreach (var r in new[] { RadioWildRestrSimilarStrength, RadioWildRestrCatchEmAll, RadioWildRestrTypeTheme })
                Off(r, needs("los salvajes no están en \"Sin cambios\""), RadioWildRestrNone);
            foreach (var c in new Control[] { ChkUseTimeBasedEncounters, ChkBlockWildLegendaries, ChkBalanceShakingGrass, ChkWildAllowAltFormes })
                Off(c, needs("los salvajes no están en \"Sin cambios\""));
        }
        if (!Is(ChkRandomizeWildHeldItems)) Off(ChkBanBadWildHeldItems, needs("está marcado \"Aleatorizar objetos equipados\""));
        if (!Is(ChkUseMinimumCatchRate)) Off(SliderCatchRate, needs("está marcado \"Fijar ratio mínimo de captura\""));
        if (!Is(ChkWildLevelsModified)) Off(SliderWildLevelsModifier, needs("está marcado \"Modificador porcentual de nivel\""));

        // MT y tutores
        bool tmMoves = Is(RadioTmsRandom) && !Is(RadioMovesetsMetronomeOnly);
        if (!tmMoves)
            foreach (var c in new Control[] { ChkKeepFieldMoveTMs, ChkTmsForceGoodDamaging, SliderTmsGoodDamaging, ChkBlockBrokenTMMoves })
                Off(c, needs("los movimientos de las MT se aleatorizan"));
        if (!Is(ChkTmsForceGoodDamaging)) Off(SliderTmsGoodDamaging, needs("está marcado \"Forzar % de buenos movimientos de daño\""));
        bool tmCompatRandom = Is(RadioTmsCompatPreferType) || Is(RadioTmsCompatCompletelyRandom);
        if (!(tmCompatRandom || (!sw && Is(ChkTmLevelUpMoveSanity))))
            Off(ChkTmsCompatFollowEvos, needs(sw ? "la compatibilidad con MT se aleatoriza" : "la compatibilidad con MT se aleatoriza o está marcada \"Coherencia con subida de nivel\""));
        bool tutorMoves = Is(RadioTutorsRandom) && !Is(RadioMovesetsMetronomeOnly);
        if (!tutorMoves)
            foreach (var c in new Control[] { ChkKeepFieldMoveTutors, ChkTutorsForceGoodDamaging, SliderTutorsGoodDamaging, ChkBlockBrokenTutorMoves })
                Off(c, needs("los movimientos de los tutores se aleatorizan"));
        if (!Is(ChkTutorsForceGoodDamaging)) Off(SliderTutorsGoodDamaging, needs("está marcado \"Forzar % de buenos movimientos de daño\""));
        bool tutorCompatRandom = Is(RadioTutorsCompatPreferType);
        if (!(tutorCompatRandom || (!sw && Is(ChkTutorLevelUpMoveSanity))))
            Off(ChkTutorsCompatFollowEvos, needs(sw ? "la compatibilidad con tutores se aleatoriza" : "la compatibilidad con tutores se aleatoriza o está marcada \"Coherencia con subida de nivel\""));

        // Objetos
        bool fieldRandom = Is(RadioFieldItemsRandom) || Is(RadioFieldItemsRandomEven);
        if (!fieldRandom) Off(ChkBanBadFieldItems, needs("los objetos del suelo son \"Aleatorio\" (al barajar no se usa)"));
        if (!Is(RadioPickupRandom)) Off(ChkBanBadPickupItems, needs("los objetos de Recogida se aleatorizan"));
        bool shopRandom = Is(RadioShopItemsRandom);
        foreach (var c in new Control[] { ChkBanOPShopItems, ChkBanBadShopItems, ChkBanRegularShopItems })
            if (!shopRandom) Off(c, needs("las tiendas son \"Aleatorio\" (al barajar no se usa)"));
        if (!sw && !shopRandom)
            foreach (var c in new Control[] { ChkGuaranteeEvoItems, ChkGuaranteeXItems })
                Off(c, needs("las tiendas son \"Aleatorio\""));
        if (!shopRandom && !fieldRandom) Off(ChkBalanceShopPrices, needs("las tiendas o los objetos del suelo son \"Aleatorio\""));

        // Modo Carrera: sin registro de cambios.
        if (_isRaceMode) Off(ChkMakeLog, "Modo Carrera: no se crea el registro de cambios, para que nadie pueda mirar qué ha salido.");

        return (reasons, fallbacks);
    }
}
