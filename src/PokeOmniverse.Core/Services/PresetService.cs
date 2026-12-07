using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PokeOmniverse.Core.Services;

public class RandomizerPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsBuiltIn { get; set; }
    public Dictionary<string, string> Properties { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Nombre visible: los presets de fabrica se traducen segun el idioma.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayName => Id switch
    {
        "preset_baseline" => LocalizationService.Instance.GetString("Loc_PresetBaseline"),
        "preset_dualocke" => LocalizationService.Instance.GetString("Loc_PresetDualocke"),
        "preset_chaos" => LocalizationService.Instance.GetString("Loc_PresetChaos"),
        "preset_themed" => LocalizationService.Instance.GetString("Loc_PresetThemed"),
        "preset_race" => LocalizationService.Instance.GetString("Loc_PresetRace"),
        _ => Name
    };

    public override string ToString() => DisplayName;
}

public class PresetService
{
    private static readonly Lazy<PresetService> _instance = new(() => new PresetService());
    public static PresetService Instance => _instance.Value;

    private readonly string _presetsFilePath;
    private readonly List<RandomizerPreset> _presets = new();
    private readonly object _lock = new();

    private PresetService()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string folder = Path.Combine(localAppData, "PokeOmniverse");
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }
        _presetsFilePath = Path.Combine(folder, "presets.json");

        // Portable discovery: if localAppData presets.json does not exist, check AppContext.BaseDirectory
        string appDirPresets = Path.Combine(AppContext.BaseDirectory, "presets.json");
        if (!File.Exists(_presetsFilePath) && File.Exists(appDirPresets))
        {
            try
            {
                File.Copy(appDirPresets, _presetsFilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Error copying portable presets: " + ex.Message);
            }
        }

        LoadPresets();
    }

    public IReadOnlyList<RandomizerPreset> GetPresets()
    {
        lock (_lock)
        {
            return _presets.ToArray();
        }
    }

    public RandomizerPreset? GetPreset(string id)
    {
        lock (_lock)
        {
            return _presets.Find(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
    }

    public RandomizerPreset CreatePreset(string name, Dictionary<string, string> properties, string? description = null)
    {
        lock (_lock)
        {
            var preset = new RandomizerPreset
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name.Trim(),
                Description = description,
                IsBuiltIn = false,
                Properties = new Dictionary<string, string>(properties, StringComparer.OrdinalIgnoreCase)
            };
            _presets.Add(preset);
            SavePresetsToFile();
            return preset;
        }
    }

    public bool UpdatePreset(string id, Dictionary<string, string> properties, string? newName = null)
    {
        lock (_lock)
        {
            var preset = _presets.Find(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (preset == null) return false;

            if (!string.IsNullOrWhiteSpace(newName))
            {
                preset.Name = newName.Trim();
            }
            preset.Properties = new Dictionary<string, string>(properties, StringComparer.OrdinalIgnoreCase);
            SavePresetsToFile();
            return true;
        }
    }

    public bool DeletePreset(string id)
    {
        lock (_lock)
        {
            int index = _presets.FindIndex(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                _presets.RemoveAt(index);
                SavePresetsToFile();
                return true;
            }
            return false;
        }
    }

    private void LoadPresets()
    {
        lock (_lock)
        {
            _presets.Clear();
            if (File.Exists(_presetsFilePath))
            {
                try
                {
                    string json = File.ReadAllText(_presetsFilePath);
                    var loaded = JsonSerializer.Deserialize<List<RandomizerPreset>>(json);
                    if (loaded != null && loaded.Count > 0)
                    {
                        foreach (var p in loaded)
                        {
                            NormalizePresetProperties(p);
                        }
                        _presets.AddRange(loaded);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("Error reading presets: " + ex.Message);
                }
            }

            if (_presets.Count == 0)
            {
                // Seed default built-in presets
                SeedDefaultPresets();
            }

            // Ensure the user's custom "RANDOM" preset is always present
            EnsureRandomPreset();

            SavePresetsToFile();
        }
    }

    private static void NormalizePresetProperties(RandomizerPreset preset)
    {
        if (preset?.Properties == null) return;
        var p = preset.Properties;

        if (p.TryGetValue("smartLevelScalingWild", out var w1) && !p.ContainsKey("wildSmartLevelScaling"))
        {
            p["wildSmartLevelScaling"] = w1;
        }
        else if (p.TryGetValue("wildSmartLevelScaling", out var w2) && !p.ContainsKey("smartLevelScalingWild"))
        {
            p["smartLevelScalingWild"] = w2;
        }

        if (p.TryGetValue("smartLevelScalingTrainers", out var t1) && !p.ContainsKey("trainersSmartLevelScaling"))
        {
            p["trainersSmartLevelScaling"] = t1;
        }
        else if (p.TryGetValue("trainersSmartLevelScaling", out var t2) && !p.ContainsKey("smartLevelScalingTrainers"))
        {
            p["smartLevelScalingTrainers"] = t2;
        }

        if (preset.IsBuiltIn && !preset.Id.Equals("preset_baseline", StringComparison.OrdinalIgnoreCase) && !preset.Id.Equals("preset_chaos", StringComparison.OrdinalIgnoreCase))
        {
            if (!p.ContainsKey("trainersEarlyGameProtection"))
            {
                p["trainersEarlyGameProtection"] = "true";
            }
        }
    }

    private void SavePresetsToFile()
    {
        try
        {
            string json = JsonSerializer.Serialize(_presets, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_presetsFilePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Error saving presets: " + ex.Message);
        }
    }

    private void SeedDefaultPresets()
    {
        _presets.Add(new RandomizerPreset
        {
            Id = "preset_baseline",
            Name = "1. Por Defecto (Baseline / Sin cambios)",
            Description = "ROM original sin modificaciones.",
            IsBuiltIn = true,
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["movesetsMod"] = "UNCHANGED",
                ["movesetsStabPercent"] = "40",
                ["wildPokemonMod"] = "UNCHANGED",
                ["trainersMod"] = "UNCHANGED",
                ["wildSmartLevelScaling"] = "false",
                ["smartLevelScalingWild"] = "false",
                ["trainersSmartLevelScaling"] = "false",
                ["smartLevelScalingTrainers"] = "false",
                ["trainersEarlyGameProtection"] = "false"
            }
        });

        _presets.Add(new RandomizerPreset
        {
            Id = "preset_dualocke",
            Name = "2. Dualocke / Nuzlocke Equilibrado",
            Description = "Ajustes equilibrados para retos Nuzlocke y Dualocke con progresión justa.",
            IsBuiltIn = true,
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["movesetsMod"] = "LOGICAL_SCALED",
                ["movesetsStabPercent"] = "40",
                ["wildPokemonMod"] = "RANDOM",
                ["wildPokemonRestrictionMod"] = "SIMILAR_STRENGTH",
                ["staticPokemonMod"] = "SIMILAR_STRENGTH",
                ["wildSmartLevelScaling"] = "true",
                ["smartLevelScalingWild"] = "true",
                ["trainersMod"] = "TYPE_THEMED_ELITE4_GYMS",
                ["trainersUsePokemonOfSimilarStrength"] = "true",
                ["trainersForceFullyEvolved"] = "true",
                ["trainersForceFullyEvolvedLevel"] = "32",
                ["trainersSmartLevelScaling"] = "true",
                ["smartLevelScalingTrainers"] = "true",
                ["trainersEarlyGameProtection"] = "true",
                ["betterTrainerMovesets"] = "true",
                ["changeImpossibleEvolutions"] = "true",
                ["startWithGuaranteedMoves"] = "true",
                ["guaranteedMoveCount"] = "2"
            }
        });

        _presets.Add(new RandomizerPreset
        {
            Id = "preset_chaos",
            Name = "3. Caos Total (Full Chaos)",
            Description = "Randomización máxima y desenfrenada.",
            IsBuiltIn = true,
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["baseStatsMod"] = "SHUFFLE",
                ["typesMod"] = "COMPLETELY_RANDOM",
                ["abilitiesMod"] = "COMPLETELY_RANDOM",
                ["evolutionsMod"] = "RANDOM",
                ["startersMod"] = "COMPLETELY_RANDOM",
                ["staticPokemonMod"] = "COMPLETELY_RANDOM",
                ["movesetsMod"] = "COMPLETELY_RANDOM",
                ["movesetsStabPercent"] = "20",
                ["trainersMod"] = "RANDOM",
                ["wildPokemonMod"] = "RANDOM",
                ["wildSmartLevelScaling"] = "false",
                ["smartLevelScalingWild"] = "false",
                ["trainersSmartLevelScaling"] = "false",
                ["smartLevelScalingTrainers"] = "false",
                ["trainersEarlyGameProtection"] = "false"
            }
        });

        _presets.Add(new RandomizerPreset
        {
            Id = "preset_themed",
            Name = "4. Líderes de Gimnasio Temáticos",
            Description = "Líderes y Alto Mando con equipos temáticos por tipo.",
            IsBuiltIn = true,
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["trainersMod"] = "TYPE_THEMED_ELITE4_GYMS",
                ["trainersUsePokemonOfSimilarStrength"] = "true",
                ["trainersForceFullyEvolved"] = "true",
                ["trainersForceFullyEvolvedLevel"] = "32",
                ["trainersSmartLevelScaling"] = "true",
                ["smartLevelScalingTrainers"] = "true",
                ["wildSmartLevelScaling"] = "true",
                ["smartLevelScalingWild"] = "true",
                ["trainersEarlyGameProtection"] = "true",
                ["movesetsMod"] = "LOGICAL_SCALED",
                ["movesetsStabPercent"] = "40"
            }
        });

        _presets.Add(new RandomizerPreset
        {
            Id = "preset_race",
            Name = "5. Modo Carrera (Anti-Cheat)",
            Description = "Ajustes optimizados para speedruns y carreras con progresión limpia.",
            IsBuiltIn = true,
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["changeImpossibleEvolutions"] = "true",
                ["makeEvolutionsEasier"] = "true",
                ["movesetsMod"] = "LOGICAL_SCALED",
                ["movesetsStabPercent"] = "50",
                ["wildSmartLevelScaling"] = "true",
                ["smartLevelScalingWild"] = "true",
                ["trainersSmartLevelScaling"] = "true",
                ["smartLevelScalingTrainers"] = "true",
                ["trainersEarlyGameProtection"] = "true",
                ["trainersForceFullyEvolved"] = "true",
                ["trainersForceFullyEvolvedLevel"] = "35"
            }
        });

        _presets.Add(CreateRandomPreset());
    }

    private void EnsureRandomPreset()
    {
        if (!_presets.Any(p => p.Name.Equals("RANDOM", StringComparison.OrdinalIgnoreCase)))
        {
            _presets.Add(CreateRandomPreset());
        }
    }

    public static RandomizerPreset CreateRandomPreset()
    {
        return new RandomizerPreset
        {
            Id = "744ac26eab024a9681c631d3261a4d69",
            Name = "RANDOM",
            Description = "Configuración personalizada RANDOM con mapeo de área, escalado inteligente y movimientos garantizados.",
            IsBuiltIn = false,
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["baseStatisticsMod"] = "UNCHANGED",
                ["baseStatsFollowEvolutions"] = "false",
                ["baseStatsFollowMegaEvolutions"] = "false",
                ["assignEvoStatsRandomly"] = "false",
                ["updateBaseStats"] = "true",
                ["updateBaseStatsToGeneration"] = "8",
                ["standardizeEXPCurves"] = "false",
                ["selectedEXPCurve"] = "Medium Fast",
                ["expCurveMod"] = "LEGENDARIES",
                ["typesMod"] = "UNCHANGED",
                ["typesFollowMegaEvolutions"] = "false",
                ["dualTypeOnly"] = "false",
                ["abilitiesMod"] = "RANDOMIZE",
                ["allowWonderGuard"] = "false",
                ["abilitiesFollowEvolutions"] = "false",
                ["banTrappingAbilities"] = "false",
                ["weighDuplicateAbilitiesTogether"] = "false",
                ["abilitiesFollowMegaEvolutions"] = "false",
                ["banNegativeAbilities"] = "false",
                ["ensureTwoAbilities"] = "true",
                ["banBadAbilities"] = "false",
                ["evolutionsMod"] = "UNCHANGED",
                ["evosSimilarStrength"] = "false",
                ["evosSameTyping"] = "false",
                ["evosMaxThreeStages"] = "false",
                ["evosForceChange"] = "false",
                ["evosAllowAltFormes"] = "false",
                ["changeImpossibleEvolutions"] = "true",
                ["makeEvolutionsEasier"] = "true",
                ["removeTimeBasedEvolutions"] = "true",
                ["startersMod"] = "RANDOM_WITH_TWO_EVOLUTIONS",
                ["customStarters"] = "1,4,7",
                ["randomizeStartersHeldItems"] = "true",
                ["banBadRandomStarterHeldItems"] = "true",
                ["allowStarterAltFormes"] = "false",
                ["staticPokemonMod"] = "RANDOM_MATCHING",
                ["limit600"] = "true",
                ["limitMainGameLegendaries"] = "false",
                ["allowStaticAltFormes"] = "true",
                ["swapStaticMegaEvos"] = "false",
                ["correctStaticMusic"] = "true",
                ["staticLevelModified"] = "false",
                ["staticLevelModifier"] = "0",
                ["inGameTradesMod"] = "RANDOMIZE_GIVEN_AND_REQUESTED",
                ["randomizeInGameTradesNicknames"] = "true",
                ["randomizeInGameTradesOTs"] = "false",
                ["randomizeInGameTradesIVs"] = "false",
                ["randomizeInGameTradesItems"] = "true",
                ["randomizeMovePowers"] = "false",
                ["randomizeMoveAccuracies"] = "false",
                ["randomizeMovePPs"] = "false",
                ["randomizeMoveTypes"] = "false",
                ["randomizeMoveCategory"] = "false",
                ["updateMoves"] = "true",
                ["updateMovesToGeneration"] = "8",
                ["movesetsMod"] = "LOGICAL_SCALED",
                ["startWithGuaranteedMoves"] = "true",
                ["guaranteedMoveCount"] = "2",
                ["reorderDamagingMoves"] = "false",
                ["blockBrokenMovesetMoves"] = "false",
                ["movesetsForceGoodDamaging"] = "false",
                ["movesetsGoodDamagingPercent"] = "0",
                ["movesetsStabPercent"] = "40",
                ["evolutionMovesForAll"] = "false",
                ["movesetsBanZAndMaxMoves"] = "true",
                ["movesetsBanHMs"] = "true",
                ["trainersMod"] = "RANDOM",
                ["doubleBattleMode"] = "false",
                ["betterTrainerMovesets"] = "false",
                ["additionalBossTrainerPokemon"] = "5",
                ["additionalImportantTrainerPokemon"] = "5",
                ["additionalRegularTrainerPokemon"] = "0",
                ["randomizeHeldItemsForBossTrainerPokemon"] = "true",
                ["randomizeHeldItemsForImportantTrainerPokemon"] = "true",
                ["randomizeHeldItemsForRegularTrainerPokemon"] = "true",
                ["consumableItemsOnlyForTrainerPokemon"] = "false",
                ["sensibleItemsOnlyForTrainerPokemon"] = "true",
                ["highestLevelOnlyGetsItemsForTrainerPokemon"] = "false",
                ["rivalCarriesStarterThroughout"] = "true",
                ["trainersUsePokemonOfSimilarStrength"] = "true",
                ["trainersMatchTypingDistribution"] = "false",
                ["trainersBlockLegendaries"] = "true",
                ["trainersBlockEarlyWonderGuard"] = "true",
                ["allowTrainerAlternateFormes"] = "true",
                ["swapTrainerMegaEvos"] = "true",
                ["shinyChance"] = "false",
                ["randomizeTrainerNames"] = "false",
                ["randomizeTrainerClassNames"] = "false",
                ["trainersForceFullyEvolved"] = "true",
                ["trainersForceFullyEvolvedLevel"] = "40",
                ["trainersLevelModified"] = "true",
                ["trainersLevelModifier"] = "20",
                ["trainersSmartLevelScaling"] = "true",
                ["smartLevelScalingTrainers"] = "true",
                ["trainersEarlyGameProtection"] = "true",
                ["eliteFourUniquePokemonNumber"] = "0",
                ["totemPokemonMod"] = "SIMILAR_STRENGTH",
                ["allyPokemonMod"] = "SIMILAR_STRENGTH",
                ["auraMod"] = "SAME_STRENGTH",
                ["randomizeTotemHeldItems"] = "false",
                ["allowTotemAltFormes"] = "false",
                ["totemLevelsModified"] = "false",
                ["totemLevelModifier"] = "0",
                ["wildPokemonMod"] = "AREA_MAPPING",
                ["wildPokemonRestrictionMod"] = "SIMILAR_STRENGTH",
                ["useTimeBasedEncounters"] = "false",
                ["blockWildLegendaries"] = "true",
                ["useMinimumCatchRate"] = "false",
                ["minimumCatchRateLevel"] = "1",
                ["randomizeWildPokemonHeldItems"] = "true",
                ["banBadRandomWildPokemonHeldItems"] = "true",
                ["balanceShakingGrass"] = "false",
                ["wildLevelsModified"] = "false",
                ["wildLevelModifier"] = "0",
                ["allowWildAltFormes"] = "true",
                ["wildSmartLevelScaling"] = "true",
                ["smartLevelScalingWild"] = "true",
                ["tmsMod"] = "RANDOM",
                ["keepFieldMoveTMs"] = "false",
                ["tmLevelUpMoveSanity"] = "false",
                ["tmsForceGoodDamaging"] = "false",
                ["tmsGoodDamagingPercent"] = "0",
                ["blockBrokenTMMoves"] = "false",
                ["tmsHmsCompatibilityMod"] = "COMPLETELY_RANDOM",
                ["fullHMCompat"] = "true",
                ["tmsFollowEvolutions"] = "true",
                ["moveTutorMovesMod"] = "RANDOM",
                ["keepFieldMoveTutors"] = "false",
                ["tutorLevelUpMoveSanity"] = "false",
                ["tutorsForceGoodDamaging"] = "false",
                ["tutorsGoodDamagingPercent"] = "0",
                ["blockBrokenTutorMoves"] = "false",
                ["moveTutorsCompatibilityMod"] = "RANDOM_PREFER_TYPE",
                ["tutorFollowEvolutions"] = "false",
                ["fieldItemsMod"] = "RANDOM",
                ["banBadRandomFieldItems"] = "true",
                ["shopItemsMod"] = "RANDOM",
                ["banOPShopItems"] = "false",
                ["banBadRandomShopItems"] = "true",
                ["banRegularShopItems"] = "true",
                ["balanceShopPrices"] = "true",
                ["guaranteeEvolutionItems"] = "true",
                ["guaranteeXItems"] = "false",
                ["pickupItemsMod"] = "RANDOM",
                ["banBadRandomPickupItems"] = "true",
                ["raceMode"] = "false",
                ["currentMiscTweaks"] = "0"
            }
        };
    }
}
