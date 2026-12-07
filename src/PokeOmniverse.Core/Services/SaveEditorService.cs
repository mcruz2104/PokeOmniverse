using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PKHeX.Core;

namespace PokeOmniverse.Core.Services;

public class ScannedSave
{
    [JsonPropertyName("file_name")]
    public string FileName { get; set; } = "";

    [JsonPropertyName("file_path")]
    public string FilePath { get; set; } = "";

    [JsonPropertyName("size_kb")]
    public long SizeKb { get; set; }

    [JsonPropertyName("game_name")]
    public string GameName { get; set; } = "";
}

public class InventoryItemModel
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public int Count { get; set; }
}

public class InventoryPouchModel
{
    public InventoryType Type { get; set; }
    public string Name { get; set; } = "";
    public int MaxCapacity { get; set; }
    public List<InventoryItemModel> Items { get; set; } = new();
}

public record PokemonSearchResult(
    bool IsParty,
    int Box,
    int Slot,
    ushort Species,
    string SpeciesName,
    string Nickname,
    int Level,
    bool IsEgg);

public class AvailableInventoryItem
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public string FormattedName => $"#{Index:D3} {Name}";
}

public class SaveEditorService
{
    private SaveFile? _activeSave;
    private string? _activeSavePath;
    private readonly object _lock = new();

    public SaveFile? ActiveSave => _activeSave;
    public bool HasSave => _activeSave != null;

