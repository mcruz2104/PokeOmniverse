using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace PokeOmniverse.Core.Services;

/// <summary>
/// Opciones del randomizer de Switch. Settings son las mismas claves que el randomizer
/// de las demás generaciones (RandomizerView.CollectPropertiesFromUi, estilo PokeRandoZX):
/// el puente las traduce a los datos de Espada/Escudo.
/// </summary>
public class SwitchRandomizerOptions
{
    public Dictionary<string, string> Settings { get; set; } = new();

    public bool CreateSpoilerLog { get; set; } = true;
    public bool CreateNuzlockeGuide { get; set; } = true;
    public bool CreateEvolutionGuide { get; set; } = true;
}

public class SwitchRandomizerResult
{
    public bool Success { get; set; }
    public long Seed { get; set; }
    public string OutputDirectory { get; set; } = string.Empty;
    public string LogFilePath { get; set; } = string.Empty;
    public string NuzlockeGuidePath { get; set; } = string.Empty;
    public string EvolutionGuidePath { get; set; } = string.Empty;
    public string StatusMessage { get; set; } = string.Empty;
    /// <summary>Archivos del romfs que se han escrito en el mod.</summary>
    public List<string> ChangedFiles { get; set; } = new();
    /// <summary>Opciones elegidas que este juego todavía no aplica.</summary>
    public List<string> Warnings { get; set; } = new();
}


/// <summary>
/// Randomizer de Switch. El trabajo real lo hace PokeOmniSwitchBridge (pkNX) en otro proceso;
/// aquí se localiza el juego, se prepara la caché y se recoge el resultado.
/// El resultado es un mod LayeredFS: solo los archivos cambiados, en &lt;mod&gt;/romfs.
/// </summary>
public class SwitchRandomizerService
{
    private static readonly Lazy<SwitchRandomizerService> _instance = new(() => new SwitchRandomizerService());
    public static SwitchRandomizerService Instance => _instance.Value;

    public static string? GetRyujinxModDirectory(string titleId)
    {
        string ryujinxPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ryujinx");
        if (Directory.Exists(ryujinxPath))
        {
            return Path.Combine(ryujinxPath, "mods", "contents", titleId, "PokeOmniverse_Mod", "romfs");
        }
        return null;
    }

    public async Task<SwitchRandomizerResult> RandomizeSwitchRomAsync(
        string romPath,
        string targetDirectory,
        SwitchRandomizerOptions options,
        long seed,
        IProgress<string>? progress = null)
    {
        var result = new SwitchRandomizerResult { Seed = seed };
        try
        {
            progress?.Report("Analizando ROM de Nintendo Switch...");
            var detected = new RomDetector().Detect(romPath);
            string? titleId = detected.GameCode;
            string gameTitle = detected.GameTitle ?? "Pokémon (Switch)";

            if (!SwitchBridgeService.IsSupported(titleId))
            {
                result.StatusMessage = $"{gameTitle} todavía no se puede randomizar. De momento solo funcionan Espada y Escudo; el resto de juegos de Switch llegarán después.";
                return result;
            }

            string bridge = SwitchBridgeService.FindBridge()
                ?? throw new InvalidOperationException("No se encontró PokeOmniSwitchBridge.exe. Compila la app con pkNX disponible en ROM_Tools/pkNX.");

            string baseDir = await SwitchBridgeService.PrepareBaseAsync(bridge, romPath, titleId!, progress);
            string modRoot = SwitchBridgeService.ResolveModRoot(targetDirectory);
            Directory.CreateDirectory(modRoot);

            progress?.Report($"Randomizando {gameTitle} con pkNX...");
            var bridgeResult = await SwitchBridgeService.RandomizeAsync(bridge, baseDir, modRoot, options, seed, progress);

            result.Success = bridgeResult.Success;
            result.OutputDirectory = Path.Combine(modRoot, "romfs");
            result.ChangedFiles = bridgeResult.ChangedFiles;
            result.Warnings = bridgeResult.Warnings;
            result.LogFilePath = bridgeResult.SpoilerLogPath ?? "";
            result.NuzlockeGuidePath = bridgeResult.NuzlockeGuidePath ?? "";
            result.EvolutionGuidePath = bridgeResult.EvolutionGuidePath ?? "";
            result.StatusMessage = bridgeResult.Message;
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.StatusMessage = ex.Message;
        }
        return result;
    }

    /// <summary>
    /// Abre pkNX. Usa la ruta de los ajustes y, si no hay, busca ROM_Tools/pkNX junto a PokeOmniverse.
    /// </summary>
    public static bool LaunchPkNx()
    {
        string? pkNxExe = AppSettingsService.Instance.Settings.PkNxPath;
        if (string.IsNullOrWhiteSpace(pkNxExe) || !File.Exists(pkNxExe))
            pkNxExe = FindPkNx();
        if (pkNxExe == null) return false;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = pkNxExe,
                WorkingDirectory = Path.GetDirectoryName(pkNxExe),
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception) { return false; }
    }

    private static string? FindPkNx()
    {
        string? cur = AppContext.BaseDirectory;
        for (int i = 0; i < 10 && cur != null; i++)
        {
            string cand = Path.Combine(cur, "ROM_Tools", "pkNX", "net10.0-windows", "pkNX.exe");
            if (File.Exists(cand)) return cand;
            cur = Directory.GetParent(cur)?.FullName;
        }
        return null;
    }
}
