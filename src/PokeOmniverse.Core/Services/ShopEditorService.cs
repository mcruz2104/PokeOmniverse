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

public class ShopEditorService
{
    private static ShopEditorService? _instance;
    public static ShopEditorService Instance => _instance ??= new ShopEditorService();

    private readonly Dictionary<int, List<int>> _stagedShopItems = new();
    private readonly Dictionary<int, int> _stagedItemPrices = new();
    private bool _applyBalancedPrices = false;

    private readonly Dictionary<int, RomShop> _originalShops = new();
    private readonly Dictionary<int, RomItemPrice> _originalPrices = new();

    public bool HasPendingChanges => _stagedShopItems.Count > 0 || _stagedItemPrices.Count > 0 || _applyBalancedPrices;
    public int PendingChangesCount => _stagedShopItems.Count + _stagedItemPrices.Count + (_applyBalancedPrices ? 1 : 0);

    public event EventHandler? PendingChangesChanged;

    public void Initialize(IEnumerable<RomShop> shops, IEnumerable<RomItemPrice> items)
    {
        _stagedShopItems.Clear();
        _stagedItemPrices.Clear();
        _applyBalancedPrices = false;
        _originalShops.Clear();
        _originalPrices.Clear();

        foreach (var s in shops)
        {
            _originalShops[s.Id] = s.Clone();
        }

        foreach (var it in items)
        {
            it.OriginalBuyPrice = it.BuyPrice;
            _originalPrices[it.Id] = it.Clone();
        }

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void StageShopItems(RomShop shop, List<int> itemIds)
    {
        if (!_originalShops.ContainsKey(shop.Id))
        {
            _originalShops[shop.Id] = shop.Clone();
        }

        _stagedShopItems[shop.Id] = new List<int>(itemIds);
        shop.IsEdited = true;

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void StageItemPrice(RomItemPrice item, int newBuyPrice)
    {
        if (!_originalPrices.ContainsKey(item.Id))
        {
            _originalPrices[item.Id] = item.Clone();
        }

        var original = _originalPrices[item.Id];
        if (newBuyPrice == original.BuyPrice)
        {
            _stagedItemPrices.Remove(item.Id);
        }
        else
        {
            _stagedItemPrices[item.Id] = Math.Max(0, newBuyPrice);
        }

        item.BuyPrice = Math.Max(0, newBuyPrice);
        item.SellPrice = item.BuyPrice / 2;

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ApplyPriceMultiplier(double multiplier, IEnumerable<RomItemPrice> items)
    {
        foreach (var item in items)
        {
            if (item.BuyPrice <= 0) continue;

            int rawNew = (int)Math.Round(item.BuyPrice * multiplier);
            // Round to nearest 10 ₽ for clean in-game prices
            int rounded = Math.Max(10, (int)(Math.Round(rawNew / 10.0) * 10));
            StageItemPrice(item, rounded);
        }
    }

    public void ApplyBalancedPricesFlag()
    {
        _applyBalancedPrices = true;
        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DiscardAllChanges(List<RomShop> activeShops, List<RomItemPrice> activeItems)
    {
        foreach (var shop in activeShops)
        {
            if (_originalShops.TryGetValue(shop.Id, out var orig))
            {
                shop.Items = orig.Items.Select(i => i.Clone()).ToList();
                shop.IsEdited = false;
            }
        }

        foreach (var item in activeItems)
        {
            if (_originalPrices.TryGetValue(item.Id, out var orig))
            {
                item.BuyPrice = orig.BuyPrice;
                item.SellPrice = orig.SellPrice;
            }
        }

        _stagedShopItems.Clear();
        _stagedItemPrices.Clear();
        _applyBalancedPrices = false;

        PendingChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<(bool Success, string Message, int ShopsUpdated, int PricesUpdated)> SaveRomChangesAsync(
        string romPath,
        IProgress<(string message, int percent)>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(romPath) || !File.Exists(romPath))
        {
            return (false, "Ruta de ROM inválida o no encontrada.", 0, 0);
        }

        string tempJson = Path.Combine(Path.GetTempPath(), $"pokeomni_shops_patch_{Guid.NewGuid():N}.json");
        string ext = Path.GetExtension(romPath);
        string tempRom = Path.Combine(Path.GetTempPath(), $"pokeomni_rebuilt_shop_{Guid.NewGuid():N}{ext}");

        try
        {
            progress?.Report(("Creando copia de seguridad de la ROM...", 10));
            string bakPath = romPath + ".bak";
            if (!File.Exists(bakPath))
            {
                File.Copy(romPath, bakPath, overwrite: false);
                SystemLogger.Instance.Info("SHOP_EDITOR", $"Backup de ROM guardado en: {Path.GetFileName(bakPath)}");
            }

            progress?.Report(("Generando archivo de modificaciones de tiendas y precios...", 25));

            var payload = new RomShopSavePayload
            {
                ApplyBalancedPrices = _applyBalancedPrices
            };

            foreach (var kvp in _stagedShopItems)
            {
                payload.Shops.Add(new RomShopPatch
                {
                    Id = kvp.Key,
                    Items = kvp.Value
                });
            }

            foreach (var kvp in _stagedItemPrices)
            {
                payload.Prices.Add(new RomItemPricePatch
                {
                    Id = kvp.Key,
                    BuyPrice = kvp.Value
                });
            }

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
                Arguments = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniRomEditor patch-shops \"{romPath}\" \"{tempRom}\" \"{tempJson}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            progress?.Report(("Escribiendo datos binarios de tiendas y precios en la ROM...", 60));
            SystemLogger.Instance.Info("SHOP_EDITOR", $"Ejecutando PokeOmniRomEditor patch-shops ({payload.Shops.Count} tiendas, {payload.Prices.Count} precios)...");

            using var proc = Process.Start(psi);
            if (proc == null)
            {
                return (false, "No se pudo iniciar el proceso de edición de tiendas.", 0, 0);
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
                SystemLogger.Instance.Error("SHOP_EDITOR", $"Error Java al reconstruir tiendas: {errDetail}");
                return (false, $"Error al reconstruir ROM: {errDetail}", 0, 0);
            }

            string resultJson = stdout.Substring(jsonStart, jsonEnd - jsonStart + 1);
            using var doc = JsonDocument.Parse(resultJson);
            var root = doc.RootElement;

            bool success = root.TryGetProperty("success", out var s) && s.GetBoolean();
            if (!success)
            {
                string err = root.TryGetProperty("error", out var e) ? e.GetString() ?? "Error desconocido" : "Error desconocido";
                SystemLogger.Instance.Error("SHOP_EDITOR", $"Fallo devuelto por PokeOmniRomEditor: {err}");
                return (false, $"Error en la reconstrucción: {err}", 0, 0);
            }

            int shopsUpdated = root.TryGetProperty("shops_updated", out var su) ? su.GetInt32() : payload.Shops.Count;
            int pricesUpdated = root.TryGetProperty("prices_updated", out var pu) ? pu.GetInt32() : payload.Prices.Count;

            if (!File.Exists(tempRom))
            {
                return (false, "El archivo de salida reconstruido no fue generado por el motor.", 0, 0);
            }

            progress?.Report(("Reemplazando ROM original con versión actualizada...", 95));
            File.Copy(tempRom, romPath, overwrite: true);

            // Clear staged
            _stagedShopItems.Clear();
            _stagedItemPrices.Clear();
            _applyBalancedPrices = false;
            PendingChangesChanged?.Invoke(this, EventArgs.Empty);

            progress?.Report(("¡ROM actualizada y guardada con éxito!", 100));
            SystemLogger.Instance.Success("SHOP_EDITOR", $"ROM '{Path.GetFileName(romPath)}' actualizada: {shopsUpdated} tiendas y {pricesUpdated} precios guardados.");

            return (true, $"ROM actualizada exitosamente con {shopsUpdated} tiendas y {pricesUpdated} precios modificados.", shopsUpdated, pricesUpdated);
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("SHOP_EDITOR", $"Excepción al guardar cambios en ROM: {ex.Message}");
            return (false, $"Excepción inesperada: {ex.Message}", 0, 0);
        }
        finally
        {
            try { if (File.Exists(tempJson)) File.Delete(tempJson); } catch { }
            try { if (File.Exists(tempRom)) File.Delete(tempRom); } catch { }
        }
    }
}
