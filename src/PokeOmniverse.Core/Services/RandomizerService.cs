using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace PokeOmniverse.Core.Services;

public record RandomizationResult(
    bool Success,
    string? TargetRomPath,
    string? LogFilePath,
    string? SettingsString,
    long Seed,
    string? ErrorMessage,
    string? NuzlockeGuidePath = null,
    string? EvolutionGuidePath = null
);

public class RandomizerService
{
    private static readonly Lazy<RandomizerService> _instance = new(() => new RandomizerService());
    public static RandomizerService Instance => _instance.Value;

    public async Task<Dictionary<string, string>> GetDefaultSettingsAsync()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string javaExe = JavaRuntimeHelper.FindJavaExe();
        string toolsDir = JavaRuntimeHelper.FindToolsDir();
        string pokeRandoJar = Path.Combine(toolsDir, "PokeRandoZX.jar");

        if (!File.Exists(pokeRandoJar))
            return result;

        var psi = new ProcessStartInfo
        {
            FileName = javaExe,
            Arguments = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniRandomizerBridge dump-settings AAgEBQT///////8EAAEeRAIBFAAAFABABAABGAAAAAAAAAAAMgQyAQAICTIAAAAyAAIAAADrg9jjwziK",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        try
        {
            using var proc = Process.Start(psi);
            if (proc == null) return result;

            string stdout = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();

            foreach (var line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = line.IndexOf('=');
                if (eq > 0)
                {
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    result[k] = v;
                }
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("RANDOMIZER", $"Error loading default settings: {ex.Message}");
        }

        return result;
    }

    public async Task<Dictionary<string, string>> DumpSettingsAsync(string settingsStringOrFile)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string javaExe = JavaRuntimeHelper.FindJavaExe();
        string toolsDir = JavaRuntimeHelper.FindToolsDir();
        string pokeRandoJar = Path.Combine(toolsDir, "PokeRandoZX.jar");

        if (!File.Exists(pokeRandoJar))
            return result;

        var psi = new ProcessStartInfo
        {
            FileName = javaExe,
            Arguments = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniRandomizerBridge dump-settings \"{settingsStringOrFile}\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        try
        {
            using var proc = Process.Start(psi);
            if (proc == null) return result;

            string stdout = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();

            foreach (var line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = line.IndexOf('=');
                if (eq > 0)
                {
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    result[k] = v;
                }
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("RANDOMIZER", $"Error dumping settings: {ex.Message}");
        }

        return result;
    }

    public async Task<string?> BuildSettingsStringAsync(Dictionary<string, string> properties, string? exportRnqsPath = null)
    {
        string javaExe = JavaRuntimeHelper.FindJavaExe();
        string toolsDir = JavaRuntimeHelper.FindToolsDir();
        string pokeRandoJar = Path.Combine(toolsDir, "PokeRandoZX.jar");

        if (!File.Exists(pokeRandoJar))
            return null;

        string tempProps = Path.Combine(Path.GetTempPath(), $"pokeomni_settings_{Guid.NewGuid():N}.properties");
        var sb = new StringBuilder();
        foreach (var kv in properties)
        {
            sb.AppendLine($"{kv.Key}={kv.Value}");
        }
        await File.WriteAllTextAsync(tempProps, sb.ToString(), new UTF8Encoding(false));

        string args = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniRandomizerBridge build-settings \"{tempProps}\"";
        if (!string.IsNullOrEmpty(exportRnqsPath))
        {
            args += $" \"{exportRnqsPath}\"";
        }

        var psi = new ProcessStartInfo
        {
            FileName = javaExe,
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        try
        {
            using var proc = Process.Start(psi);
            if (proc == null) return null;

            string stdout = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();

            foreach (var line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("SETTINGS_STRING:"))
                {
                    return line.Substring("SETTINGS_STRING:".Length).Trim();
                }
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("RANDOMIZER", $"Error building settings string: {ex.Message}");
        }
        finally
        {
            if (File.Exists(tempProps))
            {
                try { File.Delete(tempProps); } catch { }
            }
        }

        return null;
    }

    public async Task<RandomizationResult> RandomizeRomAsync(
        string sourceRom,
        string targetRom,
        Dictionary<string, string> properties,
        long? seed,
        bool makeLog,
        bool makeNuzlockeGuide = false,
        bool makeEvoGuide = false,
        IProgress<string>? progress = null)
    {
        string javaExe = JavaRuntimeHelper.FindJavaExe();
        string toolsDir = JavaRuntimeHelper.FindToolsDir();
        string pokeRandoJar = Path.Combine(toolsDir, "PokeRandoZX.jar");

        if (!File.Exists(sourceRom))
            return new RandomizationResult(false, null, null, null, 0, $"La ROM de origen no existe: {sourceRom}");

        if (!File.Exists(pokeRandoJar))
            return new RandomizationResult(false, null, null, null, 0, $"No se encontró PokeRandoZX.jar en: {toolsDir}");

        string tempProps = Path.Combine(Path.GetTempPath(), $"pokeomni_rand_{Guid.NewGuid():N}.properties");
        var sb = new StringBuilder();
        foreach (var kv in properties)
        {
            sb.AppendLine($"{kv.Key}={kv.Value}");
        }
        await File.WriteAllTextAsync(tempProps, sb.ToString(), new UTF8Encoding(false));

        long actualSeed = seed ?? (long)(new Random().NextInt64());

        progress?.Report("Iniciando motor de randomización PokeRandoZX...");
        SystemLogger.Instance.Info("RANDOMIZER", $"Randomizando ROM '{sourceRom}' -> '{targetRom}' con semilla {actualSeed}");

        string args = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniRandomizerBridge randomize \"{sourceRom}\" \"{targetRom}\" \"{tempProps}\" {actualSeed} {makeLog.ToString().ToLowerInvariant()} {makeNuzlockeGuide.ToString().ToLowerInvariant()} {makeEvoGuide.ToString().ToLowerInvariant()}";

        var psi = new ProcessStartInfo
        {
            FileName = javaExe,
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        try
        {
            using var proc = new Process { StartInfo = psi };
            string? logFilePath = null;
            string? nuzlockeGuidePath = null;
            string? evoGuidePath = null;
            var outputLines = new List<string>();

            proc.OutputDataReceived += (s, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    outputLines.Add(e.Data);
                    if (e.Data.StartsWith("STATUS:"))
                    {
                        progress?.Report(e.Data.Substring("STATUS:".Length).Trim());
                    }
                    else if (e.Data.StartsWith("LOG_FILE:"))
                    {
                        logFilePath = e.Data.Substring("LOG_FILE:".Length).Trim();
                    }
                    else if (e.Data.StartsWith("NUZLOCKE_GUIDE:"))
                    {
                        nuzlockeGuidePath = e.Data.Substring("NUZLOCKE_GUIDE:".Length).Trim();
                    }
                    else if (e.Data.StartsWith("EVO_GUIDE:"))
                    {
                        evoGuidePath = e.Data.Substring("EVO_GUIDE:".Length).Trim();
                    }
                }
            };

            proc.Start();
            proc.BeginOutputReadLine();
            string stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();

            if (File.Exists(tempProps))
            {
                try { File.Delete(tempProps); } catch { }
            }

            if (proc.ExitCode == 0 && File.Exists(targetRom))
            {
                Ensure3DsRomHeadersValid(targetRom);
                progress?.Report("¡Randomización completada con éxito!");
                SystemLogger.Instance.Info("RANDOMIZER", $"ROM randomizada guardada con éxito en: {targetRom}");

                string? settingsStr = await BuildSettingsStringAsync(properties);
                return new RandomizationResult(true, targetRom, logFilePath, settingsStr, actualSeed, null, nuzlockeGuidePath, evoGuidePath);
            }
            else
            {
                string err = !string.IsNullOrWhiteSpace(stderr) ? stderr : string.Join("\n", outputLines);
                SystemLogger.Instance.Error("RANDOMIZER", $"Error en randomización: {err}");
                return new RandomizationResult(false, null, null, null, actualSeed, err);
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("RANDOMIZER", $"Excepción en randomización: {ex.Message}");
            return new RandomizationResult(false, null, null, null, actualSeed, ex.Message);
        }
        finally
        {
            if (File.Exists(tempProps))
            {
                try { File.Delete(tempProps); } catch { }
            }
        }
    }

    public static void Ensure3DsRomHeadersValid(string targetRom)
    {
        try
        {
            var fi = new FileInfo(targetRom);
            if (!fi.Exists || fi.Length < 0x2000) return;

            using var fs = new FileStream(targetRom, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            using var br = new BinaryReader(fs);
            using var bw = new BinaryWriter(fs);

            long fileSize = fs.Length;
            long ncchOffset = 0;

            fs.Seek(0x100, SeekOrigin.Begin);
            var magic = Encoding.ASCII.GetString(br.ReadBytes(4));
            if (magic == "NCSD")
            {
                fs.Seek(0x120, SeekOrigin.Begin);
                uint part0MU = br.ReadUInt32();
                ncchOffset = (long)part0MU * 512;
                if (ncchOffset + 0x200 > fileSize) return;
                fs.Seek(ncchOffset + 0x100, SeekOrigin.Begin);
                magic = Encoding.ASCII.GetString(br.ReadBytes(4));
            }

            if (magic != "NCCH") return;

            fs.Seek(ncchOffset + 0x1B0, SeekOrigin.Begin);
            uint romfsOffsetMU = br.ReadUInt32();
            uint romfsSizeMU = br.ReadUInt32();
            if (romfsOffsetMU == 0) return;

            long romfsByteOffset = ncchOffset + ((long)romfsOffsetMU * 512);
            if (romfsByteOffset + 96 > fileSize) return;

            fs.Seek(romfsByteOffset, SeekOrigin.Begin);
            var ivfcMagic = Encoding.ASCII.GetString(br.ReadBytes(4));
            if (ivfcMagic != "IVFC") return;

            long rem = fileSize % 512;
            if (rem != 0)
            {
                fs.SetLength(fileSize + (512 - rem));
                fileSize = fs.Length;
            }

            if (ncchOffset == 0)
            {
                long trueRomfsBytes = fileSize - romfsByteOffset;
                if (trueRomfsBytes > 0)
                {
                    uint trueRomfsMU = (uint)(trueRomfsBytes / 512);
                    if (trueRomfsMU != romfsSizeMU)
                    {
                        SystemLogger.Instance.Info("RANDOMIZER", $"Corrigiendo cabecera NCCH RomFS Size ({romfsSizeMU} -> {trueRomfsMU} media units) para emuladores.");
                        fs.Seek(ncchOffset + 0x1B4, SeekOrigin.Begin);
                        bw.Write(trueRomfsMU);
                    }
                }
            }
            else
            {
                long expectedFileEnd = romfsByteOffset + ((long)romfsSizeMU * 512);
                if (fileSize < expectedFileEnd)
                {
                    SystemLogger.Instance.Info("RANDOMIZER", $"Alineando longitud de ROM 3DS ({fileSize} -> {expectedFileEnd} bytes) para emuladores.");
                    fs.SetLength(expectedFileEnd);
                }
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Warning("RANDOMIZER", $"Ensure3DsRomHeadersValid: {ex.Message}");
        }
    }
}
