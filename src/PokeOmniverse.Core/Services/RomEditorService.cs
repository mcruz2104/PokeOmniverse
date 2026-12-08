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

public class AbilityCatalogItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DisplayText => Id == 0 
        ? (LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "(None / Standard)" : "(Ninguna / Estándar)")
        : $"#{Id:D3} {Name}";

    public override string ToString() => DisplayText;
}

public class MoveCatalogItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DisplayText => Id == 0
        ? (LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "(None)" : "(Ninguno)")
        : $"#{Id:D3} {Name}";

    public override string ToString() => DisplayText;
}

public class RomEditorService
{
    private static RomEditorService? _instance;
    public static RomEditorService Instance => _instance ??= new RomEditorService();

    private readonly Dictionary<int, RomPokemonEditPatch> _stagedPatches = new();
    private readonly Dictionary<int, RomPokemon> _originalSnapshots = new();

    private List<AbilityCatalogItem>? _cachedAbilitiesEs;
    private List<AbilityCatalogItem>? _cachedAbilitiesEn;
    private List<MoveCatalogItem>? _cachedMovesEs;
    private List<MoveCatalogItem>? _cachedMovesEn;

    public bool HasPendingChanges => _stagedPatches.Count > 0;
    public int PendingChangesCount => _stagedPatches.Count;

    public event EventHandler? PendingChangesChanged;

    public void RegisterOriginalSnapshot(RomPokemon mon)
    {
        if (!_originalSnapshots.ContainsKey(mon.Id))
        {
            _originalSnapshots[mon.Id] = mon.Clone();
        }
    }

    public RomPokemon? GetOriginalSnapshot(int speciesId)
    {
        return _originalSnapshots.TryGetValue(speciesId, out var snapshot) ? snapshot.Clone() : null;
    }

