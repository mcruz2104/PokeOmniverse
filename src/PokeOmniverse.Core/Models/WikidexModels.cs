#nullable enable
using System.Text.Json.Serialization;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.Core.Models;

public class WikidexMoveEntry
{
    public int Level { get; set; }
    public string LevelDisplay => Level == 0 ? LocalizationService.Pick("Evolución", "Evolution") : (Level == 1 ? LocalizationService.Pick("Inicio", "Start") : $"{LocalizationService.Pick("Nv.", "Lv.")} {Level}");
    public int MoveId { get; set; }
    public string MoveName { get; set; } = string.Empty;
    public string MoveNameEn { get; set; } = string.Empty;
    public string DisplayName => LocalizationService.Pick(MoveName, string.IsNullOrEmpty(MoveNameEn) ? MoveName : MoveNameEn);
    public string MoveType { get; set; } = "Normal";
    public string MoveTypeEs { get; set; } = "Normal";
    public string MoveTypeColor { get; set; } = "#9FA19F";
    public string Category { get; set; } = "Status"; // "Physical", "Special", "Status"
    public string CategoryEs => Category switch
    {
        "Physical" => "Físico",
        "Special" => "Especial",
        _ => "Estado"
    };
    public string CategoryIcon => Category switch
    {
        "Physical" => LocalizationService.Pick("💥 Físico", "💥 Physical"),
        "Special" => LocalizationService.Pick("🔮 Especial", "🔮 Special"),
        _ => LocalizationService.Pick("🛡️ Estado", "🛡️ Status")
    };
    public int Power { get; set; }
    public string PowerDisplay => Power > 0 ? Power.ToString() : "—";
    public int Accuracy { get; set; }
    public string AccuracyDisplay => Accuracy > 0 ? $"{Accuracy}%" : "—";
    public int PP { get; set; }
}

public class WikidexEvolutionNode
{
    public int SpeciesId { get; set; }
    public string FormattedId => $"#{SpeciesId:D3}";
    public string SpeciesName { get; set; } = string.Empty;
    public string SpeciesNameEn { get; set; } = string.Empty;
    public string SpriteUrl => SpriteCacheService.GetPokemonSpriteUrl(SpeciesId);
    public string MethodDescription { get; set; } = string.Empty;
    public string MethodDescriptionEn { get; set; } = string.Empty;
    public string MethodDisplay => LocalizationService.Pick(MethodDescription, string.IsNullOrEmpty(MethodDescriptionEn) ? MethodDescription : MethodDescriptionEn);
    public string DisplayName => LocalizationService.Pick(SpeciesName, string.IsNullOrEmpty(SpeciesNameEn) ? SpeciesName : SpeciesNameEn);
    public bool IsCurrent { get; set; }
}

public class WikidexAbilityEntry
{
    public int AbilityId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NameEs { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string SlotLabel { get; set; } = "Habilidad 1";
    public string SlotLabelEn { get; set; } = "Ability 1";
    public string SlotDisplay => LocalizationService.Pick(SlotLabel, SlotLabelEn);
    public string DisplayName => LocalizationService.Pick(NameEs, string.IsNullOrEmpty(NameEn) ? NameEs : NameEn);
    public bool IsHidden { get; set; }
}

public class WikidexTypeMatchup
{
    public string TypeName { get; set; } = string.Empty;
    public string TypeNameEs { get; set; } = string.Empty;
    public string TypeColor { get; set; } = "#334155";
    public double Multiplier { get; set; }
    public string MultiplierDisplay => Multiplier switch
    {
        4.0 => "×4",
        2.0 => "×2",
        1.0 => "×1",
        0.5 => "×½",
        0.25 => "×¼",
        0.0 => "×0",
        _ => $"×{Multiplier:0.##}"
    };
    public string BadgeBgColor => Multiplier switch
    {
        >= 4.0 => "#dc2626",
        >= 2.0 => "#ea580c",
        1.0 => "#334155",
        0.5 => "#16a34a",
        0.25 => "#059669",
        0.0 => "#1e1b4b",
        _ => "#334155"
    };
}

public class WikidexTypeMatchupsGroup
{
    public List<WikidexTypeMatchup> ExtremeWeakness { get; set; } = new(); // x4
    public List<WikidexTypeMatchup> Weakness { get; set; } = new();        // x2
    public List<WikidexTypeMatchup> Normal { get; set; } = new();          // x1
    public List<WikidexTypeMatchup> Resistance { get; set; } = new();      // x0.5
    public List<WikidexTypeMatchup> ExtremeResistance { get; set; } = new(); // x0.25
    public List<WikidexTypeMatchup> Immunity { get; set; } = new();        // x0
    public List<WikidexTypeMatchup> AllTypes { get; set; } = new();

