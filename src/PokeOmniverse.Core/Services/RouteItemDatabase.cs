using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

/// <summary>
/// Objetos de suelo "vanilla" por ruta (nombre, pista de ubicación y SlotId de PokeRandoZX).
/// Los datos están en Resources/route_items.json. Los SlotId son específicos de cada juego,
/// así que cada tabla solo se aplica a los juegos de los que se sacó.
/// </summary>
public static class RouteItemDatabase
{
    private class RouteItemTemplate
    {
        public int SlotId { get; set; }
        public int VanillaItemId { get; set; }
        public string VanillaName { get; set; } = string.Empty;
        public bool IsTm { get; set; }
        public bool IsHidden { get; set; }
        public string Hint { get; set; } = string.Empty;
    }

    private const string ResourceName = "PokeOmniverse.Core.Resources.route_items.json";

    public const string KalosXy = "Kalos_XY";
    public const string HoennOras = "Hoenn_ORAS";
    public const string UnovaB2W2 = "Unova_B2W2";

    private static readonly Lazy<Dictionary<string, Dictionary<string, List<RouteItemTemplate>>>> _tables = new(Load);

    private static Dictionary<string, Dictionary<string, List<RouteItemTemplate>>> Load()
    {
        var result = new Dictionary<string, Dictionary<string, List<RouteItemTemplate>>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"No se encontró el recurso {ResourceName}");
            var raw = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, List<RouteItemTemplate>>>>(stream);
            if (raw != null)
            {
                foreach (var region in raw)
                    result[region.Key] = new Dictionary<string, List<RouteItemTemplate>>(region.Value, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("ROUTE_ITEMS", $"No se pudo cargar la base de datos de objetos por ruta: {ex.Message}");
        }
        return result;
    }

    /// <summary>
    /// Devuelve qué tabla de objetos corresponde a un código de juego de PokeRandoZX, o null si no hay datos.
    /// X = EKJA, Y = EK2A, Rubí Omega = ECRA, Zafiro Alfa = ECLA, Negro 2 = IRE*, Blanco 2 = IRD*.
    /// </summary>
    public static string? ResolveTable(string? gameCode, string? gameName = null)
    {
        string upper = (gameCode ?? string.Empty).ToUpperInvariant();
        if (upper.Contains("EKJA") || upper.Contains("EK2A")) return KalosXy;
        if (upper.Contains("ECRA") || upper.Contains("ECLA")) return HoennOras;
        if (upper.StartsWith("IRE") || upper.StartsWith("IRD")) return UnovaB2W2;

        // Respaldo por nombre del juego (por si el código no viene de PokeRandoZX).
        string name = (gameName ?? string.Empty).ToUpperInvariant();
        if (name.Contains("POKEMON X") || name.Contains("POKEMON Y") || upper.Contains("POKEMON_X") || upper.Contains("POKEMON_Y")) return KalosXy;
        if (name.Contains("OMEGA RUBY") || name.Contains("ALPHA SAPPHIRE") || name.Contains("RUBÍ OMEGA") || name.Contains("ZAFIRO ALFA")) return HoennOras;
        if (name.Contains("BLACK 2") || name.Contains("WHITE 2") || name.Contains("NEGRO 2") || name.Contains("BLANCO 2")) return UnovaB2W2;
        return null;
    }

    /// <summary>Número de rutas con objetos en una tabla (0 si no existe). Para tests y diagnóstico.</summary>
    public static int RouteCount(string table) => _tables.Value.TryGetValue(table, out var t) ? t.Count : 0;

