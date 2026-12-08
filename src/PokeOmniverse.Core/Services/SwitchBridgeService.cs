using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PokeOmniverse.Core.Services;

/// <summary>Resultado que devuelve PokeOmniSwitchBridge (última línea JSON de su salida).</summary>
public sealed class SwitchBridgeResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public List<string> ChangedFiles { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public List<string> Details { get; set; } = new();
    public string? SpoilerLogPath { get; set; }
    public string? NuzlockeGuidePath { get; set; }
    public string? EvolutionGuidePath { get; set; }
    /// <summary>Resultado del comando identify.</summary>
    public List<SwitchContentInfo> Contents { get; set; } = new();
}

/// <summary>
/// Lanza el puente de Switch (proceso aparte con pkNX) y prepara lo que necesita:
/// claves, actualización del juego y una caché con los archivos extraídos de la NSP.
/// </summary>
public static class SwitchBridgeService
{
    public const string BridgeExeName = "PokeOmniSwitchBridge.exe";

    /// <summary>Juegos que el puente sabe randomizar de verdad.</summary>
    public static readonly HashSet<string> SupportedTitleIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "0100ABF008968000", // Espada
        "01008DB008C2C000", // Escudo
    };

    /// <summary>Juegos cuyos datos solo entiende pkNX con la última actualización instalada.</summary>
    private static readonly HashSet<string> NeedsUpdate = new(StringComparer.OrdinalIgnoreCase)
    {
        "0100ABF008968000",
        "01008DB008C2C000",
    };

    public static bool IsSupported(string? titleId) => titleId != null && SupportedTitleIds.Contains(titleId);

    /// <summary>
    /// Busca el puente: junto a la app (switchbridge/), en tools/switchbridge/ o,
    /// durante el desarrollo, en la carpeta bin del proyecto PokeOmniverse.SwitchBridge.
    /// </summary>
    public static string? FindBridge()
    {
        string baseDir = AppContext.BaseDirectory;
        var candidates = new List<string>
        {
            Path.Combine(baseDir, "switchbridge", BridgeExeName),
            Path.Combine(baseDir, BridgeExeName),
        };

        string? cur = baseDir;
        var devBuilds = new List<string>();
        for (int i = 0; i < 10 && cur != null; i++)
        {
            candidates.Add(Path.Combine(cur, "tools", "switchbridge", BridgeExeName));
            foreach (var config in new[] { "Release", "Debug" })
                devBuilds.Add(Path.Combine(cur, "src", "PokeOmniverse.SwitchBridge", "bin", config, "net10.0", BridgeExeName));
            cur = Directory.GetParent(cur)?.FullName;
        }
        // En desarrollo puede haber un Release viejo y un Debug nuevo (o al revés): el más reciente.
        return candidates.FirstOrDefault(File.Exists)
            ?? devBuilds.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    /// <summary>
    /// TitleID de la actualización: el del juego con 0x800 en los últimos dígitos.
    /// </summary>
    public static string UpdateTitleId(string baseTitleId)
        => baseTitleId[..^3].ToUpperInvariant() + "800";

    /// <summary>
    /// Busca la NSP de la actualización junto al juego (misma carpeta o subcarpetas como UPD)
    /// y, si no, en la configuración de Ryujinx. Si hay varias, se queda con la versión más alta.
    /// </summary>
    public static string? FindUpdateNsp(string baseNspPath, string baseTitleId)
    {
        string updId = UpdateTitleId(baseTitleId);
        var found = new List<string>();

        string? dir = Path.GetDirectoryName(Path.GetFullPath(baseNspPath));
        if (dir != null && Directory.Exists(dir))
        {
            try
            {
                found.AddRange(Directory.EnumerateFiles(dir, "*.nsp", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true })
                    .Where(f => Path.GetFileName(f).Contains(updId, StringComparison.OrdinalIgnoreCase)));
            }
            catch (IOException) { }
        }

        if (found.Count == 0)
        {
            string updatesJson = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Ryujinx", "games", baseTitleId.ToLowerInvariant(), "updates.json");
            try
            {
                if (File.Exists(updatesJson))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(updatesJson));
                    if (doc.RootElement.TryGetProperty("selected", out var sel) && sel.GetString() is { Length: > 0 } path && File.Exists(path))
                        found.Add(path);
                }
            }
            catch (JsonException) { }
        }

        return found.OrderByDescending(VersionFromName).FirstOrDefault();
    }

    private static long VersionFromName(string path)
    {
        var m = Regex.Match(Path.GetFileName(path), @"\[v(\d+)\]");
        return m.Success && long.TryParse(m.Groups[1].Value, out long v) ? v : 0;
    }

    /// <summary>
    /// La carpeta de salida que propone la app termina en "romfs" (…/PokeOmniverse_Mod/romfs).
    /// El puente escribe en &lt;mod&gt;/romfs, así que se usa la carpeta superior.
    /// </summary>
    public static string ResolveModRoot(string targetDirectory)
    {
        string full = Path.GetFullPath(targetDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.Equals(Path.GetFileName(full), "romfs", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(full)!
            : full;
    }

    /// <summary>
    /// Devuelve la carpeta con romfs/ y exefs/ lista para el puente.
    /// Una carpeta ya volcada se usa tal cual; una NSP se extrae una vez y se guarda en caché.
    /// </summary>
    public static async Task<string> PrepareBaseAsync(string bridge, string romPath, string titleId, IProgress<string>? progress)
    {
        if (Directory.Exists(romPath))
        {
            string root = Directory.Exists(Path.Combine(romPath, "romfs")) ? romPath : Path.GetDirectoryName(romPath)!;
            if (!Directory.Exists(Path.Combine(root, "exefs")))
                throw new InvalidOperationException("La carpeta tiene que contener romfs y exefs (volcado completo del juego actualizado).");
            return root;
        }

        if (!romPath.EndsWith(".nsp", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("De momento solo se pueden randomizar NSP o carpetas romfs/exefs ya volcadas (no XCI).");

        string keys = SwitchKeyService.GetCleanKeysPath()
            ?? throw new InvalidOperationException("No se encontró prod.keys (Ryujinx/system, .switch o tools/keys).");

        string? update = FindUpdateNsp(romPath, titleId);
        if (update == null && NeedsUpdate.Contains(titleId))
            throw new InvalidOperationException(
                "Este juego necesita su última actualización para poder randomizarse. " +
                $"Pon la NSP de la actualización ({UpdateTitleId(titleId)}) en la misma carpeta que el juego o en una subcarpeta UPD.");

        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PokeOmniverse", "switch", titleId);
        // "formato 3": la extracción incluye también los scripts (bin/script/amx) y la escena de elegir inicial.
        string stamp = "formato 3|" + Stamp(romPath) + "|" + (update != null ? Stamp(update) : "sin actualización");
        string stampFile = Path.Combine(cache, "origen.txt");

        if (File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp && File.Exists(Path.Combine(cache, "titleid.txt")))
            return cache;

        progress?.Report("Extrayendo los datos del juego de la NSP (solo la primera vez)...");
        var args = new List<string> { "extract", "--nsp", romPath, "--keys", keys, "--out", cache };
        if (update != null) { args.Add("--update"); args.Add(update); }
        var result = await RunAsync(bridge, args, progress);
        if (!result.Success) throw new InvalidOperationException(result.Message);
        File.WriteAllText(stampFile, stamp);
        return cache;
    }

    private static string Stamp(string path)
    {
        var fi = new FileInfo(path);
        return $"{fi.FullName}:{fi.Length}:{fi.LastWriteTimeUtc.Ticks}";
    }

    public static Task<SwitchBridgeResult> RandomizeAsync(string bridge, string baseDir, string modRoot, SwitchRandomizerOptions options, long seed, IProgress<string>? progress)
    {
        string optionsFile = Path.Combine(Path.GetTempPath(), $"PokeOmniSwitchOptions_{Guid.NewGuid():N}.json");
        File.WriteAllText(optionsFile, JsonSerializer.Serialize(options));
        var args = new[] { "randomize", "--base", baseDir, "--out", modRoot, "--options", optionsFile, "--seed", seed.ToString() };
        return RunAsync(bridge, args, progress).ContinueWith(t =>
        {
            try { File.Delete(optionsFile); } catch (IOException) { }
            return t.Result;
        });
    }

    /// <summary>Ejecuta el puente. Las líneas de error van como progreso; la última línea de salida es el JSON.</summary>
    public static async Task<SwitchBridgeResult> RunAsync(string bridge, IEnumerable<string> args, IProgress<string>? progress)
    {
        var psi = new ProcessStartInfo(bridge)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(bridge)!,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = new Process { StartInfo = psi };
        var stderr = new StringBuilder();
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            stderr.AppendLine(e.Data);
            // Solo los mensajes cortos de progreso, no las trazas de excepción.
            if (!e.Data.StartsWith("   at ") && !e.Data.Contains("Exception")) progress?.Report(e.Data);
        };
        proc.Start();
        proc.BeginErrorReadLine();
        // ConfigureAwait(false): no hace falta volver al hilo de la interfaz para terminar. Sin esto,
        // quien espere al puente de forma síncrona desde la interfaz la deja colgada para siempre.
        string stdout = await proc.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
        await proc.WaitForExitAsync().ConfigureAwait(false);

        string? last = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        if (last != null && last.StartsWith('{'))
        {
            try
            {
                var r = JsonSerializer.Deserialize<SwitchBridgeResult>(last, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (r != null) return r;
            }
            catch (JsonException) { }
        }
        return new SwitchBridgeResult
        {
            Success = false,
            Message = $"El puente de Switch terminó con código {proc.ExitCode}. {stderr.ToString().Trim()}",
        };
    }
}
