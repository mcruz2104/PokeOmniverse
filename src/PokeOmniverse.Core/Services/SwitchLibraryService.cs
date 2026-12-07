using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PokeOmniverse.Core.Services;

/// <summary>Una NSP/XCI identificada (lo devuelve el puente con el comando identify).</summary>
public sealed class SwitchContentInfo
{
    public string Path { get; set; } = "";
    public string TitleId { get; set; } = "";
    /// <summary>Application (juego), Patch (actualización) o AddOnContent (DLC).</summary>
    public string Type { get; set; } = "";
    public string ApplicationId { get; set; } = "";
    public uint Version { get; set; }
    public string? DisplayVersion { get; set; }
    public string? Name { get; set; }
    public string? Error { get; set; }
    /// <summary>"contenido" si se leyó el interior; "nombre" si se dedujo del nombre del archivo.</summary>
    public string IdentifiedBy { get; set; } = "contenido";

    public bool IsApplication => Type == "Application";
    public bool IsPatch => Type == "Patch";
    public bool IsDlc => Type == "AddOnContent";
}

/// <summary>Un mod LayeredFS (carpeta con romfs/ y/o exefs/) instalado para un juego.</summary>
public sealed class SwitchModInfo
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    /// <summary>De dónde lo carga el emulador: "Ryujinx (mods)", "Ryujinx (SD Atmosphère)" o "Carpeta de mods".</summary>
    public string Source { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>true si el emulador no tiene guardado si está activado (Ryujinx los activa por defecto).</summary>
    public bool EnabledByDefault { get; set; }
    public bool HasRomFs { get; set; }
    public bool HasExeFs { get; set; }
    public int RomFsFileCount { get; set; }
    /// <summary>Nombre reconocido ("Platino Luminiscente 2.2 F", "Randomizado con PokeOmniverse"...).</summary>
    public string? KnownName { get; set; }
    public bool IsPokeOmniverse { get; set; }

    public string DisplayName => KnownName ?? Name;
}

/// <summary>Un juego de Switch con todo lo que se ha encontrado de él.</summary>
public sealed class SwitchGameEntry
{
    public string ApplicationId { get; set; } = "";
    public string Title { get; set; } = "";
    public SwitchGameInfo? Known { get; set; }
    public SwitchContentInfo? Base { get; set; }
    public SwitchContentInfo? Update { get; set; }
    /// <summary>Actualizaciones más antiguas encontradas (no se usan).</summary>
    public List<SwitchContentInfo> OlderUpdates { get; } = new();
    public List<SwitchContentInfo> Dlc { get; } = new();
    public List<SwitchModInfo> Mods { get; } = new();
    public List<string> Warnings { get; } = new();

    public IEnumerable<SwitchModInfo> ActiveMods => Mods.Where(m => m.Enabled);

    /// <summary>Versión con la que se juega: la de la actualización o la del juego base.</summary>
    public string Version => Update?.DisplayVersion ?? Base?.DisplayVersion ?? "1.0.0";
}

/// <summary>
/// Reúne las NSP/XCI de Switch por juego (base + actualización + DLC) y busca sus mods.
/// La identificación se hace leyendo el interior de cada archivo con el puente (necesita
/// prod.keys); si no se puede, se deduce del nombre del archivo y se avisa.
/// </summary>
public static class SwitchLibraryService
{
    public static readonly string[] Extensions = { ".nsp", ".xci" };

    private static readonly object CacheLock = new();
    private static Dictionary<string, List<SwitchContentInfo>>? _cache;

    private static string CachePath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PokeOmniverse", "switch", "identify-cache.json");

    private static readonly Dictionary<string, string> KnownDlc = new(StringComparer.OrdinalIgnoreCase)
    {
        { "0100ABF008969001", "La Isla de la Armadura" },
        { "0100ABF008969002", "Las Nieves de la Corona" },
        { "01008DB008C2D001", "La Isla de la Armadura" },
        { "01008DB008C2D002", "Las Nieves de la Corona" },
        { "0100F43008C45002", "Megadimensión" },
    };