    /// <summary>
    /// Asigna los objetos leídos de la ROM a las rutas cuyo nombre original (el de PokeRandoZX) corresponde a su zona.
    /// Las zonas con objetos pero sin encuentros salvajes se añaden como rutas nuevas sin encuentros.
    /// </summary>
    private static void MapFromRomLocations(RomAnalysisResult result, Func<string, string> localizeZoneName)
    {
        foreach (var route in result.Routes) route.Items.Clear();

        // Un RomRouteItem por objeto, compartido entre todas las rutas de su zona (así una edición se ve en todas).
        var byLocation = new Dictionary<string, List<(RomLocatedItem Src, RomRouteItem Item)>>(StringComparer.OrdinalIgnoreCase);
        var localNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        const string OtherLocations = "Otras ubicaciones";

        foreach (var li in result.ItemLocations)
        {
            if (li.Unused) continue;

            var item = new RomRouteItem
            {
                SlotId = li.Tm ? -1 - Math.Max(li.TmSlot, 0) : li.RegularSlot,
                ItemId = li.ItemId,
                Name = li.Name,
                VanillaItemId = li.ItemId,
                VanillaName = li.Name,
                IsTm = li.Tm,
                IsHidden = li.Hidden,
                Hint = li.BerryPile ? "Montón de bayas" : string.Join(" / ", li.LocalLocations.Count > 0 ? li.LocalLocations : li.Locations)
            };

            var locations = li.Locations.Count > 0 ? li.Locations : new List<string> { OtherLocations };
            for (int i = 0; i < locations.Count; i++)
            {
                string loc = locations[i];
                if (!byLocation.TryGetValue(loc, out var list))
                {
                    list = new List<(RomLocatedItem, RomRouteItem)>();
                    byLocation[loc] = list;
                }
                list.Add((li, item));
                if (!localNames.ContainsKey(loc) && i < li.LocalLocations.Count)
                    localNames[loc] = li.LocalLocations[i];
            }
        }

        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var route in result.Routes)
        {
            string original = string.IsNullOrEmpty(route.OriginalName) ? route.Name : route.OriginalName;
            foreach (var kv in byLocation)
            {
                if (!RouteBelongsToLocation(original, kv.Key)) continue;
                matched.Add(kv.Key);
                foreach (var entry in kv.Value)
                {
                    if (!route.Items.Contains(entry.Item)) route.Items.Add(entry.Item);
                }
            }
        }

        int nextId = ItemOnlyRouteIdBase;
        foreach (var kv in byLocation.OrderBy(k => k.Key == OtherLocations ? 1 : 0).ThenBy(k => k.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            if (matched.Contains(kv.Key)) continue;
            string display = localNames.TryGetValue(kv.Key, out var local) ? local : localizeZoneName(kv.Key);
            var route = new RomRoute { Id = nextId++, Name = display, OriginalName = kv.Key };
            foreach (var entry in kv.Value)
            {
                if (!route.Items.Contains(entry.Item)) route.Items.Add(entry.Item);
            }
            result.Routes.Add(route);
        }
    }

