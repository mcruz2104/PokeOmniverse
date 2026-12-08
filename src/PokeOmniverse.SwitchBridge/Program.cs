using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using pkNX.Game;
using pkNX.Structures;
using PokeOmniverse.SwitchBridge;

// Puente de Switch para PokeOmniverse.
//
//   extract   --nsp <juego.nsp> --keys <prod.keys> --out <carpeta>
//       Copia exefs y los archivos del romfs que usa pkNX a <carpeta>/romfs y <carpeta>/exefs.
//
//   identify  --list <archivo con una ruta por línea> --keys <prod.keys>
//       Lee el Title ID, el tipo (juego, actualización, DLC), la versión y el nombre de cada NSP/XCI.
//
//   dump      --base <carpeta> [--mods "<mod1>|<mod2>"] --out <datos.json>
//       Lee rutas, entrenadores, estáticos y Pokédex del juego con los mods activos encima.
//
//   randomize --base <carpeta> --out <mod> --options <opciones.json> --seed <n>
//       Randomiza una copia de <carpeta> y deja solo los archivos cambiados en <mod>/romfs,
//       listo como mod LayeredFS. Los registros van a <mod>.
//
// La última línea de la salida estándar es un JSON con el resultado (BridgeResult).
// Los mensajes de progreso van por la salida de error.

Console.OutputEncoding = Encoding.UTF8;
var json = new JsonSerializerOptions { WriteIndented = false, PropertyNameCaseInsensitive = true };
var result = new BridgeResult();

try
{
    if (args.Length == 0) throw new ArgumentException("Falta el comando (extract o randomize).");
    var a = ParseArgs(args.Skip(1));

    switch (args[0])
    {
        case "extract":
            Extract(Require(a, "nsp"), a.GetValueOrDefault("update"), Require(a, "keys"), Require(a, "out"), result);
            break;
        case "randomize":
            Randomize(Require(a, "base"), Require(a, "out"), Require(a, "options"), long.Parse(Require(a, "seed")), result);
            break;
        case "identify":
            result.Contents = ContentIdentifier.IdentifyAll(
                File.ReadAllLines(Require(a, "list")).Where(l => l.Trim().Length > 0), Require(a, "keys"), Log);
            result.Message = $"{result.Contents.Count} contenidos identificados.";
            break;
        case "verify":
            Verify(Require(a, "base"), Require(a, "mod"), result);
            break;
        case "dump":
            Dump(Require(a, "base"), a.GetValueOrDefault("mods"), Require(a, "out"), result);
            break;
        default:
            throw new ArgumentException($"Comando desconocido: {args[0]}");
    }
    result.Success = true;
}
catch (Exception ex)
{
    result.Success = false;
    result.Message = ex.Message;
    Console.Error.WriteLine(ex);
}

Console.WriteLine(JsonSerializer.Serialize(result, json));
return result.Success ? 0 : 1;

static void Log(string message) => Console.Error.WriteLine(message);

static Dictionary<string, string> ParseArgs(IEnumerable<string> args)
{
    var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    string? key = null;
    foreach (var arg in args)
    {
        if (arg.StartsWith("--")) key = arg[2..];
        else if (key != null) { dict[key] = arg; key = null; }
    }
    return dict;
}

static string Require(Dictionary<string, string> a, string key)
    => a.TryGetValue(key, out var v) ? v : throw new ArgumentException($"Falta --{key}");

static GameVersion GameFromTitleId(string titleId) => titleId.ToUpperInvariant() switch
{
    "0100ABF008968000" => GameVersion.SW,
    "01008DB008C2C000" => GameVersion.SH,
    _ => throw new NotSupportedException($"Este juego ({titleId}) todavía no se puede randomizar de verdad. De momento solo Espada y Escudo."),
};

static void Extract(string nsp, string? update, string keys, string outDir, BridgeResult result)
{
    Log("Leyendo la NSP...");
    string titleId = NspExtractor.ReadTitleId(nsp, keys);
    var game = GameFromTitleId(titleId);
    // pkNX solo entiende los datos de la última actualización de Espada/Escudo (1.3.x).
    if (update is null)
        throw new InvalidOperationException("Espada/Escudo necesita la actualización 1.3.2: ponla en la misma carpeta que el juego (o en una subcarpeta UPD).");
    // Además de lo que usa pkNX, los scripts: ahí están los objetos que regalan los personajes.
    // Y la escena de elegir inicial, para que enseñe los iniciales randomizados.
    var paths = GameFileMapping.GetMapping(GameVersion.SWSH).Select(r => r.RelativePath)
        .Append(AmxScript.RomfsFolder).Append(SwshRandomizer.StarterDemoFile);

    if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
    Log($"Extrayendo los archivos de {game} ({titleId}) con la actualización...");
    int n = NspExtractor.Extract(nsp, update, keys, paths, outDir, Log);
    File.WriteAllText(Path.Combine(outDir, "titleid.txt"), titleId);
    result.Message = $"{n} archivos extraídos de {titleId}.";
}