    /// <summary>Identifica los archivos (con caché) y los agrupa por juego.</summary>
    public static List<SwitchGameEntry> BuildLibrary(IEnumerable<string> files)
    {
        var contents = Identify(files.ToList());
        var games = Group(contents);
        foreach (var game in games)
        {
            game.Mods.AddRange(SwitchModService.FindMods(game.ApplicationId));
            AddModWarnings(game);
        }
        return games;
    }

    // ------------------------------------------------------------------
    // Identificación
    // ------------------------------------------------------------------

    public static List<SwitchContentInfo> Identify(IReadOnlyList<string> files)
    {
        var result = new List<SwitchContentInfo>();
        var pending = new List<string>();
        lock (CacheLock)
        {
            _cache ??= LoadCache();
            foreach (var f in files)
            {
                if (_cache.TryGetValue(CacheKey(f), out var cached)) result.AddRange(cached);
                else pending.Add(f);
            }
        }
        if (pending.Count == 0) return result;

        var identified = IdentifyWithBridge(pending);
        lock (CacheLock)
        {
            foreach (var f in pending)
            {
                var forFile = identified?.Where(c => string.Equals(c.Path, f, StringComparison.OrdinalIgnoreCase) && c.Error == null).ToList();
                if (forFile is { Count: > 0 })
                {
                    _cache![CacheKey(f)] = forFile;
                    result.AddRange(forFile);
                }
                else
                {
                    // Sin claves o archivo dañado: se deduce del nombre (no se guarda en caché).
                    var guess = GuessFromFileName(f);
                    if (guess != null) result.Add(guess);
                    else
                    {
                        string why = identified?.FirstOrDefault(c => string.Equals(c.Path, f, StringComparison.OrdinalIgnoreCase))?.Error ?? "sin claves o sin puente";
                        SystemLogger.Instance.Warning("SWITCH", $"No se pudo identificar {System.IO.Path.GetFileName(f)}: {why}");
                    }
                }
            }
            SaveCache();
        }
        return result;
    }

