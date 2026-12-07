namespace PokeOmniverse.Core.Models;

public static class TypeColors
{
    private static readonly Dictionary<string, (string NameEs, string HexColor)> TypeInfoMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Normal", ("Normal", "#9FA19F") },
        { "Fire", ("Fuego", "#E62829") },
        { "Water", ("Agua", "#2980EF") },
        { "Grass", ("Planta", "#3FA129") },
        { "Electric", ("Eléctrico", "#FAC000") },
        { "Ice", ("Hielo", "#3DCEF3") },
        { "Fighting", ("Lucha", "#FF8000") },
        { "Poison", ("Veneno", "#9141CB") },
        { "Ground", ("Tierra", "#915121") },
        { "Flying", ("Volador", "#81B9EF") },
        { "Psychic", ("Psíquico", "#EF4179") },
        { "Bug", ("Bicho", "#91A119") },
        { "Rock", ("Roca", "#AFA981") },
        { "Ghost", ("Fantasma", "#704170") },
        { "Dragon", ("Dragón", "#5060E1") },
        { "Steel", ("Acero", "#60A1B8") },
        { "Dark", ("Siniestro", "#624D4E") },
        { "Fairy", ("Hada", "#EF70EF") },
        { "None", ("", "#334155") },
        { "", ("", "#334155") }
    };

    public static string GetNameEs(string englishType)
    {
        if (string.IsNullOrWhiteSpace(englishType)) return string.Empty;
        return TypeInfoMap.TryGetValue(englishType.Trim(), out var info) ? info.NameEs : englishType;
    }

    /// <summary>Nombre en inglés de un tipo dado en inglés o en español ("Fuego" → "Fire"); vacío si no es un tipo.</summary>
    public static string GetEnglishName(string? type)
    {
        if (string.IsNullOrWhiteSpace(type)) return string.Empty;
        string clean = type.Trim();
        foreach (var (english, info) in TypeInfoMap)
        {
            if (english.Length == 0 || english == "None") continue;
            if (english.Equals(clean, StringComparison.OrdinalIgnoreCase) || info.NameEs.Equals(clean, StringComparison.OrdinalIgnoreCase))
                return english;
        }
        return string.Empty;
    }

    public static string GetLocalizedName(string englishType, AppLanguage language)
    {
        if (language == AppLanguage.English) return englishType;
        return GetNameEs(englishType);
    }

    public static string GetHexColor(string type)
    {
        if (string.IsNullOrWhiteSpace(type)) return "#334155";
        string clean = type.Trim();
        if (TypeInfoMap.TryGetValue(clean, out var info))
            return info.HexColor;

        // Check if passed in Spanish
        var found = TypeInfoMap.Values.FirstOrDefault(v => v.NameEs.Equals(clean, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(found.HexColor))
            return found.HexColor;

        return "#475569";
    }
}
