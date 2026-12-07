using System.IO;
using System.Net.Http;

namespace PokeOmniverse.Core.Services;

public static class SpriteCacheService
{
    private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(5) };
    private static readonly string CacheDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "sprites", "pokemon");
    private static readonly string ItemsCacheDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "sprites", "items");

    static SpriteCacheService()
    {
        try
        {
            if (!Directory.Exists(CacheDir)) Directory.CreateDirectory(CacheDir);
            if (!Directory.Exists(ItemsCacheDir)) Directory.CreateDirectory(ItemsCacheDir);
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Warning("SPRITES", $"No se pudo crear la caché de sprites en {CacheDir}: {ex.Message}");
        }
    }

    public static string GetPokemonSpriteUrl(int speciesId, bool isShiny = false)
    {
        if (speciesId <= 0) return string.Empty;

        string suffix = isShiny ? "_shiny" : "";
        string localPath = Path.Combine(CacheDir, $"{speciesId}{suffix}.png");
        if (File.Exists(localPath))
        {
            return localPath;
        }

        // Official 512x512 Pokémon HOME high-resolution renders for crisp, unpixelated visuals
        string remoteUrl = isShiny
            ? $"https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/other/home/shiny/{speciesId}.png"
            : $"https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/other/home/{speciesId}.png";
        _ = CacheRemoteImageAsync(remoteUrl, localPath);
        return remoteUrl;
    }

    public static string GetPokemonIconUrl(int speciesId, bool isShiny = false)
    {
        if (speciesId <= 0) return string.Empty;
        // Return crisp, high-visibility official sprite so Pokémon fills box and party slots
        return GetPokemonSpriteUrl(speciesId, isShiny);
    }

    private static readonly string BoxIconsCacheDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "sprites", "icons_gen8");

    /// <summary>
    /// Icono pixelado de las cajas de Espada/Escudo (68×56), también variocolor, de pokesprite
    /// (las 898 especies; PokeAPI solo tiene las que salen en Espada/Escudo). Para especies
    /// posteriores a Calyrex se usa el render de HOME.
    /// Mostrar con BitmapScalingMode.NearestNeighbor para que no salga borroso.
    /// </summary>
    public static string GetPokemonBoxIconUrl(int speciesId, bool isShiny = false)
    {
        string? slug = PokeSpriteIcons.Slug(speciesId);
        if (slug == null) return GetPokemonSpriteUrl(speciesId, isShiny);

        string kind = isShiny ? "shiny" : "regular";
        string dir = Path.Combine(BoxIconsCacheDir, kind);
        string localPath = Path.Combine(dir, $"{speciesId}.png");
        if (File.Exists(localPath)) return localPath;

        string remoteUrl = $"https://raw.githubusercontent.com/msikma/pokesprite/master/pokemon-gen8/{kind}/{slug}.png";
        try { Directory.CreateDirectory(dir); } catch { /* sin caché: se usa la URL */ }
        _ = CacheRemoteImageAsync(remoteUrl, localPath);
        return remoteUrl;
    }

    private static readonly PKHeX.Core.GameStrings EnStrings = PKHeX.Core.GameInfo.GetStrings("en");

    public static string GetItemSpriteUrl(int itemId, string? englishName = null)
    {
        if (itemId <= 0) return string.Empty;

        string localPath = Path.Combine(ItemsCacheDir, $"{itemId}.png");
        if (File.Exists(localPath))
        {
            return localPath;
        }

        string rawEn = (itemId > 0 && itemId < EnStrings.Item.Count && !string.IsNullOrWhiteSpace(EnStrings.Item[itemId]))
            ? EnStrings.Item[itemId]
            : (englishName ?? string.Empty);

        if (rawEn.StartsWith("TM", StringComparison.OrdinalIgnoreCase))
        {
            rawEn = "tm-normal";
        }
        else if (rawEn.StartsWith("HM", StringComparison.OrdinalIgnoreCase))
        {
            rawEn = "hm-normal";
        }

        string formattedName = string.IsNullOrWhiteSpace(rawEn)
            ? $"item_{itemId}"
            : ItemSlug(rawEn);
        string remoteUrl = $"https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/items/{formattedName}.png";
        _ = CacheRemoteImageAsync(remoteUrl, localPath);
        return remoteUrl;
    }

    /// <summary>Nombre inglés → nombre de archivo de PokeAPI ("Poké Ball" → "poke-ball", "King's Rock" → "kings-rock").</summary>
    private static string ItemSlug(string englishName)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in englishName.Normalize(System.Text.NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if ((c == ' ' || c == '-') && sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().TrimEnd('-');
    }

    public static string GetPokemonArtworkUrl(int speciesId)
    {
        if (speciesId <= 0) return string.Empty;

        string localPath = Path.Combine(CacheDir, $"{speciesId}_art.png");
        if (File.Exists(localPath))
        {
            return localPath;
        }

        string remoteUrl = $"https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/other/official-artwork/{speciesId}.png";
        _ = CacheRemoteImageAsync(remoteUrl, localPath);
        return remoteUrl;
    }

    private static async Task CacheRemoteImageAsync(string remoteUrl, string localPath)
    {
        try
        {
            var bytes = await _httpClient.GetByteArrayAsync(remoteUrl);
            if (bytes.Length > 0)
            {
                await File.WriteAllBytesAsync(localPath, bytes);
            }
        }
        catch
        {
            // Ignore background network caching failures gracefully
        }
    }
}