    public void StagePokemonAbilities(RomPokemon mon, int ability1, int ability2, int abilityHidden)
    {
        RegisterOriginalSnapshot(mon);

        if (!_stagedPatches.TryGetValue(mon.Id, out var patch))
        {
            patch = new RomPokemonEditPatch { SpeciesId = mon.Id };
            _stagedPatches[mon.Id] = patch;
        }

        patch.Ability1 = ability1;
        patch.Ability2 = ability2;
        patch.AbilityHidden = abilityHidden;

        mon.Ability1Id = ability1;
        mon.Ability1 = RomAnalysisService.GetLocalizedAbility(ability1);
        mon.Ability2Id = ability2;
        mon.Ability2 = RomAnalysisService.GetLocalizedAbility(ability2);
        mon.AbilityHiddenId = abilityHidden;
        mon.AbilityHidden = RomAnalysisService.GetLocalizedAbility(abilityHidden);
        mon.IsEdited = true;

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void StagePokemonLearnset(RomPokemon mon, List<RomLearnsetMove> learnset)
    {
        RegisterOriginalSnapshot(mon);

        if (!_stagedPatches.TryGetValue(mon.Id, out var patch))
        {
            patch = new RomPokemonEditPatch { SpeciesId = mon.Id };
            _stagedPatches[mon.Id] = patch;
        }

        patch.Learnset = learnset.Select(m => new RomLearnsetMovePatch
        {
            Level = m.Level,
            MoveId = m.MoveId
        }).ToList();

        mon.Learnset = learnset.Select(m => m.Clone()).ToList();
        mon.IsEdited = true;

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DiscardSpeciesChanges(RomPokemon mon)
    {
        if (_originalSnapshots.TryGetValue(mon.Id, out var orig))
        {
            mon.Ability1Id = orig.Ability1Id;
            mon.Ability1 = orig.Ability1;
            mon.Ability2Id = orig.Ability2Id;
            mon.Ability2 = orig.Ability2;
            mon.AbilityHiddenId = orig.AbilityHiddenId;
            mon.AbilityHidden = orig.AbilityHidden;
            mon.Learnset = orig.Learnset.Select(m => m.Clone()).ToList();
            mon.IsEdited = false;
        }

        _stagedPatches.Remove(mon.Id);
        _originalSnapshots.Remove(mon.Id);

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DiscardAllChanges(List<RomPokemon> pokedex)
    {
        foreach (var mon in pokedex)
        {
            if (_originalSnapshots.TryGetValue(mon.Id, out var orig))
            {
                mon.Ability1Id = orig.Ability1Id;
                mon.Ability1 = orig.Ability1;
                mon.Ability2Id = orig.Ability2Id;
                mon.Ability2 = orig.Ability2;
                mon.AbilityHiddenId = orig.AbilityHiddenId;
                mon.AbilityHidden = orig.AbilityHidden;
                mon.Learnset = orig.Learnset.Select(m => m.Clone()).ToList();
                mon.IsEdited = false;
            }
        }

        _stagedPatches.Clear();
        _originalSnapshots.Clear();

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<AbilityCatalogItem> GetAbilityCatalog(string lang = "")
    {
        bool isEn = (lang == "en") || (string.IsNullOrEmpty(lang) && LocalizationService.Instance.CurrentLanguage == AppLanguage.English);
        if (isEn && _cachedAbilitiesEn != null) return _cachedAbilitiesEn;
        if (!isEn && _cachedAbilitiesEs != null) return _cachedAbilitiesEs;

        var strings = PKHeX.Core.GameInfo.GetStrings(isEn ? "en" : "es");
        var list = new List<AbilityCatalogItem>
        {
            new AbilityCatalogItem { Id = 0, Name = isEn ? "(None / Standard)" : "(Ninguna / Estándar)" }
        };

        for (int i = 1; i < strings.Ability.Count; i++)
        {
            string name = strings.Ability[i];
            if (!string.IsNullOrWhiteSpace(name))
            {
                list.Add(new AbilityCatalogItem { Id = i, Name = name });
            }
        }

        if (isEn) _cachedAbilitiesEn = list;
        else _cachedAbilitiesEs = list;

        return list;
    }

    public IReadOnlyList<MoveCatalogItem> GetMoveCatalog(string lang = "")
    {
        bool isEn = (lang == "en") || (string.IsNullOrEmpty(lang) && LocalizationService.Instance.CurrentLanguage == AppLanguage.English);
        if (isEn && _cachedMovesEn != null) return _cachedMovesEn;
        if (!isEn && _cachedMovesEs != null) return _cachedMovesEs;

        var strings = PKHeX.Core.GameInfo.GetStrings(isEn ? "en" : "es");
        var list = new List<MoveCatalogItem>
        {
            new MoveCatalogItem { Id = 0, Name = isEn ? "(None)" : "(Ninguno)" }
        };

        for (int i = 1; i < strings.Move.Count; i++)
        {
            string name = strings.Move[i];
            if (!string.IsNullOrWhiteSpace(name))
            {
                list.Add(new MoveCatalogItem { Id = i, Name = name });
            }
        }

        if (isEn) _cachedMovesEn = list;
        else _cachedMovesEs = list;

        return list;
    }

    public async Task<(bool Success, string Message, int PatchedCount)> SaveRomChangesAsync(
        string romPath,
        IProgress<(string status, double percent)>? progress = null)
    {
        if (_stagedPatches.Count == 0)
        {
            return (false, "No hay modificaciones pendientes para guardar.", 0);
        }

        if (!File.Exists(romPath))
        {
            return (false, $"El archivo de la ROM no existe: {romPath}", 0);
        }

        string tempJson = Path.Combine(Path.GetTempPath(), $"pokeomni_patch_{Guid.NewGuid():N}.json");
        string tempRom = Path.Combine(Path.GetTempPath(), $"pokeomni_rebuilt_{Guid.NewGuid():N}{Path.GetExtension(romPath)}");

        try
        {
            progress?.Report(("Creando copia de seguridad (.bak) de la ROM...", 10));
            string bakPath = romPath + ".bak";
            try
            {
                File.Copy(romPath, bakPath, overwrite: true);
                SystemLogger.Instance.Info("ROM_EDITOR", $"Backup creado con éxito en: {bakPath}");
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Warning("ROM_EDITOR", $"Aviso al crear backup .bak: {ex.Message}");
            }

            progress?.Report(("Generando archivo de modificaciones...", 25));
            var patchesList = _stagedPatches.Values.ToList();
            string jsonPayload = JsonSerializer.Serialize(patchesList, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(tempJson, jsonPayload, Encoding.UTF8);

            progress?.Report(("Iniciando motor de reconstrucción Java...", 40));
            string javaExe = JavaRuntimeHelper.FindJavaExe();
            string toolsDir = JavaRuntimeHelper.FindToolsDir();
            string pokeRandoJar = Path.Combine(toolsDir, "PokeRandoZX.jar");

            if (!File.Exists(pokeRandoJar))
            {
                return (false, $"No se encontró PokeRandoZX.jar en: {toolsDir}", 0);
            }

            var psi = new ProcessStartInfo
            {
                FileName = javaExe,
                Arguments = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniRomEditor patch-pokemon \"{romPath}\" \"{tempRom}\" \"{tempJson}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            progress?.Report(("Modificando datos binarios y reconstruyendo ROM...", 60));
            SystemLogger.Instance.Info("ROM_EDITOR", $"Ejecutando PokeOmniRomEditor para {patchesList.Count} especies...");

            using var proc = Process.Start(psi);
            if (proc == null)
            {
                return (false, "No se pudo iniciar el proceso de edición de ROM.", 0);
            }

            string stdout = await proc.StandardOutput.ReadToEndAsync();
            string stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();

            progress?.Report(("Verificando archivo ROM reconstruido...", 85));

            int jsonStart = stdout.IndexOf('{');
            int jsonEnd = stdout.LastIndexOf('}');

            if (jsonStart == -1 || jsonEnd == -1 || jsonEnd <= jsonStart)
            {
                string errDetail = !string.IsNullOrWhiteSpace(stderr) ? stderr : stdout;
                SystemLogger.Instance.Error("ROM_EDITOR", $"Error Java al reconstruir ROM: {errDetail}");
                return (false, $"Error al reconstruir ROM: {errDetail}", 0);
            }

            string resultJson = stdout.Substring(jsonStart, jsonEnd - jsonStart + 1);
            using var doc = JsonDocument.Parse(resultJson);
            var root = doc.RootElement;

            bool success = root.TryGetProperty("success", out var s) && s.GetBoolean();
            if (!success)
            {
                string err = root.TryGetProperty("error", out var e) ? e.GetString() ?? "Error desconocido" : "Error desconocido";
                SystemLogger.Instance.Error("ROM_EDITOR", $"Fallo devuelto por PokeOmniRomEditor: {err}");
                return (false, $"Error en la reconstrucción: {err}", 0);
            }

            int patchedCount = root.TryGetProperty("patched_count", out var pc) ? pc.GetInt32() : patchesList.Count;

            if (!File.Exists(tempRom))
            {
                return (false, "El archivo de salida reconstruido no fue generado por el motor.", 0);
            }

            progress?.Report(("Actualizando archivo ROM en disco...", 95));
            // Overwrite the original ROM with the reconstructed ROM
            File.Copy(tempRom, romPath, overwrite: true);

            // Clear staged changes since they are now saved into the ROM
            _stagedPatches.Clear();
            _originalSnapshots.Clear();
            PendingChangesChanged?.Invoke(this, EventArgs.Empty);

            progress?.Report(("¡ROM reconstruida y guardada exitosamente!", 100));
            SystemLogger.Instance.Info("ROM_EDITOR", $"ROM '{Path.GetFileName(romPath)}' actualizada exitosamente con {patchedCount} especies modificadas.");

            return (true, $"ROM actualizada exitosamente con {patchedCount} Pokémon modificados. Se creó una copia de seguridad en {Path.GetFileName(bakPath)}", patchedCount);
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("ROM_EDITOR", $"Excepción al guardar cambios en ROM: {ex.Message}");
            return (false, $"Excepción inesperada: {ex.Message}", 0);
        }
        finally
        {
            // Cleanup temp files
            try { if (File.Exists(tempJson)) File.Delete(tempJson); } catch { }
            try { if (File.Exists(tempRom)) File.Delete(tempRom); } catch { }
        }
    }
}
