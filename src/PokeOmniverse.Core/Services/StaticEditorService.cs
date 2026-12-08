using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

public class StaticEditorService
{
    private static StaticEditorService? _instance;
    public static StaticEditorService Instance => _instance ??= new StaticEditorService();

    private readonly Dictionary<int, RomStaticPatch> _stagedPatches = new();
    private readonly List<RomStaticPokemon> _managedStatics = new();

    public bool HasPendingChanges => _stagedPatches.Count > 0;
    public int PendingChangesCount => _stagedPatches.Count;

    public event EventHandler? PendingChangesChanged;

    public void Initialize(IEnumerable<RomStaticPokemon> statics)
    {
        _stagedPatches.Clear();
        _managedStatics.Clear();
        _managedStatics.AddRange(statics);

        foreach (var s in _managedStatics)
        {
            s.IsModified = false;
        }

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void StageStatic(RomStaticPokemon s, int newSpeciesId, int newLevel = -1)
    {
        if (newSpeciesId <= 0) return;

        s.CurrentSpeciesId = newSpeciesId;
        s.CurrentSpeciesName = RomAnalysisService.GetLocalizedSpecies(newSpeciesId, s.CurrentSpeciesName);

        if (newLevel > 0)
        {
            s.CurrentLevel = newLevel;
            s.MaxLevel = newLevel;
        }

        if (s.CurrentSpeciesId == s.InitialRomSpeciesId && s.CurrentLevel == s.InitialRomLevel)
        {
            _stagedPatches.Remove(s.SlotId);
            s.IsModified = false;
        }
        else
        {
            _stagedPatches[s.SlotId] = new RomStaticPatch
            {
                SlotId = s.SlotId,
                IsStarter = s.IsStarter,
                StarterIndex = s.StarterIndex,
                SpeciesId = s.CurrentSpeciesId,
                Level = s.CurrentLevel,
                Forme = s.Forme
            };
            s.IsModified = true;
        }

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DiscardAll()
    {
        foreach (var s in _managedStatics)
        {
            s.CurrentSpeciesId = s.InitialRomSpeciesId;
            s.CurrentLevel = s.InitialRomLevel;
            s.CurrentSpeciesName = RomAnalysisService.GetLocalizedSpecies(s.CurrentSpeciesId, s.CurrentSpeciesName);
            s.IsModified = false;
        }

        _stagedPatches.Clear();
        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<(bool success, string message, int startersUpdated, int staticsUpdated)> SaveToRomAsync(
        string romPath,
        IProgress<(string status, double percent)>? progress = null)
    {
        if (!HasPendingChanges)
        {
            return (false, "No hay cambios pendientes de Pokémon estáticos para guardar.", 0, 0);
        }

        if (string.IsNullOrWhiteSpace(romPath) || !File.Exists(romPath))
        {
            return (false, "La ruta de la ROM no existe o no es válida.", 0, 0);
        }

        string tempJson = Path.Combine(Path.GetTempPath(), $"pokeomni_statics_{Guid.NewGuid():N}.json");
        string tempRom = Path.Combine(Path.GetTempPath(), $"pokeomni_patched_{Guid.NewGuid():N}{Path.GetExtension(romPath)}");

        try
        {
            progress?.Report(("Creando copia de seguridad de la ROM (.bak)...", 10));
            string bakPath = romPath + ".bak";
            if (!File.Exists(bakPath))
            {
                File.Copy(romPath, bakPath, overwrite: false);
                SystemLogger.Instance.Info("STATIC_EDITOR", $"Backup de ROM guardado en: {Path.GetFileName(bakPath)}");
            }

            progress?.Report(("Generando payload de modificaciones de estáticos...", 25));
            var payload = new RomStaticPatchPayload();
            payload.Patches.AddRange(_stagedPatches.Values);

            string jsonContent = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(tempJson, jsonContent, Encoding.UTF8);

            progress?.Report(("Iniciando motor de reconstrucción Java...", 40));
            string javaExe = JavaRuntimeHelper.FindJavaExe();
            string toolsDir = JavaRuntimeHelper.FindToolsDir();
            string pokeRandoJar = Path.Combine(toolsDir, "PokeRandoZX.jar");

            if (!File.Exists(pokeRandoJar))
            {
                return (false, $"No se encontró PokeRandoZX.jar en: {toolsDir}", 0, 0);
            }

            var psi = new ProcessStartInfo
            {
                FileName = javaExe,
                Arguments = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniRomEditor patch-statics \"{romPath}\" \"{tempRom}\" \"{tempJson}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            progress?.Report(("Escribiendo datos binarios de estáticos e iniciales en la ROM...", 60));
            SystemLogger.Instance.Info("STATIC_EDITOR", $"Ejecutando PokeOmniRomEditor patch-statics ({payload.Patches.Count} modificaciones)...");

            using var proc = Process.Start(psi);
            if (proc == null)
            {
                return (false, "No se pudo iniciar el proceso de edición de estáticos.", 0, 0);
            }

            string stdout = await proc.StandardOutput.ReadToEndAsync();
            string stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();

            progress?.Report(("Verificando archivo ROM generado...", 85));

            int jsonStart = stdout.IndexOf('{');
            int jsonEnd = stdout.LastIndexOf('}');

            if (jsonStart == -1 || jsonEnd == -1 || jsonEnd <= jsonStart)
            {
                string errDetail = !string.IsNullOrWhiteSpace(stderr) ? stderr : stdout;
                SystemLogger.Instance.Error("STATIC_EDITOR", $"Error Java al reconstruir estáticos: {errDetail}");
                return (false, $"Error al reconstruir ROM: {errDetail}", 0, 0);
            }

            string resultJson = stdout.Substring(jsonStart, jsonEnd - jsonStart + 1);
            using var doc = JsonDocument.Parse(resultJson);
            var root = doc.RootElement;

            bool success = root.TryGetProperty("success", out var s) && s.GetBoolean();
            if (!success)
            {
                string err = root.TryGetProperty("error", out var e) ? e.GetString() ?? "Error desconocido" : "Error desconocido";
                SystemLogger.Instance.Error("STATIC_EDITOR", $"Fallo devuelto por PokeOmniRomEditor: {err}");
                return (false, $"Error en la reconstrucción: {err}", 0, 0);
            }

            int startersUpdated = root.TryGetProperty("starters_updated", out var su) ? su.GetInt32() : 0;
            int staticsUpdated = root.TryGetProperty("statics_updated", out var stu) ? stu.GetInt32() : 0;

            if (!File.Exists(tempRom))
            {
                return (false, "El archivo de salida reconstruido no fue generado por el motor.", 0, 0);
            }

            progress?.Report(("Reemplazando archivo ROM final...", 95));
            string tempOld = romPath + ".old";
            if (File.Exists(tempOld)) File.Delete(tempOld);

            File.Replace(tempRom, romPath, tempOld);
            if (File.Exists(tempOld)) File.Delete(tempOld);

            // Update initial state
            foreach (var sp in _managedStatics)
            {
                sp.InitialRomSpeciesId = sp.CurrentSpeciesId;
                sp.InitialRomLevel = sp.CurrentLevel;
                sp.IsModified = false;
            }
            _stagedPatches.Clear();
            PendingChangesChanged?.Invoke(this, EventArgs.Empty);

            progress?.Report(("¡ROM actualizada con éxito!", 100));
            SystemLogger.Instance.Success("STATIC_EDITOR", $"Estáticos actualizados con éxito en: {Path.GetFileName(romPath)} ({startersUpdated} iniciales, {staticsUpdated} estáticos)");

            return (true, "¡Pokémon estáticos e iniciales actualizados con éxito en la ROM!", startersUpdated, staticsUpdated);
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("STATIC_EDITOR", $"Excepción durante la edición de estáticos: {ex.Message}");
            return (false, $"Excepción: {ex.Message}", 0, 0);
        }
        finally
        {
            try
            {
                if (File.Exists(tempJson)) File.Delete(tempJson);
                if (File.Exists(tempRom)) File.Delete(tempRom);
            }
            catch { }
        }
    }
}