    public bool HasExtremeWeakness => ExtremeWeakness.Count > 0;
    public bool HasWeakness => Weakness.Count > 0;
    public bool HasNormal => Normal.Count > 0;
    public bool HasResistance => Resistance.Count > 0;
    public bool HasExtremeResistance => ExtremeResistance.Count > 0;
    public bool HasImmunity => Immunity.Count > 0;
}

public class WikidexPokemon
{
    public int Id { get; set; }
    public string FormattedId => $"#{Id:D4}";
    public string ShortFormattedId => $"#{Id:D3}";
    public string Name { get; set; } = string.Empty;
    public string NameEs { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string DisplayName => LocalizationService.Pick(NameEs, string.IsNullOrEmpty(NameEn) ? NameEs : NameEn);
    public int Generation { get; set; } = 1;
    public string GenDisplay => $"Gen {Generation}";

    public string Type1 { get; set; } = "Normal";
    public string Type2 { get; set; } = "";
    public string Type1Es { get; set; } = "Normal";
    public string Type2Es { get; set; } = "";
    public string Type1Color { get; set; } = "#9FA19F";
    public string Type2Color { get; set; } = "#334155";
    public bool HasType2 => !string.IsNullOrWhiteSpace(Type2) && !Type2.Equals("None", StringComparison.OrdinalIgnoreCase) && !Type2.Equals(Type1, StringComparison.OrdinalIgnoreCase);
    public string TypesDisplay => HasType2 ? $"{Type1Es} / {Type2Es}" : Type1Es;

    // Stats
    public int Hp { get; set; }
    public int Atk { get; set; }
    public int Def { get; set; }
    public int SpA { get; set; }
    public int SpD { get; set; }
    public int Spe { get; set; }
    public int Bst => Hp + Atk + Def + SpA + SpD + Spe;

    public string HpColor => GetStatColor(Hp);
    public string AtkColor => GetStatColor(Atk);
    public string DefColor => GetStatColor(Def);
    public string SpAColor => GetStatColor(SpA);
    public string SpDColor => GetStatColor(SpD);
    public string SpeColor => GetStatColor(Spe);

    public double HpPercent => Math.Min(100.0, (Hp / 255.0) * 100.0);
    public double AtkPercent => Math.Min(100.0, (Atk / 255.0) * 100.0);
    public double DefPercent => Math.Min(100.0, (Def / 255.0) * 100.0);
    public double SpAPercent => Math.Min(100.0, (SpA / 255.0) * 100.0);
    public double SpDPercent => Math.Min(100.0, (SpD / 255.0) * 100.0);
    public double SpePercent => Math.Min(100.0, (Spe / 255.0) * 100.0);

    // Physical & Catch Info
    public double HeightM { get; set; }
    public string HeightDisplay => $"{HeightM:0.0} m";
    public double WeightKg { get; set; }
    public string WeightDisplay => $"{WeightKg:0.0} kg";
    public int GenderRatio { get; set; }
    public string GenderDisplay => GenderRatio switch
    {
        255 => "Sin género",
        254 => "100% ♀",
        0 => "100% ♂",
        31 => "87.5% ♂ / 12.5% ♀",
        63 => "75% ♂ / 25% ♀",
        127 => "50% ♂ / 50% ♀",
        191 => "25% ♂ / 75% ♀",
        225 => "12.5% ♂ / 87.5% ♀",
        _ => "Variable"
    };

    public int CatchRate { get; set; }
    public string CatchRateDisplay => $"{CatchRate} ({Math.Round((CatchRate / 255.0) * 100, 1)}%)";
    public int BaseExp { get; set; }

    public string EggGroup1 { get; set; } = "Ninguno";
    public string EggGroup2 { get; set; } = "";
    public string EggGroupsDisplay => string.IsNullOrWhiteSpace(EggGroup2) || EggGroup2 == EggGroup1 || EggGroup2 == "Ninguno"
        ? EggGroup1
        : $"{EggGroup1}, {EggGroup2}";

    public List<WikidexAbilityEntry> Abilities { get; set; } = new();
    public List<WikidexEvolutionNode> Evolutions { get; set; } = new();
    public List<WikidexMoveEntry> Learnset { get; set; } = new();

    public WikidexTypeMatchupsGroup DefensiveMatchups { get; set; } = new();
    public WikidexTypeMatchupsGroup OffensiveMatchups { get; set; } = new();

    public string SpriteUrl => SpriteCacheService.GetPokemonSpriteUrl(Id);
    public string ArtworkUrl => SpriteCacheService.GetPokemonArtworkUrl(Id);

    public static string GetStatColor(int stat)
    {
        if (stat < 50) return "#ef4444"; // Rojo (muy bajo)
        if (stat < 75) return "#f97316"; // Naranja (bajo)
        if (stat < 100) return "#eab308"; // Amarillo (medio)
        if (stat < 125) return "#84cc16"; // Verde claro (bueno)
        if (stat < 150) return "#10b981"; // Verde esmeralda (muy bueno)
        return "#06b6d4";                // Cian / Épico (>=150)
    }
}
