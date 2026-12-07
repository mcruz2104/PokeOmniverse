using System.Text.Json;

namespace PokeOmniverse.Core.Services;

public class LookupTableService
{
    private static readonly string[] TypesEn = new[]
    {
        "Normal", "Fighting", "Flying", "Poison", "Ground",
        "Rock", "Bug", "Ghost", "Steel", "Fire",
        "Water", "Grass", "Electric", "Psychic", "Ice",
        "Dragon", "Dark", "Fairy", "Stellar"
    };

    private static readonly string[] TypesEs = new[]
    {
        "Normal", "Lucha", "Volador", "Veneno", "Tierra",
        "Roca", "Bicho", "Fantasma", "Acero", "Fuego",
        "Agua", "Planta", "Eléctrico", "Psíquico", "Hielo",
        "Dragón", "Siniestro", "Hada", "Astral"
    };

    private static readonly string[] EggGroupsEn = new[]
    {
        "None", "Monster", "Water 1", "Bug", "Flying", "Field", "Fairy",
        "Grass", "Human-Like", "Water 3", "Mineral", "Amorphous",
        "Water 2", "Ditto", "Dragon", "Undiscovered"
    };

    private static readonly string[] EggGroupsEs = new[]
    {
        "Ninguno", "Monstruo", "Agua 1", "Bicho", "Volador", "Campo", "Hada",
        "Planta", "Humanoide", "Agua 3", "Mineral", "Amorfo",
        "Agua 2", "Ditto", "Dragón", "Desconocido"
    };

    private static readonly string[] GrowthRatesEn = new[]
    {
        "Medium Fast", "Erratic", "Fluctuating", "Medium Slow", "Fast", "Slow"
    };

    private static readonly string[] GrowthRatesEs = new[]
    {
        "Medio Rápido", "Errático", "Fluctuante", "Medio Lento", "Rápido", "Lento"
    };

    private readonly string _cachedJson;

    public LookupTableService()
    {
        // Use PKHeX.Core GameInfo for comprehensive official move/ability/item names!
        var abilityNamesEn = PKHeX.Core.GameInfo.Strings.Ability;
        var moveNamesEn = PKHeX.Core.GameInfo.Strings.Move;
        var itemNamesEn = PKHeX.Core.GameInfo.Strings.Item;

        var dict = new Dictionary<string, object>
        {
            ["types_en"] = TypesEn,
            ["types_es"] = TypesEs,
            ["abilities_en"] = abilityNamesEn,
            ["abilities_es"] = abilityNamesEn, // PKHeX provides standard list
            ["moves_en"] = moveNamesEn,
            ["moves_es"] = moveNamesEn,
            ["items_en"] = itemNamesEn,
            ["items_es"] = itemNamesEn,
            ["growth_rates_en"] = GrowthRatesEn,
            ["growth_rates_es"] = GrowthRatesEs,
            ["egg_groups_en"] = EggGroupsEn,
            ["egg_groups_es"] = EggGroupsEs,
            ["types"] = TypesEn,
            ["abilities"] = abilityNamesEn,
            ["moves"] = moveNamesEn,
            ["items"] = itemNamesEn,
            ["growth_rates"] = GrowthRatesEn,
            ["egg_groups"] = EggGroupsEn,
            ["evo_methods_en"] = new[] { "Level Up", "Trade", "Stone", "Friendship", "Item Day", "Item Night" },
            ["evo_methods_es"] = new[] { "Subir Nivel", "Intercambio", "Piedra", "Amistad", "Objeto Día", "Objeto Noche" }
        };

        _cachedJson = JsonSerializer.Serialize(dict);
    }

    public string GetLookupTablesJson() => _cachedJson;
}