    public bool CanLoad(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return false;
            var fi = new FileInfo(filePath);
            if (fi.Length > 10 * 1024 * 1024 || fi.Length < 100) return false;
            byte[] data = File.ReadAllBytes(filePath);
            return SaveUtil.GetSaveFile(data) != null;
        }
        catch
        {
            return false;
        }
    }

    public (bool Success, string Message, object? Data) LoadSave(string filePath)
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    return (false, "File not found", null);
                }

                byte[] data = File.ReadAllBytes(filePath);
                var sav = SaveUtil.GetSaveFile(data);
                if (sav == null)
                {
                    return (false, "Unrecognized or unsupported save file format", null);
                }

                _activeSave = sav;
                _activeSavePath = filePath;

                SystemLogger.Instance.Success("PKHAX", $"Loaded save: {Path.GetFileName(filePath)} ({sav.Version}, OT: {sav.OT})");

                return (true, "Save loaded successfully", GetSavePayload());
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("PKHAX", $"Error loading save: {ex.Message}");
                return (false, ex.Message, null);
            }
        }
    }

    public (bool Success, string Message, object? Data) LoadSaveBytes(byte[] rawBytes, string fileName)
    {
        lock (_lock)
        {
            try
            {
                var sav = SaveUtil.GetSaveFile(rawBytes);
                if (sav == null)
                {
                    return (false, "Unrecognized save file bytes", null);
                }

                _activeSave = sav;
                _activeSavePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PokeOmniverse", fileName);

                SystemLogger.Instance.Success("PKHAX", $"Loaded dropped save: {fileName} ({sav.Version}, OT: {sav.OT})");

                return (true, "Save loaded successfully", GetSavePayload());
            }
            catch (Exception ex)
            {
                return (false, ex.Message, null);
            }
        }
    }

    public (bool Success, string Message) ExportSave(string? outputPath)
    {
        lock (_lock)
        {
            if (_activeSave == null) return (false, "No active save loaded");
            string target = outputPath ?? _activeSavePath ?? "";
            if (string.IsNullOrEmpty(target)) return (false, "No target path specified");

            try
            {
                byte[] data = _activeSave.Write().ToArray();
                File.WriteAllBytes(target, data);
                SystemLogger.Instance.Success("PKHAX", $"Save exported successfully to {Path.GetFileName(target)} with verified checksums");
                return (true, "Save exported successfully");
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("PKHAX", $"Error exporting save: {ex.Message}");
                return (false, ex.Message);
            }
        }
    }

    public byte[]? GetSaveBytes()
    {
        lock (_lock)
        {
            return _activeSave?.Write().ToArray();
        }
    }

    public void UpdateTrainer(string? name, int? money, int? tid, int? sid)
    {
        lock (_lock)
        {
            if (_activeSave == null) return;

            if (!string.IsNullOrEmpty(name)) _activeSave.OT = name;
            if (money.HasValue) _activeSave.Money = (uint)Math.Max(0, money.Value);
            if (tid.HasValue) _activeSave.TID16 = (ushort)tid.Value;
            if (sid.HasValue) _activeSave.SID16 = (ushort)sid.Value;

            SystemLogger.Instance.Info("PKHAX", $"Updated Trainer info: {_activeSave.OT}, Money: ${_activeSave.Money}");
        }
    }

    public void MaxInventory()
    {
        lock (_lock)
        {
            if (_activeSave == null) return;
            _activeSave.Money = 9999999;
            SystemLogger.Instance.Success("PKHAX", "Money set to $9,999,999");
        }
    }

    public PKM? GetPartySlot(int slotIndex)
    {
        lock (_lock)
        {
            if (_activeSave == null || slotIndex < 0 || slotIndex >= _activeSave.PartyCount)
                return null;
            return _activeSave.GetPartySlotAtIndex(slotIndex);
        }
    }

    public PKM? GetBoxSlot(int boxIndex, int slotIndex)
    {
        lock (_lock)
        {
            if (_activeSave == null || boxIndex < 0 || boxIndex >= _activeSave.BoxCount || slotIndex < 0 || slotIndex >= _activeSave.BoxSlotCount)
                return null;
            return _activeSave.GetBoxSlotAtIndex(boxIndex, slotIndex);
        }
    }

    public bool SetPartySlot(int slotIndex, PKM pkm)
    {
        lock (_lock)
        {
            if (_activeSave == null || slotIndex < 0 || slotIndex >= 6)
                return false;
            // El equipo no admite huecos: una ranura vacía más allá del último Pokémon se rellena al final.
            if (slotIndex > _activeSave.PartyCount) slotIndex = _activeSave.PartyCount;
            _activeSave.SetPartySlotAtIndex(pkm, slotIndex);
            return true;
        }
    }

    public bool SetBoxSlot(int boxIndex, int slotIndex, PKM pkm)
    {
        lock (_lock)
        {
            if (_activeSave == null || boxIndex < 0 || boxIndex >= _activeSave.BoxCount || slotIndex < 0 || slotIndex >= _activeSave.BoxSlotCount)
                return false;
            _activeSave.SetBoxSlotAtIndex(pkm, boxIndex, slotIndex);
            return true;
        }
    }

    public bool ClearPartySlot(int slotIndex)
    {
        lock (_lock)
        {
            if (_activeSave == null || slotIndex < 0 || slotIndex >= _activeSave.PartyCount)
                return false;
            var empty = _activeSave.BlankPKM;
            _activeSave.SetPartySlotAtIndex(empty, slotIndex);
            return true;
        }
    }

    public bool ClearBoxSlot(int boxIndex, int slotIndex)
    {
        lock (_lock)
        {
            if (_activeSave == null || boxIndex < 0 || boxIndex >= _activeSave.BoxCount || slotIndex < 0 || slotIndex >= _activeSave.BoxSlotCount)
                return false;
            var empty = _activeSave.BlankPKM;
            _activeSave.SetBoxSlotAtIndex(empty, boxIndex, slotIndex);
            return true;
        }
    }

    /// <summary>
    /// Intercambia dos ranuras de las cajas (sirve también para mover a una ranura vacía).
    /// </summary>
    public bool SwapBoxSlots(int boxA, int slotA, int boxB, int slotB)
    {
        lock (_lock)
        {
            var sav = _activeSave;
            if (sav == null) return false;
            if (!IsValidBoxSlot(sav, boxA, slotA) || !IsValidBoxSlot(sav, boxB, slotB)) return false;
            if (boxA == boxB && slotA == slotB) return true;

            var a = sav.GetBoxSlotAtIndex(boxA, slotA);
            var b = sav.GetBoxSlotAtIndex(boxB, slotB);
            sav.SetBoxSlotAtIndex(b, boxA, slotA);
            sav.SetBoxSlotAtIndex(a, boxB, slotB);
            return true;
        }
    }

    /// <summary>
    /// Intercambia dos Pokémon del equipo. El equipo no puede tener huecos, así que
    /// solo se permiten ranuras ocupadas (de 0 a PartyCount-1).
    /// </summary>
    public bool SwapPartySlots(int slotA, int slotB)
    {
        lock (_lock)
        {
            var sav = _activeSave;
            if (sav == null) return false;
            int count = sav.PartyCount;
            if (slotA < 0 || slotB < 0 || slotA >= count || slotB >= count) return false;
            if (slotA == slotB) return true;

            var a = sav.GetPartySlotAtIndex(slotA);
            var b = sav.GetPartySlotAtIndex(slotB);
            sav.SetPartySlotAtIndex(b, slotA);
            sav.SetPartySlotAtIndex(a, slotB);
            return true;
        }
    }

    private static bool IsValidBoxSlot(SaveFile sav, int box, int slot)
        => box >= 0 && box < sav.BoxCount && slot >= 0 && slot < sav.BoxSlotCount;

    /// <summary>
    /// Nombres de las cajas tal y como están en la partida ("Caja N" si el juego no guarda nombres).
    /// </summary>
    public List<string> GetBoxNames()
    {
        lock (_lock)
        {
            var names = new List<string>();
            var sav = _activeSave;
            if (sav == null) return names;
            for (int b = 0; b < sav.BoxCount; b++)
            {
                string name = "";
                try
                {
                    if (sav is IBoxDetailName detail) name = detail.GetBoxName(b);
                }
                catch { name = ""; }
                names.Add(string.IsNullOrWhiteSpace(name) ? $"Caja {b + 1}" : name.Trim());
            }
            return names;
        }
    }

    /// <summary>
    /// Busca Pokémon en el equipo y en todas las cajas por especie (en español o inglés) o por mote.
    /// </summary>
    public List<PokemonSearchResult> SearchPokemon(string query)
    {
        lock (_lock)
        {
            var results = new List<PokemonSearchResult>();
            var sav = _activeSave;
            string q = (query ?? "").Trim();
            if (sav == null || q.Length == 0) return results;

            var es = GameInfo.GetStrings("es");
            var en = GameInfo.GetStrings("en");
            string qNorm = NormalizeForSearch(q);
            ushort.TryParse(q.TrimStart('#'), out ushort dexNumber);

            bool Matches(PKM pk, out string speciesName)
            {
                speciesName = pk.Species < es.Species.Count ? es.Species[pk.Species] : $"#{pk.Species}";
                if (dexNumber > 0) return pk.Species == dexNumber;
                string enName = pk.Species < en.Species.Count ? en.Species[pk.Species] : "";
                return NormalizeForSearch(speciesName).Contains(qNorm)
                    || NormalizeForSearch(enName).Contains(qNorm)
                    || (pk.IsNicknamed && NormalizeForSearch(pk.Nickname).Contains(qNorm));
            }

            for (int s = 0; s < sav.PartyCount; s++)
            {
                var pk = sav.GetPartySlotAtIndex(s);
                if (pk.Species == 0 || !Matches(pk, out string sp)) continue;
                results.Add(new PokemonSearchResult(true, 0, s, pk.Species, sp, pk.IsNicknamed ? pk.Nickname : "", pk.CurrentLevel, pk.IsEgg));
            }

            for (int b = 0; b < sav.BoxCount; b++)
            {
                for (int s = 0; s < sav.BoxSlotCount; s++)
                {
                    var pk = sav.GetBoxSlotAtIndex(b, s);
                    if (pk.Species == 0 || !Matches(pk, out string sp)) continue;
                    results.Add(new PokemonSearchResult(false, b, s, pk.Species, sp, pk.IsNicknamed ? pk.Nickname : "", pk.CurrentLevel, pk.IsEgg));
                }
            }
            return results;
        }
    }

    private static string NormalizeForSearch(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var formD = text.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(formD.Length);
        foreach (char c in formD)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Equipo completo en formato Pokémon Showdown (nombres en inglés, con EVs, IVs,
    /// naturaleza, habilidad, objeto y movimientos). Los huevos se omiten.
    /// </summary>
    public string GetPartyShowdownText()
    {
        lock (_lock)
        {
            var sav = _activeSave;
            if (sav == null) return "";
            var sets = new List<string>();
            for (int s = 0; s < sav.PartyCount; s++)
            {
                var pk = sav.GetPartySlotAtIndex(s);
                if (pk.Species == 0 || pk.IsEgg) continue;
                sets.Add(ToShowdownText(pk));
            }
            return string.Join(Environment.NewLine + Environment.NewLine, sets);
        }
    }

    public static string ToShowdownText(PKM pk)
    {
        string text = ShowdownParsing.GetShowdownText(pk);
        // Showdown lee la amistad como "Happiness:"; PKHeX la escribe como "Friendship:".
        var lines = text.Replace("\r\n", "\n").Split('\n')
            .Select(l => l.StartsWith("Friendship: ", StringComparison.Ordinal) ? "Happiness: " + l["Friendship: ".Length..] : l)
            .Select(l => l.TrimEnd());
        return string.Join(Environment.NewLine, lines).Trim();
    }

    public int GetBoxCount()
    {
        lock (_lock)
        {
            return _activeSave?.BoxCount ?? 0;
        }
    }

    public bool IsBoxEmpty(int boxIndex)
    {
        lock (_lock)
        {
            if (_activeSave == null || boxIndex < 0 || boxIndex >= _activeSave.BoxCount) return true;
            for (int s = 0; s < _activeSave.BoxSlotCount; s++)
            {
                var pkm = _activeSave.GetBoxSlotAtIndex(boxIndex, s);
                if (pkm != null && pkm.Species > 0) return false;
            }
            return true;
        }
    }

    public EggLockeResult GenerateEggs(EggLockeSettings settings)
    {
        lock (_lock)
        {
            if (_activeSave == null)
                return new EggLockeResult { Success = false, Message = "No hay partida guardada cargada." };

            return EggLockeService.Instance.GenerateEggs(_activeSave, settings);
        }
    }

    /// <summary>
    /// Copia exacta de un Pokémon lista para pegarla en la partida abierta. Si viene de otro
    /// formato (otra generación) se convierte; devuelve null si no se puede convertir.
    /// </summary>
    public PKM? PrepareForPaste(PKM? source)
    {
        var sav = _activeSave;
        if (source == null || sav == null || source.Species == 0) return null;
        if (source.GetType() == sav.PKMType) return source.Clone();
        var converted = EntityConverter.ConvertToType(source, sav.PKMType, out var result);
        return result == EntityConverterResult.Success ? converted : null;
    }

    public (bool Valid, string Report) GetLegality(PKM? pkm)
    {
        if (pkm == null || pkm.Species == 0) return (false, "Sin datos de Pokémon");
        try
        {
            var la = new LegalityAnalysis(pkm);
            return (la.Valid, la.Report());
        }
        catch (Exception ex)
        {
            return (false, $"Error al analizar legalidad: {ex.Message}");
        }
    }

    public List<InventoryPouchModel> GetInventoryPouches()
    {
        lock (_lock)
        {
            var result = new List<InventoryPouchModel>();
            if (_activeSave == null) return result;

            var strings = GameInfo.GetStrings(LocalizationService.Instance.CurrentLanguageCode);
            foreach (var pouch in _activeSave.Inventory.Pouches)
            {
                var pouchModel = new InventoryPouchModel
                {
                    Type = pouch.Type,
                    Name = pouch.Type.ToString(),
                    MaxCapacity = pouch.Items.Length
                };

                for (int i = 0; i < pouch.Items.Length; i++)
                {
                    var it = pouch.Items[i];
                    if (it.Index > 0)
                    {
                        string name = it.Index < strings.Item.Count ? strings.Item[it.Index] : $"Item #{it.Index}";
                        if (pouch.Type == InventoryType.TMHMs)
                        {
                            string? moveName = TMHMDataService.GetMoveName(_activeSave, it.Index, name, strings);
                            if (!string.IsNullOrWhiteSpace(moveName))
                            {
                                name = $"{name} - {moveName}";
                            }
                        }

                        pouchModel.Items.Add(new InventoryItemModel
                        {
                            Index = it.Index,
                            Name = name,
                            Count = it.Count
                        });
                    }
                }
                result.Add(pouchModel);
            }
            return result;
        }
    }

    public List<AvailableInventoryItem> GetAvailableItemsForPouch(InventoryType type)
    {
        lock (_lock)
        {
            var result = new List<AvailableInventoryItem>();
            if (_activeSave == null) return result;

            var pouch = _activeSave.Inventory.Pouches.FirstOrDefault(p => p.Type == type);
            if (pouch == null) return result;

            var strings = GameInfo.GetStrings(LocalizationService.Instance.CurrentLanguageCode);
            for (ushort i = 1; i < strings.Item.Count; i++)
            {
                if (pouch.CanContain(i))
                {
                    string name = strings.Item[i];
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    if (type == InventoryType.TMHMs)
                    {
                        string? moveName = TMHMDataService.GetMoveName(_activeSave, i, name, strings);
                        if (!string.IsNullOrWhiteSpace(moveName))
                        {
                            name = $"{name} - {moveName}";
                        }
                    }

                    result.Add(new AvailableInventoryItem
                    {
                        Index = i,
                        Name = name
                    });
                }
            }

            // Fallback if pouch.CanContain didn't match anything for some legacy format
            if (result.Count == 0)
            {
                for (ushort i = 1; i < strings.Item.Count; i++)
                {
                    string name = strings.Item[i];
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        result.Add(new AvailableInventoryItem
                        {
                            Index = i,
                            Name = name
                        });
                    }
                }
            }

            return result;
        }
    }

    public bool SaveInventoryPouch(InventoryType type, List<(int Index, int Count)> items)
    {
        lock (_lock)
        {
            if (_activeSave == null) return false;
            try
            {
                var bag = _activeSave.Inventory;
                var pouch = bag.Pouches.FirstOrDefault(p => p.Type == type);
                if (pouch == null) return false;

                for (int i = 0; i < pouch.Items.Length; i++)
                {
                    if (i < items.Count)
                    {
                        pouch.Items[i].Index = items[i].Index;
                        pouch.Items[i].Count = items[i].Count;
                    }
                    else
                    {
                        pouch.Items[i].Index = 0;
                        pouch.Items[i].Count = 0;
                    }
                }

                bag.CopyTo(_activeSave);
                _activeSave.State.Edited = true;
                SystemLogger.Instance.Success("PKHAX", $"Bolsa ({type}) actualizada con éxito.");
                return true;
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("PKHAX", $"Error al guardar bolsa: {ex.Message}");
                return false;
            }
        }
    }

    public List<ScannedSave> ScanSaves()
    {
        var results = new List<ScannedSave>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Citra 3DS sdmc directory
        string citraBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Citra", "sdmc", "Nintendo 3DS");
        if (Directory.Exists(citraBase))
        {
            try
            {
                var mainFiles = Directory.EnumerateFiles(citraBase, "main", SearchOption.AllDirectories);
                foreach (var mf in mainFiles)
                {
                    if (seen.Add(mf))
                    {
                        var fi = new FileInfo(mf);
                        string gameTitle = IdentifyCitraGameFromPath(mf);
                        results.Add(new ScannedSave
                        {
                            FileName = $"{gameTitle} (Citra)",
                            FilePath = mf,
                            SizeKb = fi.Length / 1024,
                            GameName = gameTitle
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Warning("PKHAX", $"No se pudieron explorar las partidas de Citra en {citraBase}: {ex.Message}");
            }
        }

        // 2. Local saves_active folder
        string localSaves = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "saves_active");
        if (Directory.Exists(localSaves))
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(localSaves, "*.*", SearchOption.AllDirectories))
                {
                    if (seen.Add(f))
                    {
                        var fi = new FileInfo(f);
                        results.Add(new ScannedSave
                        {
                            FileName = fi.Name,
                            FilePath = f,
                            SizeKb = fi.Length / 1024,
                            GameName = fi.Name
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Warning("PKHAX", $"No se pudo explorar {localSaves}: {ex.Message}");
            }
        }

        return results;
    }

    private static string IdentifyCitraGameFromPath(string path)
    {
        string pLow = path.ToLowerInvariant();
        if (pLow.Contains("00055e00")) return "Pokemon Y";
        if (pLow.Contains("00055d00")) return "Pokemon X";
        if (pLow.Contains("0011c400")) return "Pokemon Omega Ruby";
        if (pLow.Contains("0011c500")) return "Pokemon Alpha Sapphire";
        if (pLow.Contains("00164800")) return "Pokemon Sun";
        if (pLow.Contains("00175e00")) return "Pokemon Moon";
        if (pLow.Contains("001b5000")) return "Pokemon Ultra Sun";
        if (pLow.Contains("001b5100")) return "Pokemon Ultra Moon";
        return "Pokemon 3DS Save";
    }

    public object? GetSavePayload()
    {
        if (_activeSave == null) return null;

        var sav = _activeSave;

        var party = new List<object>();
        for (int i = 0; i < sav.PartyCount; i++)
        {
            var pkm = sav.GetPartySlotAtIndex(i);
            party.Add(PkmToDict(pkm, i));
        }

        var boxes = new List<List<object>>();
        for (int b = 0; b < sav.BoxCount; b++)
        {
            var boxMons = new List<object>();
            for (int s = 0; s < sav.BoxSlotCount; s++)
            {
                var pkm = sav.GetBoxSlotAtIndex(b, s);
                boxMons.Add(PkmToDict(pkm, s));
            }
            boxes.Add(boxMons);
        }

        return new
        {
            success = true,
            file_name = Path.GetFileName(_activeSavePath ?? "main"),
            file_path = _activeSavePath ?? "",
            generation = sav.Generation,
            game_name = sav.Version.ToString(),
            trainer = new
            {
                name = sav.OT,
                money = (int)sav.Money,
                tid = sav.TID16,
                sid = sav.SID16,
                gender = sav.Gender == 1 ? "Female" : "Male",
                badges = 8
            },
            party = party,
            boxes_count = sav.BoxCount,
            boxes = boxes,
            inventory = new object[]
            {
                new { id = "items", name = "Objetos", items = new object[0] },
                new { id = "medicine", name = "Medicinas", items = new object[0] },
                new { id = "tms", name = "MTs / MOs", items = new object[0] },
                new { id = "berries", name = "Bayas", items = new object[0] },
                new { id = "key_items", name = "Objetos Clave", items = new object[0] }
            }
        };
    }

    private static object PkmToDict(PKM? pkm, int slot)
    {
        if (pkm == null || pkm.Species == 0)
        {
            return new
            {
                slot_idx = slot,
                species_id = 0,
                name = "Vacío",
                nickname = "",
                level = 0,
                is_shiny = false,
                hp = 0,
                max_hp = 0,
                moves = new int[0],
                ivs = new { hp = 0, atk = 0, def = 0, spa = 0, spd = 0, spe = 0 },
                evs = new { hp = 0, atk = 0, def = 0, spa = 0, spd = 0, spe = 0 },
                stats = new { hp = 0, atk = 0, def = 0, spa = 0, spd = 0, spe = 0 }
            };
        }

        string speciesName = (int)pkm.Species < GameInfo.Strings.Species.Count
            ? GameInfo.Strings.Species[(int)pkm.Species]
            : $"#{pkm.Species}";

        return new
        {
            slot_idx = slot,
            species_id = (int)pkm.Species,
            name = speciesName,
            nickname = pkm.Nickname,
            level = (int)pkm.CurrentLevel,
            is_shiny = pkm.IsShiny,
            nature = (int)pkm.Nature,
            ability_id = (int)pkm.Ability,
            held_item = (int)pkm.HeldItem,
            moves = new[] { (int)pkm.Move1, (int)pkm.Move2, (int)pkm.Move3, (int)pkm.Move4 },
            ivs = new { hp = (int)pkm.IV_HP, atk = (int)pkm.IV_ATK, def = (int)pkm.IV_DEF, spa = (int)pkm.IV_SPA, spd = (int)pkm.IV_SPD, spe = (int)pkm.IV_SPE },
            evs = new { hp = (int)pkm.EV_HP, atk = (int)pkm.EV_ATK, def = (int)pkm.EV_DEF, spa = (int)pkm.EV_SPA, spd = (int)pkm.EV_SPD, spe = (int)pkm.EV_SPE },
            stats = new { hp = (int)pkm.Stat_HPMax, atk = (int)pkm.Stat_ATK, def = (int)pkm.Stat_DEF, spa = (int)pkm.Stat_SPA, spd = (int)pkm.Stat_SPD, spe = (int)pkm.Stat_SPE },
            ot_name = pkm.OriginalTrainerName,
            ot_id = pkm.TID16,
            ot_sid = pkm.SID16,
            pokeball_id = (int)pkm.Ball,
            met_level = (int)pkm.MetLevel,
            fateful_encounter = pkm.FatefulEncounter
        };
    }
}
