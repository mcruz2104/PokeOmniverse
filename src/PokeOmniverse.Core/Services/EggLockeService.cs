using System;
using System.Collections.Generic;
using System.Linq;
using PKHeX.Core;

namespace PokeOmniverse.Core.Services;

public enum EggAbilityMode
{
    TruantWithCapsules, // Habilidad Ausente + Cápsulas en mochila (Para ROMs random en 6ª/7ª gen)
    RandomAbility,      // Habilidad aleatoria de la Pokédex
    BaseGameAbility     // Habilidad de fábrica / original
}

public enum EggMovesMode
{
    TackleOnly,         // Solo movimiento Placaje (Recomendado)
    RandomMoves,        // 1 a 4 movimientos aleatorios
    HatchDefaultMoves   // Movimientos por defecto de huevo
}

public class EggLockeSettings
{
    public List<int> TargetBoxes { get; set; } = new(); // 0-indexed box indices
    public bool OnlyBaseStage { get; set; } = true;
    public bool ExcludeMajorLegendaries { get; set; } = true;
    public bool ExcludeMinorLegendaries { get; set; } = true;
    public HashSet<int> CustomExcludedSpecies { get; set; } = new();

    public EggAbilityMode AbilityMode { get; set; } = EggAbilityMode.TruantWithCapsules;
    public int AbilityCapsulesToInject { get; set; } = 30;

    public EggMovesMode MovesMode { get; set; } = EggMovesMode.TackleOnly;

    public int ShinyRateNumerator { get; set; } = 2;
    public int ShinyRateDenominator { get; set; } = 1000;
    public bool PerfectIvs { get; set; } = false;
    public bool RandomizeHeldItem { get; set; } = false;
    public byte HatchCycles { get; set; } = 1; // 1 cycle = eclosión casi inmediata
    public int? Seed { get; set; } = null;
}

public class EggLockeResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public int TotalEggsGenerated { get; set; }
    public int TotalBoxesFilled { get; set; }
    public int SeedUsed { get; set; }
    public int CapsulesAdded { get; set; }
    public List<string> GeneratedSpeciesNames { get; set; } = new();
}

public class EggLockeService
{
    private static readonly Lazy<EggLockeService> _instance = new(() => new EggLockeService());
    public static EggLockeService Instance => _instance.Value;

    // Major Legendaries (Box legendaries, deities, trio masters)
    public static readonly HashSet<ushort> MajorLegendaries = new()
    {
        (ushort)Species.Mewtwo,
        (ushort)Species.Lugia, (ushort)Species.HoOh,
        (ushort)Species.Kyogre, (ushort)Species.Groudon, (ushort)Species.Rayquaza,
        (ushort)Species.Dialga, (ushort)Species.Palkia, (ushort)Species.Giratina, (ushort)Species.Arceus,
        (ushort)Species.Reshiram, (ushort)Species.Zekrom, (ushort)Species.Kyurem,
        (ushort)Species.Xerneas, (ushort)Species.Yveltal, (ushort)Species.Zygarde,
        (ushort)Species.Cosmog, (ushort)Species.Cosmoem, (ushort)Species.Solgaleo, (ushort)Species.Lunala, (ushort)Species.Necrozma,
        (ushort)Species.Zacian, (ushort)Species.Zamazenta, (ushort)Species.Eternatus, (ushort)Species.Calyrex,
        (ushort)Species.Koraidon, (ushort)Species.Miraidon, (ushort)Species.Terapagos
    };