static void Randomize(string baseDir, string modDir, string optionsPath, long seed, BridgeResult result)
{
    var options = JsonSerializer.Deserialize<BridgeOptions>(File.ReadAllText(optionsPath),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new BridgeOptions();

    string titleIdFile = Path.Combine(baseDir, "titleid.txt");
    string titleId = File.Exists(titleIdFile) ? File.ReadAllText(titleIdFile).Trim() : "";
    GameVersion? game = titleId.Length > 0 ? GameFromTitleId(titleId) : null;

    // Copia de trabajo: pkNX guarda encima de los archivos que abre.
    string work = Path.Combine(Path.GetTempPath(), "PokeOmniSwitch_" + Guid.NewGuid().ToString("N"));
    try
    {
        Log("Preparando una copia de trabajo...");
        CopyDirectory(baseDir, work);

        var (loc, status) = LoadLocation(work, game);
        if (loc is null) throw new InvalidOperationException($"pkNX no pudo abrir el juego: {status}");
        if (GameManager.GetManager(loc, 6 /* español */) is not GameManagerSWSH rom)
            throw new NotSupportedException($"Juego no soportado todavía: {loc.Game}");
        rom.Initialize();

        Log("Randomizando...");
        var rando = new SwshRandomizer(rom, options, seed);
        rando.RomfsDir = Path.Combine(work, "romfs");
        rando.Run();
        result.Warnings.AddRange(rando.Warnings);

        Log("Copiando los archivos cambiados al mod...");
        string romfsOut = Path.Combine(modDir, "romfs");
        Directory.CreateDirectory(modDir);
        RemovePreviousOutput(modDir);
        // pkNX no sobrescribe el romfs que abre: deja los archivos editados en
        // <raíz>/<TitleID>/romfs, con la misma estructura que un mod LayeredFS.
        var changed = new List<string>();
        string baseRomfs = Path.Combine(baseDir, "romfs");
        var editedRoots = Directory.EnumerateDirectories(work)
            .Select(d => Path.Combine(d, "romfs"))
            .Where(Directory.Exists)
            .ToList();
        if (editedRoots.Count == 0) Log("Aviso: pkNX no escribió ningún archivo.");
        foreach (string editedRomfs in editedRoots)
        {
            foreach (var file in Directory.EnumerateFiles(editedRomfs, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(editedRomfs, file);
                string orig = Path.Combine(baseRomfs, rel);
                if (File.Exists(orig) && SameContent(orig, file)) continue;
                string dst = Path.Combine(romfsOut, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(file, dst, overwrite: true);
                changed.Add(rel.Replace('\\', '/'));
            }
        }
        foreach (var (rel, data) in rando.ExtraFiles)
        {
            string orig = Path.Combine(baseRomfs, rel);
            if (File.Exists(orig) && File.ReadAllBytes(orig).AsSpan().SequenceEqual(data)) continue;
            string dst = Path.Combine(romfsOut, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.WriteAllBytes(dst, data);
            if (!changed.Contains(rel)) changed.Add(rel);
        }
        File.WriteAllLines(Path.Combine(modDir, ManifestName), changed);

        // Parches del ejecutable: <mod>/exefs/<BUILDID>.ips, con su propio manifiesto.
        var exefsWritten = new List<string>();
        foreach (var (name, data) in rando.ExefsFiles)
        {
            string dir = Path.Combine(modDir, "exefs");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name), data);
            exefsWritten.Add(name);
            changed.Add("exefs/" + name);
        }
        if (exefsWritten.Count > 0) File.WriteAllLines(Path.Combine(modDir, ExefsManifestName), exefsWritten);
        result.ChangedFiles = changed;

        rando.WriteLogs(modDir, result);
        result.Message = $"{changed.Count} archivos modificados.";
    }
    finally
    {
        if (Environment.GetEnvironmentVariable("POKEOMNI_KEEP_WORK") == "1") Log("Copia de trabajo: " + work);
        else try { Directory.Delete(work, recursive: true); } catch { /* temporal */ }
    }
}

// Monta el mod encima de la base (como hace LayeredFS), lo vuelve a abrir con pkNX
// y lee todo lo que se ha tocado. Si algo no se puede leer, falla.
static void Verify(string baseDir, string modDir, BridgeResult result)
{
    string work = Path.Combine(Path.GetTempPath(), "PokeOmniSwitchVerify_" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyDirectory(baseDir, work);
        string modRomfs = Path.Combine(modDir, "romfs");
        if (Directory.Exists(modRomfs)) CopyDirectory(modRomfs, Path.Combine(work, "romfs"));

        string titleIdFile = Path.Combine(baseDir, "titleid.txt");
        GameVersion? game = File.Exists(titleIdFile) ? GameFromTitleId(File.ReadAllText(titleIdFile).Trim()) : null;
        var (loc, status) = LoadLocation(work, game);
        if (loc is null) throw new InvalidOperationException($"pkNX no pudo abrir el juego: {status}");
        if (GameManager.GetManager(loc, 6) is not GameManagerSWSH rom) throw new NotSupportedException(loc.Game.ToString());
        rom.Initialize();
        result.Details.AddRange(SwshRandomizer.Describe(rom));
        result.Message = "El mod se lee correctamente.";
    }
    finally
    {
        try { Directory.Delete(work, recursive: true); } catch { /* temporal */ }
    }
}

// Lee el juego como lo ve el emulador: base (con actualización) y encima los mods activos,
// en orden (el último gana si dos traen el mismo archivo). Escribe el JSON en <out>.
static void Dump(string baseDir, string? mods, string outFile, BridgeResult result)
{
    string work = Path.Combine(Path.GetTempPath(), "PokeOmniSwitchDump_" + Guid.NewGuid().ToString("N"));
    try
    {
        string titleIdFile = Path.Combine(baseDir, "titleid.txt");
        string titleId = File.Exists(titleIdFile) ? File.ReadAllText(titleIdFile).Trim() : "";
        GameVersion? game = titleId.Length > 0 ? GameFromTitleId(titleId) : null;

        Log("Preparando los datos del juego...");
        CopyDirectory(baseDir, work);
        var applied = new List<string>();
        foreach (var mod in (mods ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string modRomfs = Path.Combine(mod, "romfs");
            if (!Directory.Exists(modRomfs)) continue;
            Log($"Aplicando el mod {Path.GetFileName(mod)}...");
            CopyDirectory(modRomfs, Path.Combine(work, "romfs"));
            applied.Add(Path.GetFileName(mod));
        }

        var (loc, status) = LoadLocation(work, game);
        if (loc is null) throw new InvalidOperationException($"pkNX no pudo abrir el juego: {status}");
        if (GameManager.GetManager(loc, 6 /* español */) is not GameManagerSWSH rom)
            throw new NotSupportedException($"Juego no soportado todavía: {loc.Game}");
        rom.Initialize();

        Log("Leyendo rutas, entrenadores y Pokédex...");
        var dump = SwshDumper.Dump(rom, titleId);
        dump.AppliedMods = applied;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
        File.WriteAllText(outFile, JsonSerializer.Serialize(dump));
        result.Message = $"{dump.Routes.Count} zonas, {dump.Trainers.Count} entrenadores, {dump.Pokedex.Count} Pokémon" +
                         (applied.Count > 0 ? $" (con {string.Join(" + ", applied)})" : " (juego original)");
    }
    finally
    {
        try { Directory.Delete(work, recursive: true); } catch { /* temporal */ }
    }
}

static (GameLocation? Loc, GameLoadResult Status) LoadLocation(string dir, GameVersion? game)
{
    var (loc, status) = GameLocation.GetGame(dir, game ?? GameVersion.Any);
    return (loc, status);
}

static bool SameContent(string a, string b)
{
    var fa = new FileInfo(a); var fb = new FileInfo(b);
    if (fa.Length != fb.Length) return false;
    using var sa = fa.OpenRead(); using var sb = fb.OpenRead();
    return SHA256.HashData(sa).AsSpan().SequenceEqual(SHA256.HashData(sb));
}

static void CopyDirectory(string src, string dst)
{
    foreach (var dir in Directory.EnumerateDirectories(src, "*", SearchOption.AllDirectories))
        Directory.CreateDirectory(Path.Combine(dst, Path.GetRelativePath(src, dir)));
    Directory.CreateDirectory(dst);
    foreach (var file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        File.Copy(file, Path.Combine(dst, Path.GetRelativePath(src, file)), overwrite: true);
}

// Solo se borran los archivos que escribió una randomización anterior (según el manifiesto),
// nunca otros mods que el usuario tenga en la misma carpeta.
static void RemovePreviousOutput(string modDir)
{
    string exefsManifest = Path.Combine(modDir, ExefsManifestName);
    if (File.Exists(exefsManifest))
    {
        string exefs = Path.GetFullPath(Path.Combine(modDir, "exefs"));
        foreach (var name in File.ReadAllLines(exefsManifest))
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            string full = Path.GetFullPath(Path.Combine(exefs, name));
            if (full.StartsWith(exefs + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full)) File.Delete(full);
        }
        File.Delete(exefsManifest);
        try { if (!Directory.EnumerateFileSystemEntries(exefs).Any()) Directory.Delete(exefs); } catch { /* vacía o en uso */ }
    }

    string manifest = Path.Combine(modDir, ManifestName);
    if (!File.Exists(manifest)) return;
    string romfs = Path.GetFullPath(Path.Combine(modDir, "romfs"));
    foreach (var rel in File.ReadAllLines(manifest))
    {
        if (string.IsNullOrWhiteSpace(rel)) continue;
        string full = Path.GetFullPath(Path.Combine(romfs, rel));
        if (full.StartsWith(romfs, StringComparison.OrdinalIgnoreCase) && File.Exists(full)) File.Delete(full);
    }
}

partial class Program
{
    const string ManifestName = "pokeomniverse_archivos.txt";
    const string ExefsManifestName = "pokeomniverse_exefs.txt";
}