    private static List<SwitchContentInfo>? IdentifyWithBridge(List<string> files)
    {
        string? bridge = SwitchBridgeService.FindBridge();
        string? keys = SwitchKeyService.GetCleanKeysPath();
        if (bridge == null || keys == null)
        {
            SystemLogger.Instance.Warning("SWITCH", bridge == null
                ? "No se encontró el puente de Switch: los juegos se identifican por el nombre del archivo."
                : "No se encontraron las claves de Switch (prod.keys): los juegos se identifican por el nombre del archivo.");
            return null;
        }

        string list = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"pokeomni_identify_{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllLines(list, files);
            // Se espera de forma síncrona (la detección se llama desde la interfaz): en otro hilo,
            // para que el puente nunca dependa del hilo que está esperando.
            var r = Task.Run(() => SwitchBridgeService.RunAsync(bridge, new[] { "identify", "--list", list, "--keys", keys }, null))
                .GetAwaiter().GetResult();
            if (!r.Success)
            {
                SystemLogger.Instance.Warning("SWITCH", $"El puente no pudo identificar los juegos: {r.Message}");
                return null;
            }
            return r.Contents;
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Warning("SWITCH", $"El puente no pudo identificar los juegos: {ex.Message}");
            return null;
        }
        finally
        {
            try { File.Delete(list); } catch { }
        }
    }

    /// <summary>Plan B: Title ID y versión a partir de "[0100...][v458752][1.3.2]" en el nombre.</summary>
    public static SwitchContentInfo? GuessFromFileName(string path)
    {
        string name = System.IO.Path.GetFileName(path);
        var id = Regex.Match(name, @"\[([0-9A-Fa-f]{16})\]");
        ulong tid;
        if (id.Success)
        {
            tid = ulong.Parse(id.Groups[1].Value, NumberStyles.HexNumber);
        }
        else
        {
            // Sin Title ID en el nombre: solo se reconoce el juego base por su título.
            var known = SwitchRomService.KnownTitles.Values.FirstOrDefault(k =>
                name.Contains(k.Title.Replace("Pokemon ", ""), StringComparison.OrdinalIgnoreCase));
            if (known == null) return null;
            tid = ulong.Parse(known.TitleId, NumberStyles.HexNumber);
        }

        var ver = Regex.Match(name, @"\[v(\d+)\]");
        var disp = Regex.Match(name, @"\[(\d+\.\d+(?:\.\d+)?)\]");
        var (type, app) = ClassifyTitleId(tid);
        return new SwitchContentInfo
        {
            Path = path,
            TitleId = tid.ToString("X16"),
            Type = type,
            ApplicationId = app.ToString("X16"),
            Version = ver.Success && uint.TryParse(ver.Groups[1].Value, out uint v) ? v : 0,
            DisplayVersion = disp.Success ? disp.Groups[1].Value : null,
            IdentifiedBy = "nombre",
        };
    }

    /// <summary>Juego: termina en 000. Actualización: termina en 800. DLC: el juego + 0x1000 + n.</summary>
    public static (string Type, ulong ApplicationId) ClassifyTitleId(ulong tid)
    {
        if ((tid & 0xFFF) == 0x800) return ("Patch", tid & ~0xFFFUL);
        if ((tid & 0x1000) != 0 && (tid & 0xFFF) != 0) return ("AddOnContent", (tid - 0x1000) & ~0xFFFUL);
        return ("Application", tid & ~0xFFFUL);
    }

    private static string CacheKey(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return $"{fi.FullName.ToLowerInvariant()}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
        }
        catch
        {
            return path.ToLowerInvariant();
        }
    }

    private static Dictionary<string, List<SwitchContentInfo>> LoadCache()
    {
        try
        {
            if (File.Exists(CachePath))
                return JsonSerializer.Deserialize<Dictionary<string, List<SwitchContentInfo>>>(File.ReadAllText(CachePath))
                       ?? new();
        }
        catch { }
        return new();
    }

    private static void SaveCache()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(CachePath)!);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(_cache));
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Warning("SWITCH", $"No se pudo guardar la caché de identificación: {ex.Message}");
        }
    }

    /// <summary>Solo para tests.</summary>
    public static void ClearMemoryCache()
    {
        lock (CacheLock) _cache = new();
    }

    // ------------------------------------------------------------------
    // Agrupación
    // ------------------------------------------------------------------

    public static List<SwitchGameEntry> Group(IEnumerable<SwitchContentInfo> contents)
    {
        var games = new List<SwitchGameEntry>();
        foreach (var group in contents.Where(c => c.ApplicationId.Length == 16)
                     .GroupBy(c => c.ApplicationId, StringComparer.OrdinalIgnoreCase))
        {
            var game = new SwitchGameEntry { ApplicationId = group.Key.ToUpperInvariant() };
            SwitchRomService.KnownTitles.TryGetValue(game.ApplicationId, out var known);
            game.Known = known;

            // Si hay varias copias del juego base, se usa la primera (y se avisa).
            var bases = group.Where(c => c.IsApplication).ToList();
            game.Base = bases.FirstOrDefault();
            if (bases.Count > 1)
                game.Warnings.Add($"Hay {bases.Count} copias del juego base; se usa {System.IO.Path.GetFileName(game.Base!.Path)}.");

            var updates = group.Where(c => c.IsPatch).OrderByDescending(c => c.Version).ToList();
            game.Update = updates.FirstOrDefault();
            game.OlderUpdates.AddRange(updates.Skip(1));

            foreach (var dlc in group.Where(c => c.IsDlc)
                         .GroupBy(c => c.TitleId, StringComparer.OrdinalIgnoreCase)
                         .Select(g => g.OrderByDescending(c => c.Version).First())
                         .OrderBy(c => c.TitleId))
            {
                game.Dlc.Add(dlc);
            }

            string? nacpName = game.Base?.Name ?? game.Update?.Name;
            game.Title = nacpName ?? known?.Title ?? $"Juego de Switch {game.ApplicationId}";

            if (game.Base == null)
                game.Warnings.Add("Falta el juego base: solo se ha encontrado su actualización o DLC.");
            if (known == null)
                game.Warnings.Add("No es un juego de Pokémon conocido.");
            if (group.Any(c => c.IdentifiedBy == "nombre"))
                game.Warnings.Add("Identificado por el nombre del archivo (faltan las claves prod.keys o el puente de Switch).");
            if (game.ApplicationId is "01008DB008C2C000" or "0100ABF008968000" && (game.Update == null || game.Update.Version < 458752))
                game.Warnings.Add("Falta la actualización 1.3.2: el randomizer de Espada/Escudo la necesita.");

            games.Add(game);
        }
        return games.OrderBy(g => g.Known?.Generation ?? 99).ThenBy(g => g.Title).ToList();
    }

    public static string DlcName(SwitchContentInfo dlc)
    {
        if (KnownDlc.TryGetValue(dlc.TitleId, out var known)) return known;
        if (!string.IsNullOrWhiteSpace(dlc.Name)) return dlc.Name!;
        // Del nombre del archivo: "Pokémon™ Violet - New Uniform Set [0100...][v0]" → "New Uniform Set"
        string n = Regex.Replace(System.IO.Path.GetFileNameWithoutExtension(dlc.Path), @"\[[^\]]*\]|\([^)]*\)", "").Trim();
        int dash = n.LastIndexOf(" - ", StringComparison.Ordinal);
        if (dash >= 0) n = n[(dash + 3)..];
        n = n.Replace("DLC", "", StringComparison.OrdinalIgnoreCase).Trim(' ', '-');
        return n.Length > 0 ? n : dlc.TitleId;
    }

    private static void AddModWarnings(SwitchGameEntry game)
    {
        var active = game.ActiveMods.Where(m => m.HasRomFs).ToList();
        if (active.Count > 1)
            game.Warnings.Add($"Hay {active.Count} mods activos que cambian archivos del juego: si dos cambian el mismo archivo, el emulador solo usa uno.");
    }
}