    // Minor Legendaries, Mythicals and Ultra Beasts
    public static readonly HashSet<ushort> MinorLegendaries = new()
    {
        (ushort)Species.Articuno, (ushort)Species.Zapdos, (ushort)Species.Moltres, (ushort)Species.Mew,
        (ushort)Species.Raikou, (ushort)Species.Entei, (ushort)Species.Suicune, (ushort)Species.Celebi,
        (ushort)Species.Regirock, (ushort)Species.Regice, (ushort)Species.Registeel, (ushort)Species.Latias, (ushort)Species.Latios,
        (ushort)Species.Jirachi, (ushort)Species.Deoxys,
        (ushort)Species.Uxie, (ushort)Species.Mesprit, (ushort)Species.Azelf, (ushort)Species.Heatran,
        (ushort)Species.Regigigas, (ushort)Species.Cresselia, (ushort)Species.Phione, (ushort)Species.Manaphy,
        (ushort)Species.Darkrai, (ushort)Species.Shaymin,
        (ushort)Species.Victini, (ushort)Species.Cobalion, (ushort)Species.Terrakion, (ushort)Species.Virizion,
        (ushort)Species.Tornadus, (ushort)Species.Thundurus, (ushort)Species.Landorus, (ushort)Species.Keldeo,
        (ushort)Species.Meloetta, (ushort)Species.Genesect,
        (ushort)Species.Diancie, (ushort)Species.Hoopa, (ushort)Species.Volcanion,
        (ushort)Species.TypeNull, (ushort)Species.Silvally, (ushort)Species.TapuKoko, (ushort)Species.TapuLele,
        (ushort)Species.TapuBulu, (ushort)Species.TapuFini, (ushort)Species.Nihilego, (ushort)Species.Buzzwole,
        (ushort)Species.Pheromosa, (ushort)Species.Xurkitree, (ushort)Species.Celesteela, (ushort)Species.Kartana,
        (ushort)Species.Guzzlord, (ushort)Species.Poipole, (ushort)Species.Naganadel, (ushort)Species.Stakataka,
        (ushort)Species.Blacephalon, (ushort)Species.Magearna, (ushort)Species.Marshadow, (ushort)Species.Zeraora,
        (ushort)Species.Meltan, (ushort)Species.Melmetal,
        (ushort)Species.Kubfu, (ushort)Species.Urshifu, (ushort)Species.Zarude, (ushort)Species.Regieleki,
        (ushort)Species.Regidrago, (ushort)Species.Glastrier, (ushort)Species.Spectrier, (ushort)Species.Enamorus,
        (ushort)Species.WoChien, (ushort)Species.ChienPao, (ushort)Species.TingLu, (ushort)Species.ChiYu,
        (ushort)Species.Okidogi, (ushort)Species.Munkidori, (ushort)Species.Fezandipiti, (ushort)Species.Ogerpon,
        (ushort)Species.Pecharunt
    };

    public List<ushort> GetAvailableSpecies(SaveFile sav, EggLockeSettings settings)
    {
        var result = new List<ushort>();
        var evoTree = EvolutionTree.GetEvolutionTree(sav.Context);
        int maxSpecies = sav.MaxSpeciesID;

        for (ushort s = 1; s <= maxSpecies; s++)
        {
            if (s == (ushort)Species.MAX_COUNT) continue;
            if (!sav.Personal.IsSpeciesInGame(s)) continue;

            // Base stage filter
            if (settings.OnlyBaseStage)
            {
                var baseSpecies = evoTree.GetBaseSpeciesForm(s, 0).Species;
                if (baseSpecies != s) continue;
            }

            // Legendary filters
            if (settings.ExcludeMajorLegendaries && MajorLegendaries.Contains(s))
                continue;

            if (settings.ExcludeMinorLegendaries && MinorLegendaries.Contains(s))
                continue;

            // Custom excluded species
            if (settings.CustomExcludedSpecies != null && settings.CustomExcludedSpecies.Contains(s))
                continue;

            result.Add(s);
        }

        return result;
    }