    /// <summary>
    /// ¿El conjunto de encuentros de PokeRandoZX <paramref name="routeName"/> pertenece a la zona <paramref name="location"/>?
    /// Formatos: "Ruta 201 Grass/Cave" (Gen 4/5), "Couriway Town Surf" (Gen 6) y "A / B / C, Table 1 (Day)" (Gen 7).
    /// </summary>
    public static bool RouteBelongsToLocation(string routeName, string location)
    {
        if (string.IsNullOrWhiteSpace(routeName) || string.IsNullOrWhiteSpace(location)) return false;
        if (string.Equals(routeName, location, StringComparison.OrdinalIgnoreCase)) return true;

        int table = routeName.IndexOf(", Table", StringComparison.Ordinal);
        if (table >= 0)
        {
            foreach (var part in routeName.Substring(0, table).Split(" / "))
            {
                if (string.Equals(part.Trim(), location, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        return routeName.StartsWith(location + " ", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, List<RouteItemTemplate>>? GetTemplatesForGame(string? gameCode, string? gameName)
    {
        string? table = ResolveTable(gameCode, gameName);
        return table != null && _tables.Value.TryGetValue(table, out var dict) ? dict : null;
    }

    /// <summary>Id a partir del cual se numeran las zonas que solo tienen objetos (sin encuentros salvajes).</summary>
    public const int ItemOnlyRouteIdBase = 100000;

    /// <summary>
    /// Reparte los objetos de suelo entre las rutas. Si la ROM trae la ubicación de cada objeto (item_locations,
    /// Gen 4 a 7) se usa eso; las tablas escritas a mano solo quedan como respaldo si el localizador falla.
    /// </summary>
    public static void MapItemsToRoutes(RomAnalysisResult result, Func<string, string>? localizeZoneName = null)
    {
        if (result == null || result.Routes == null) return;

        if (result.ItemLocations != null && result.ItemLocations.Count > 0)
        {
            MapFromRomLocations(result, localizeZoneName ?? (s => s));
            return;
        }

        if (result.Routes.Count == 0) return;

        var itemTemplateDict = GetTemplatesForGame(result.GameCode, result.GameName);
        if (itemTemplateDict == null)
        {
            // No hay datos de objetos para este juego: mejor no mostrar nada que mostrar los de otra región.
            foreach (var route in result.Routes) route.Items.Clear();
            return;
        }

        // Pre-index extracted field items by slot_id for instant O(1) lookup
        var fieldItemsBySlot = new Dictionary<int, RomFieldItem>();
        if (result.FieldItems != null)
        {
            foreach (var fi in result.FieldItems)
            {
                fieldItemsBySlot[fi.SlotId] = fi;
            }
        }

        var fieldTmsBySlot = new Dictionary<int, RomFieldTm>();
        if (result.FieldTms != null)
        {
            foreach (var ftm in result.FieldTms)
            {
                fieldTmsBySlot[ftm.SlotId] = ftm;
            }
        }

        foreach (var route in result.Routes)
        {
            route.Items.Clear();

            string rName = route.Name ?? string.Empty;
            string rOrigName = route.OriginalName ?? string.Empty;

            // Find matching route key in template dictionary (check longer keys first, e.g. "Ruta 22" before "Ruta 2")
            List<RouteItemTemplate>? matchedTemplates = null;
            foreach (var kvp in itemTemplateDict.OrderByDescending(k => k.Key.Length))
            {
                string keyEs = kvp.Key;
                string keyEn = kvp.Key.Replace("Ruta", "Route", StringComparison.OrdinalIgnoreCase);

                string pattern = $@"\b({System.Text.RegularExpressions.Regex.Escape(keyEs)}|{System.Text.RegularExpressions.Regex.Escape(keyEn)})\b";
                if (System.Text.RegularExpressions.Regex.IsMatch(rName, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                    System.Text.RegularExpressions.Regex.IsMatch(rOrigName, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                {
                    matchedTemplates = kvp.Value;
                    break;
                }
            }

            if (matchedTemplates != null)
            {
                foreach (var tmpl in matchedTemplates)
                {
                    var item = new RomRouteItem
                    {
                        SlotId = tmpl.SlotId,
                        ItemId = tmpl.VanillaItemId,
                        Name = tmpl.VanillaName,
                        VanillaItemId = tmpl.VanillaItemId,
                        VanillaName = tmpl.VanillaName,
                        IsTm = tmpl.IsTm,
                        IsHidden = tmpl.IsHidden,
                        Hint = tmpl.Hint
                    };

                    // If template is TM, prioritize resolving from fieldTmsBySlot
                    if (tmpl.IsTm && fieldTmsBySlot.TryGetValue(tmpl.SlotId, out var realTm))
                    {
                        item.ItemId = realTm.TmItemId > 0 ? realTm.TmItemId : tmpl.VanillaItemId;
                        item.Name = !string.IsNullOrEmpty(realTm.DisplayName) ? realTm.DisplayName : (!string.IsNullOrEmpty(realTm.MoveName) ? $"MT{realTm.TmNumber:D2} ({realTm.MoveName})" : realTm.FormattedTitle);
                        item.IsTm = true;
                    }
                    else if (fieldItemsBySlot.TryGetValue(tmpl.SlotId, out var realItem))
                    {
                        item.ItemId = realItem.ItemId;
                        item.Name = realItem.Name;
                        if (realItem.IsTm) item.IsTm = true;
                        if (realItem.IsHidden) item.IsHidden = true;
                    }

                    route.Items.Add(item);
                }
            }
        }
    }
}
