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

public class FieldItemEditorService
{
    private static FieldItemEditorService? _instance;
    public static FieldItemEditorService Instance => _instance ??= new FieldItemEditorService();

    private readonly Dictionary<int, RomFieldItemPatch> _stagedPatches = new();
    private readonly Dictionary<int, (int ItemId, string Name)> _originalSnapshots = new();

    public bool HasPendingChanges => _stagedPatches.Count > 0;
    public int PendingChangesCount => _stagedPatches.Count;

    public event EventHandler? PendingChangesChanged;

    public void StageItem(RomRouteItem item, int newItemId, string newItemName)
    {
        if (newItemId <= 0 || !item.IsEditable) return;

        if (!_originalSnapshots.ContainsKey(item.SlotId))
        {
            _originalSnapshots[item.SlotId] = (item.ItemId, item.Name);
        }

        var orig = _originalSnapshots[item.SlotId];
        if (orig.ItemId == newItemId)
        {
            _stagedPatches.Remove(item.SlotId);
            item.ItemId = orig.ItemId;
            item.Name = orig.Name;
            item.IsEdited = false;
        }
        else
        {
            _stagedPatches[item.SlotId] = new RomFieldItemPatch
            {
                SlotId = item.SlotId,
                ItemId = newItemId
            };

            item.ItemId = newItemId;
            item.Name = newItemName;
            item.IsEdited = true;
        }

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DiscardItemChanges(RomRouteItem item)
    {
        if (_originalSnapshots.TryGetValue(item.SlotId, out var orig))
        {
            item.ItemId = orig.ItemId;
            item.Name = orig.Name;
            item.IsEdited = false;
        }

        _stagedPatches.Remove(item.SlotId);
        _originalSnapshots.Remove(item.SlotId);

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DiscardAllChanges(IEnumerable<RomRoute> routes)
    {
        foreach (var r in routes)
        {
            foreach (var item in r.Items)
            {
                if (_originalSnapshots.TryGetValue(item.SlotId, out var orig))
                {
                    item.ItemId = orig.ItemId;
                    item.Name = orig.Name;
                    item.IsEdited = false;
                }
            }
        }

        _stagedPatches.Clear();
        _originalSnapshots.Clear();

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<(bool Success, string Message, int PatchedCount)> SaveFieldItemChangesAsync(
        string romPath,
        IProgress<(string status, double percent)>? progress = null)
    {
        if (_stagedPatches.Count == 0)
        {
            return (false, "No hay modificaciones pendientes en objetos.", 0);
        }

        if (!File.Exists(romPath))
        {
            return (false, $"El archivo de la ROM no existe: {romPath}", 0);
        }

        string tempJson = Path.Combine(Path.GetTempPath(), $"pokeomni_field_items_{Guid.NewGuid():N}.json");
        string tempRom = Path.Combine(Path.GetTempPath(), $"pokeomni_rebuilt_{Guid.NewGuid():N}{Path.GetExtension(romPath)}");

        try
        {
            progress?.Report(("Creando copia de seguridad (.bak) de la ROM...", 10));
            string bakPath = romPath + ".bak";
            try
            {
                File.Copy(romPath, bakPath, overwrite: true);
                SystemLogger.Instance.Info("FIELD_ITEM_EDITOR", $"Backup creado con éxito en: {bakPath}");
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Warning("FIELD_ITEM_EDITOR", $"Aviso al crear backup .bak: {ex.Message}");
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
                Arguments = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniRomEditor patch-field-items \"{romPath}\" \"{tempRom}\" \"{tempJson}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            progress?.Report(("Modificando objetos del suelo y reconstruyendo ROM...", 60));
            SystemLogger.Instance.Info("FIELD_ITEM_EDITOR", $"Ejecutando PokeOmniRomEditor para {patchesList.Count} objetos...");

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

            if (jsonStart >= 0 && jsonEnd > jsonStart)
            {
                string jsonResponse = stdout.Substring(jsonStart, jsonEnd - jsonStart + 1);
                using var doc = JsonDocument.Parse(jsonResponse);
                var root = doc.RootElement;

                bool success = root.TryGetProperty("success", out var sProp) && sProp.GetBoolean();
                if (success)
                {
                    int itemsUpdated = root.TryGetProperty("items_updated", out var countProp) ? countProp.GetInt32() : patchesList.Count;

                    if (File.Exists(tempRom) && new FileInfo(tempRom).Length > 0)
                    {
                        progress?.Report(("Reemplazando ROM original por la versión modificada...", 95));
                        File.Copy(tempRom, romPath, overwrite: true);

                        _stagedPatches.Clear();
                        _originalSnapshots.Clear();
                        PendingChangesChanged?.Invoke(this, EventArgs.Empty);

                        progress?.Report(("¡ROM modificada con éxito!", 100));
                        SystemLogger.Instance.Info("FIELD_ITEM_EDITOR", $"Guardado exitoso: {itemsUpdated} objetos modificados.");
                        return (true, $"Se han guardado y aplicado {itemsUpdated} objeto(s) con éxito en la ROM.", itemsUpdated);
                    }
                    else
                    {
                        return (false, "El archivo ROM temporal generado está vacío o no existe.", 0);
                    }
                }
                else
                {
                    string error = root.TryGetProperty("error", out var errProp) ? errProp.GetString() ?? "Error desconocido" : stdout;
                    return (false, $"Error del motor Java: {error}", 0);
                }
            }

            return (false, $"Error inesperado al ejecutar el motor Java.\n\nSalida: {stdout}\nError: {stderr}", 0);
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("FIELD_ITEM_EDITOR", $"Excepción en SaveFieldItemChangesAsync: {ex.Message}");
            return (false, $"Error interno al guardar: {ex.Message}", 0);
        }
        finally
        {
            try { if (File.Exists(tempJson)) File.Delete(tempJson); } catch { }
            try { if (File.Exists(tempRom)) File.Delete(tempRom); } catch { }
        }
    }
}