    public EggLockeResult GenerateEggs(SaveFile sav, EggLockeSettings settings)
    {
        if (sav == null)
            return new EggLockeResult { Success = false, Message = "No hay ninguna partida guardada cargada." };

        if (settings.TargetBoxes == null || settings.TargetBoxes.Count == 0)
            return new EggLockeResult { Success = false, Message = "Debes seleccionar al menos una caja para rellenar." };

        var validSpecies = GetAvailableSpecies(sav, settings);
        if (validSpecies.Count == 0)
            return new EggLockeResult { Success = false, Message = "No hay ninguna especie disponible con los filtros seleccionados." };

        int seed = settings.Seed ?? new Random().Next();
        var rng = new Random(seed);

        int totalEggs = 0;
        int capsulesAdded = 0;
        var generatedNames = new List<string>();

        ReadOnlySpan<ushort> heldItems = sav.HeldItems;

        foreach (int boxIndex in settings.TargetBoxes)
        {
            if (boxIndex < 0 || boxIndex >= sav.BoxCount) continue;

            for (int slotIndex = 0; slotIndex < sav.BoxSlotCount; slotIndex++)
            {
                ushort chosenSpecies = validSpecies[rng.Next(0, validSpecies.Count)];
                PKM eggPkm = CreateEggPkm(sav, chosenSpecies, rng, settings, heldItems);

                sav.SetBoxSlotAtIndex(eggPkm, boxIndex, slotIndex);
                totalEggs++;

                string spName = SpeciesName.GetSpeciesNameGeneration(chosenSpecies, (int)sav.Language, sav.Generation);
                generatedNames.Add(spName);
            }
        }

        // Handle Ability Capsules injection if selected
        if (settings.AbilityMode == EggAbilityMode.TruantWithCapsules && settings.AbilityCapsulesToInject > 0)
        {
            capsulesAdded = InjectAbilityCapsules(sav, settings.AbilityCapsulesToInject);
        }

        sav.State.Edited = true;
        SystemLogger.Instance.Success("EGGLOCKE", $"Generados {totalEggs} huevos en {settings.TargetBoxes.Count} cajas. Semilla: {seed}");

        return new EggLockeResult
        {
            Success = true,
            Message = $"¡Generación completada con éxito! Se han depositado {totalEggs} huevos aleatorios en las cajas seleccionadas.",
            TotalEggsGenerated = totalEggs,
            TotalBoxesFilled = settings.TargetBoxes.Count,
            SeedUsed = seed,
            CapsulesAdded = capsulesAdded,
            GeneratedSpeciesNames = generatedNames
        };
    }

    private PKM CreateEggPkm(SaveFile sav, ushort species, Random rng, EggLockeSettings settings, ReadOnlySpan<ushort> heldItems)
    {
        PKM pkm = ConvertToEncounterPkm(sav, species);

        // Turn into Egg
        pkm.IsEgg = true;
        pkm.Nickname = SpeciesName.GetSpeciesNameGeneration(0, sav.Language, sav.Generation);
        pkm.IsNicknamed = true;
        pkm.CurrentFriendship = Math.Max((byte)1, settings.HatchCycles);
        pkm.Ball = (byte)Ball.Poke;

        // Egg Location
        SetEggLocation(pkm, sav);

        // Shiny
        if (settings.ShinyRateDenominator > 0 && settings.ShinyRateNumerator > 0)
        {
            bool isShiny = rng.Next(0, settings.ShinyRateDenominator) < settings.ShinyRateNumerator;
            pkm.SetIsShiny(isShiny);
        }
        else
        {
            pkm.SetIsShiny(false);
        }

        // IVs
        if (settings.PerfectIvs)
        {
            pkm.IV_HP = 31;
            pkm.IV_ATK = 31;
            pkm.IV_DEF = 31;
            pkm.IV_SPA = 31;
            pkm.IV_SPD = 31;
            pkm.IV_SPE = 31;
        }
        else
        {
            pkm.IV_HP = rng.Next(0, 32);
            pkm.IV_ATK = rng.Next(0, 32);
            pkm.IV_DEF = rng.Next(0, 32);
            pkm.IV_SPA = rng.Next(0, 32);
            pkm.IV_SPD = rng.Next(0, 32);
            pkm.IV_SPE = rng.Next(0, 32);
        }

        pkm.EV_HP = 0;
        pkm.EV_ATK = 0;
        pkm.EV_DEF = 0;
        pkm.EV_SPA = 0;
        pkm.EV_SPD = 0;
        pkm.EV_SPE = 0;

        // Ability
        switch (settings.AbilityMode)
        {
            case EggAbilityMode.TruantWithCapsules:
                pkm.Ability = (int)Ability.Truant;
                break;
            case EggAbilityMode.RandomAbility:
                pkm.Ability = rng.Next(1, sav.MaxAbilityID + 1);
                break;
            case EggAbilityMode.BaseGameAbility:
            default:
                // Keep ability assigned by EncounterEgg
                break;
        }

        // Moves
        switch (settings.MovesMode)
        {
            case EggMovesMode.TackleOnly:
                pkm.Move1 = (ushort)Move.Tackle;
                pkm.Move2 = 0;
                pkm.Move3 = 0;
                pkm.Move4 = 0;
                pkm.FixMoves();
                break;
            case EggMovesMode.RandomMoves:
                int count = rng.Next(1, 5);
                pkm.Move1 = (ushort)rng.Next(1, sav.MaxMoveID + 1);
                pkm.Move2 = count >= 2 ? (ushort)rng.Next(1, sav.MaxMoveID + 1) : (ushort)0;
                pkm.Move3 = count >= 3 ? (ushort)rng.Next(1, sav.MaxMoveID + 1) : (ushort)0;
                pkm.Move4 = count >= 4 ? (ushort)rng.Next(1, sav.MaxMoveID + 1) : (ushort)0;
                pkm.FixMoves();
                break;
            case EggMovesMode.HatchDefaultMoves:
            default:
                // Keep default moves from encounter
                break;
        }

        // Held Item
        if (settings.RandomizeHeldItem && heldItems.Length > 0 && rng.Next(0, 100) < 50)
        {
            ushort randItem = heldItems[rng.Next(0, heldItems.Length)];
            pkm.ApplyHeldItem(randItem, sav.Context);
        }

        pkm.RefreshChecksum();
        return pkm;
    }