/// <summary>
/// Busca los mods instalados de un juego en Ryujinx (y en las carpetas de mods de los ajustes)
/// y lee de su configuración cuáles están activados.
/// </summary>
public static class SwitchModService
{
    /// <summary>Carpeta de datos de Ryujinx (se puede cambiar en los tests).</summary>
    public static string RyujinxDir { get; set; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ryujinx");

    public static List<SwitchModInfo> FindMods(string applicationId)
    {
        var mods = new List<SwitchModInfo>();
        var roots = new List<(string Dir, string Source)>
        {
            (System.IO.Path.Combine(RyujinxDir, "mods", "contents"), "Ryujinx (mods)"),
            (System.IO.Path.Combine(RyujinxDir, "sdcard", "atmosphere", "contents"), "Ryujinx (SD Atmosphère)"),
        };
        foreach (var extra in AppSettingsService.Instance.Settings.SwitchModDirectories)
            roots.Add((extra, "Carpeta de mods"));

        var states = ReadRyujinxModStates(applicationId);

        foreach (var (root, source) in roots)
        {
            string? titleDir = FindTitleDir(root, applicationId);
            if (titleDir == null) continue;
            foreach (var dir in SafeDirs(titleDir))
            {
                var mod = Inspect(dir, source);
                if (mod == null) continue;
                var state = states.FirstOrDefault(s => s.Name.Equals(mod.Name, StringComparison.OrdinalIgnoreCase)
                                                       && SameSource(s.Path, source))
                            ?? states.FirstOrDefault(s => s.Name.Equals(mod.Name, StringComparison.OrdinalIgnoreCase)
                                                          && s.Path.Length == 0);
                if (state != null) mod.Enabled = state.Enabled;
                else mod.EnabledByDefault = true;
                mods.Add(mod);
            }
        }
        return mods;
    }

    private static SwitchModInfo? Inspect(string dir, string source)
    {
        string romfs = System.IO.Path.Combine(dir, "romfs");
        string exefs = System.IO.Path.Combine(dir, "exefs");
        bool hasRomfs = Directory.Exists(romfs), hasExefs = Directory.Exists(exefs);
        if (!hasRomfs && !hasExefs) return null; // no es un mod LayeredFS

        var mod = new SwitchModInfo
        {
            Name = System.IO.Path.GetFileName(dir),
            Path = dir,
            Source = source,
            HasRomFs = hasRomfs,
            HasExeFs = hasExefs,
            RomFsFileCount = hasRomfs ? SafeFiles(romfs).Count() : 0,
        };

        // Mods creados por el randomizer de PokeOmniverse
        if (File.Exists(System.IO.Path.Combine(dir, "pokeomniverse_archivos.txt")))
        {
            mod.IsPokeOmniverse = true;
            mod.KnownName = $"{mod.Name} (randomizado con PokeOmniverse)";
        }

        // Platino Luminiscente: trae un "Luminescent_Platinum_<versión>_Changelog.txt"
        var lpChangelog = SafeTopFiles(dir).FirstOrDefault(f =>
            System.IO.Path.GetFileName(f).StartsWith("Luminescent_Platinum", StringComparison.OrdinalIgnoreCase));
        if (lpChangelog != null)
        {
            var m = Regex.Match(System.IO.Path.GetFileName(lpChangelog), @"Luminescent_Platinum_(.+?)_Changelog", RegexOptions.IgnoreCase);
            mod.KnownName = m.Success ? $"Platino Luminiscente {m.Groups[1].Value.Trim()}" : "Platino Luminiscente";
        }
        else if (mod.Name.Contains("Luminescent", StringComparison.OrdinalIgnoreCase))
        {
            mod.KnownName = $"{mod.Name} ({mod.RomFsFileCount} archivos de Platino Luminiscente)";
        }
        return mod;
    }

    private sealed record ModState(string Name, string Path, bool Enabled);

    /// <summary>Ryujinx guarda en games/&lt;id&gt;/mods.json qué mods están activados.</summary>
    private static List<ModState> ReadRyujinxModStates(string applicationId)
    {
        var list = new List<ModState>();
        string? gameDir = FindTitleDir(System.IO.Path.Combine(RyujinxDir, "games"), applicationId);
        if (gameDir == null) return list;
        string json = System.IO.Path.Combine(gameDir, "mods.json");
        try
        {
            if (!File.Exists(json)) return list;
            using var doc = JsonDocument.Parse(File.ReadAllText(json));
            if (!doc.RootElement.TryGetProperty("mods", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
            foreach (var m in arr.EnumerateArray())
            {
                string name = m.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                string path = m.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "";
                bool enabled = !m.TryGetProperty("enabled", out var e) || e.ValueKind != JsonValueKind.False;
                if (name.Length > 0) list.Add(new ModState(name, path, enabled));
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Warning("SWITCH", $"No se pudo leer {json}: {ex.Message}");
        }
        return list;
    }

    /// <summary>
    /// La ruta guardada por Ryujinx puede ser de otro usuario o PC: se compara solo si apunta
    /// a la carpeta de mods o a la SD.
    /// </summary>
    private static bool SameSource(string savedPath, string source)
    {
        string p = savedPath.Replace('/', '\\');
        bool sd = p.Contains(@"\atmosphere\contents\", StringComparison.OrdinalIgnoreCase);
        bool mods = p.Contains(@"\mods\contents\", StringComparison.OrdinalIgnoreCase);
        return source switch
        {
            "Ryujinx (SD Atmosphère)" => sd,
            "Ryujinx (mods)" => mods,
            _ => !sd && !mods,
        };
    }

    private static string? FindTitleDir(string root, string titleId)
    {
        if (!Directory.Exists(root)) return null;
        return SafeDirs(root).FirstOrDefault(d => System.IO.Path.GetFileName(d).Equals(titleId, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> SafeDirs(string dir)
    {
        try { return Directory.GetDirectories(dir); } catch { return Array.Empty<string>(); }
    }

    private static IEnumerable<string> SafeTopFiles(string dir)
    {
        try { return Directory.GetFiles(dir); } catch { return Array.Empty<string>(); }
    }

    private static IEnumerable<string> SafeFiles(string dir)
    {
        try { return Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }); }
        catch { return Array.Empty<string>(); }
    }
}
