using System.Text.RegularExpressions;
using pkNX.Game;

namespace PokeOmniverse.SwitchBridge;

/// <summary>
/// Nombre en español de una zona de salvajes de Espada/Escudo. El lugar sale del propio juego
/// (lista de lugares de captura). Las aclaraciones entre paréntesis se reparten: las que distinguen
/// un sitio (nivel alto, Camino Vaporoso…) van al nombre de la ruta; las demás (surf, voladores…)
/// describen la sub-zona.
/// </summary>
public static class ZoneNames
{
    private static readonly Dictionary<string, string> PlaceQualifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Low Level"] = "nivel bajo",
        ["High Level"] = "nivel alto",
        ["Near Station"] = "junto a la estación",
        ["on Steamdrift Way"] = "en el Camino Vaporoso",
        ["in Circhester Bay"] = "en la Bahía de Crampón",
        ["in Outer Spikemuth"] = "en las afueras de Pueblo Puntera",
    };

    private static readonly Dictionary<string, string> AreaQualifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Surfing"] = "surf",
        ["Surfing - River"] = "surf en el río",
        ["Surfing - Ocean"] = "surf en el mar",
        ["Flying"] = "voladores",
        ["Ground"] = "en el suelo",
        ["Beach"] = "playa",
        ["Puddles"] = "charcos",
        ["Garbage"] = "basura",
    };

    public static (string Place, string Area) Get(ulong zone, string[] locations)
    {
        SWSHInfo.Zones.TryGetValue(zone, out var english);
        english ??= "";
        var quals = Regex.Matches(english, @"\(([^)]*)\)").Select(m => m.Groups[1].Value.Trim()).ToList();

        string? place = SWSHInfo.ZoneLocations.TryGetValue(zone, out byte loc) && loc < locations.Length && !string.IsNullOrWhiteSpace(locations[loc])
            ? locations[loc]
            : null;
        place ??= english.Length > 0 ? Regex.Replace(english, @"\s*\([^)]*\)", "").Trim() : $"Zona {zone:X16}";

        var placeQ = quals.Where(PlaceQualifiers.ContainsKey).Select(q => PlaceQualifiers[q]).ToList();
        var areaQ = quals.Where(q => !PlaceQualifiers.ContainsKey(q))
            .Select(q => AreaQualifiers.TryGetValue(q, out var es) ? es : int.TryParse(q, out _) ? $"grupo {q}" : q)
            .ToList();

        if (placeQ.Count > 0) place += $" ({string.Join(", ", placeQ)})";
        return (place, string.Join(", ", areaQ));
    }
}