    private static PKM ConvertToEncounterPkm(SaveFile sav, ushort species)
    {
        switch (sav.Generation)
        {
            case 2:
                return new EncounterEgg2(species, sav.Version).ConvertToPKM(sav);
            case 3:
                return new EncounterEgg3(species, sav.Version).ConvertToPKM(sav);
            case 4:
                return new EncounterEgg4(species, sav.Version).ConvertToPKM(sav);
            case 5:
                return new EncounterEgg5(species, 0, sav.Version).ConvertToPKM(sav);
            case 6:
                return new EncounterEgg6(species, 0, sav.Version).ConvertToPKM(sav);
            case 7:
                return new EncounterEgg7(species, 0, sav.Version).ConvertToPKM(sav);
            case 8:
                return new EncounterEgg8(species, 0, sav.Version).ConvertToPKM(sav);
            case 9:
                return new EncounterEgg9(species, 0, sav.Version).ConvertToPKM(sav);
            default:
                var blank = sav.BlankPKM;
                blank.Species = species;
                blank.CurrentLevel = 1;
                return blank;
        }
    }

    private static void SetEggLocation(PKM pkm, SaveFile sav)
    {
        switch (sav.Generation)
        {
            case 2:
            case 3:
                pkm.EggLocation = 0;
                break;
            case 4:
                pkm.EggLocation = Locations.Daycare4;
                break;
            case 5:
            case 6:
                pkm.EggLocation = Locations.Daycare5; // 60002
                break;
            case 7:
                pkm.EggLocation = 60002;
                break;
            case 8:
                pkm.EggLocation = Locations.Daycare8b;
                break;
            default:
                pkm.EggLocation = 0;
                break;
        }
    }

    private static int InjectAbilityCapsules(SaveFile sav, int count)
    {
        try
        {
            int capsuleId = 645; // Standard Ability Capsule in Gen 6+
            var bag = sav.Inventory;
            if (bag == null || bag.Pouches == null) return 0;

            // Find Medicine pouch or Items pouch
            var pouch = bag.Pouches.FirstOrDefault(p => p.Type == InventoryType.Medicine)
                     ?? bag.Pouches.FirstOrDefault(p => p.Type == InventoryType.Items);

            if (pouch == null) return 0;

            // Check if already in pouch
            var existingSlot = pouch.Items.FirstOrDefault(i => i.Index == capsuleId);
            if (existingSlot != null)
            {
                existingSlot.Count = Math.Min(999, existingSlot.Count + count);
            }
            else
            {
                // Find empty slot
                var emptySlot = pouch.Items.FirstOrDefault(i => i.Index == 0);
                if (emptySlot != null)
                {
                    emptySlot.Index = capsuleId;
                    emptySlot.Count = Math.Min(999, count);
                }
                else
                {
                    return 0; // Pouch is completely full
                }
            }

            bag.CopyTo(sav);
            SystemLogger.Instance.Success("EGGLOCKE", $"Inyectadas {count} Cápsulas Habilidad en la bolsa.");
            return count;
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("EGGLOCKE", $"Error al inyectar cápsulas: {ex.Message}");
            return 0;
        }
    }
}
