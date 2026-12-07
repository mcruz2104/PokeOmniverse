using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

// Copia de los datos que devuelve "PokeOmniSwitchBridge dump" (mismos nombres de propiedad).
public sealed class SwitchDump
{
    public string TitleId { get; set; } = "";
    public string Game { get; set; } = "";
    public List<string> AppliedMods { get; set; } = new();
    public List<SwitchDumpRoute> Routes { get; set; } = new();
    public List<SwitchDumpTrainer> Trainers { get; set; } = new();
    public List<SwitchDumpStatic> Statics { get; set; } = new();
    public List<SwitchDumpPokemon> Pokedex { get; set; } = new();
}

public sealed class SwitchDumpRoute { public int Id { get; set; } public string Name { get; set; } = ""; public List<SwitchDumpZone> Zones { get; set; } = new(); }
public sealed class SwitchDumpZone { public string Type { get; set; } = ""; public string Icon { get; set; } = "trees"; public List<SwitchDumpSlot> Slots { get; set; } = new(); }
public sealed class SwitchDumpSlot { public int Species { get; set; } public string Name { get; set; } = ""; public int Form { get; set; } public int MinLevel { get; set; } public int MaxLevel { get; set; } public int Rate { get; set; } }

public sealed class SwitchDumpTrainer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Class { get; set; } = "";
    public int ClassId { get; set; }
    public List<SwitchDumpTrainerPokemon> Team { get; set; } = new();
}

public sealed class SwitchDumpTrainerPokemon
{
    public int Species { get; set; }
    public string Name { get; set; } = "";
    public int Form { get; set; }
    public int Level { get; set; }
    public int ItemId { get; set; }
    public string Item { get; set; } = "";
    public int AbilityId { get; set; }
    public string Ability { get; set; } = "";
    public int NatureId { get; set; } = -1;
    public string Nature { get; set; } = "";
    public List<int> MoveIds { get; set; } = new();
    public List<string> Moves { get; set; } = new();
}

public sealed class SwitchDumpStatic { public string Category { get; set; } = ""; public int Species { get; set; } public string Name { get; set; } = ""; public int Form { get; set; } public int Level { get; set; } public string Detail { get; set; } = ""; }

public sealed class SwitchDumpPokemon
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Type1 { get; set; } = "";
    public string Type2 { get; set; } = "";
    public int Hp { get; set; }
    public int Atk { get; set; }
    public int Def { get; set; }
    public int SpA { get; set; }
    public int SpD { get; set; }
    public int Spe { get; set; }
    public int Ability1Id { get; set; }
    public string Ability1 { get; set; } = "";
    public int Ability2Id { get; set; }
    public string Ability2 { get; set; } = "";
    public int AbilityHiddenId { get; set; }
    public string AbilityHidden { get; set; } = "";
    public int CatchRate { get; set; }
    public int BaseExp { get; set; }
    public int GenderRatio { get; set; }
    public int Growth { get; set; }
    public List<SwitchDumpLearn> Learnset { get; set; } = new();
    public List<SwitchDumpEvolution> Evolutions { get; set; } = new();
}

public sealed class SwitchDumpLearn { public int Level { get; set; } public int MoveId { get; set; } public string Move { get; set; } = ""; }
public sealed class SwitchDumpEvolution { public int ToId { get; set; } public string ToName { get; set; } = ""; public int Level { get; set; } public string Method { get; set; } = ""; }

/// <summary>
/// Lee los datos reales de un juego de Switch tal y como los ve el emulador:
/// juego base + actualización + mods activos encima. Se guarda en caché y se vuelve a leer
/// solo si cambia la ROM o algún archivo de los mods.
/// </summary>
public static class SwitchDumpService
{
    /// <summary>Juegos que se saben leer de verdad (el resto todavía no).</summary>
    public static bool CanRead(string? titleId) => SwitchBridgeService.IsSupported(titleId);

    public static async Task<(SwitchDump? Dump, string Message)> LoadAsync(DetectedRom detected, IProgress<string>? progress = null)
    {
        try
        {
            return await LoadCoreAsync(detected, progress);
        }
        catch (Exception ex)
        {
            return (null, "No se pudieron leer los datos del juego: " + ex.Message);
        }
    }

    private static async Task<(SwitchDump? Dump, string Message)> LoadCoreAsync(DetectedRom detected, IProgress<string>? progress)
    {
        string? titleId = detected.GameCode;
        if (!CanRead(titleId)) return (null, "Este juego todavía no se puede leer (de momento solo Espada y Escudo).");

        string? bridge = SwitchBridgeService.FindBridge();
        if (bridge == null) return (null, "No se encontró el puente de Switch (carpeta switchbridge junto a la app).");

        string romPath = detected.Switch?.Base?.Path ?? detected.FilePath;
        string baseDir = await SwitchBridgeService.PrepareBaseAsync(bridge, romPath, titleId!, progress);

        var mods = (detected.Switch?.ActiveMods ?? new List<SwitchModInfo>())
            .Where(m => m.HasRomFs).Select(m => m.Path).ToList();
        string cacheFile = Path.Combine(baseDir, $"datos_{Fingerprint(baseDir, mods)}.json");

        if (!File.Exists(cacheFile))
        {
            foreach (var old in Directory.EnumerateFiles(baseDir, "datos_*.json")) TryDelete(old);
            progress?.Report(mods.Count > 0 ? "Leyendo el juego con tu mod..." : "Leyendo el juego...");
            var args = new List<string> { "dump", "--base", baseDir, "--out", cacheFile };
            if (mods.Count > 0) { args.Add("--mods"); args.Add(string.Join("|", mods)); }
            var result = await SwitchBridgeService.RunAsync(bridge, args, progress);
            if (!result.Success || !File.Exists(cacheFile)) return (null, "No se pudieron leer los datos del juego: " + result.Message);
        }

        var dump = JsonSerializer.Deserialize<SwitchDump>(await File.ReadAllTextAsync(cacheFile));
        if (dump == null) return (null, "Los datos leídos del juego están vacíos.");
        string from = dump.AppliedMods.Count > 0 ? $"con el mod {string.Join(" + ", dump.AppliedMods)}" : "juego original, sin mods";
        return (dump, $"Datos leídos de la ROM ({from}).");
    }

    /// <summary>Huella de la base extraída y de cada archivo de los mods (ruta, tamaño y fecha).</summary>
    public static string Fingerprint(string baseDir, IEnumerable<string> modDirs)
    {
        var sb = new StringBuilder();
        string origin = Path.Combine(baseDir, "origen.txt");
        sb.AppendLine(File.Exists(origin) ? File.ReadAllText(origin) : baseDir);
        sb.AppendLine("v1");
        foreach (var mod in modDirs)
        {
            sb.AppendLine(Path.GetFullPath(mod).ToLowerInvariant());
            string romfs = Path.Combine(mod, "romfs");
            if (!Directory.Exists(romfs)) continue;
            foreach (var f in Directory.EnumerateFiles(romfs, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var fi = new FileInfo(f);
                sb.AppendLine($"{Path.GetRelativePath(romfs, f)}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}");
            }
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16].ToLowerInvariant();
    }

    private static void TryDelete(string f) { try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    // ── Conversión a los modelos que usa la app ─────────────────────────────

    public static List<RomRoute> ToRoutes(SwitchDump dump) => dump.Routes.Select(r => new RomRoute
    {
        Id = r.Id,
        Name = r.Name,
        OriginalName = r.Name,
        Zones = r.Zones.Select(z => new RomZone
        {
            Type = z.Type,
            Icon = z.Icon,
            Slots = z.Slots.Select(s => new RomEncounterSlot
            {
                SpeciesId = s.Species, SpeciesName = s.Name, MinLevel = s.MinLevel, MaxLevel = s.MaxLevel, Rate = s.Rate,
            }).ToList(),
        }).ToList(),
    }).ToList();

    private static readonly HashSet<string> RivalNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Paul", "Berto", "Roxy", "Lionel", "Rose", "Lerena", "Hop", "Bede", "Marnie", "Leon", "Oleana",
    };

    public static RomTrainersData ToTrainers(SwitchDump dump, IReadOnlyDictionary<int, SwitchDumpPokemon> dex)
    {
        var data = new RomTrainersData();
        foreach (var t in dump.Trainers)
        {
            string category = t.Class.Contains("Líder", StringComparison.OrdinalIgnoreCase) ? "gym"
                : t.Class.Contains("Campe", StringComparison.OrdinalIgnoreCase) || t.Class.Contains("Presidente", StringComparison.OrdinalIgnoreCase)
                  || t.Class.Contains("Vicepres", StringComparison.OrdinalIgnoreCase) || RivalNames.Contains(t.Name) ? "boss"
                : "regular";

            var trainer = new RomTrainer
            {
                Id = $"sw_{t.Id}",
                Name = t.Name,
                OriginalName = t.Name,
                TrainerClass = t.Class,
                TrainerClassId = t.ClassId,
                Title = string.IsNullOrWhiteSpace(t.Class) ? t.Name : $"{t.Class} {t.Name}",
                Location = $"Entrenador n.º {t.Id}",
                Category = category,
                Team = t.Team.Select(p =>
                {
                    dex.TryGetValue(p.Species, out var info);
                    return new RomTrainerPokemon
                    {
                        SpeciesId = p.Species,
                        SpeciesName = p.Name,
                        Level = p.Level,
                        HeldItemId = p.ItemId,
                        HeldItem = string.IsNullOrWhiteSpace(p.Item) ? "Ninguno" : p.Item,
                        AbilityId = p.AbilityId,
                        Ability = string.IsNullOrWhiteSpace(p.Ability) ? "Habilidad Estándar" : p.Ability,
                        NatureId = p.NatureId,
                        Nature = p.NatureId >= 0 ? p.Nature : "Aleatoria",
                        IsNatureRandom = p.NatureId < 0,
                        MoveIds = p.MoveIds.ToList(),
                        Moves = p.Moves.Where(m => m.Length > 0).ToList(),
                        BaseHp = info?.Hp ?? 0, BaseAtk = info?.Atk ?? 0, BaseDef = info?.Def ?? 0,
                        BaseSpA = info?.SpA ?? 0, BaseSpD = info?.SpD ?? 0, BaseSpe = info?.Spe ?? 0,
                        Bst = info == null ? 0 : info.Hp + info.Atk + info.Def + info.SpA + info.SpD + info.Spe,
                    };
                }).ToList(),
            };
            (category == "gym" ? data.Gym : category == "boss" ? data.Boss : data.Regular).Add(trainer);
        }
        return data;
    }

    public static List<RomStaticPokemon> ToStatics(SwitchDump dump)
    {
        var list = new List<RomStaticPokemon>();
        int slot = 1, starters = 0;
        foreach (var s in dump.Statics)
        {
            // Los tres primeros regalos de nivel 5 son los iniciales (aunque el mod los haya cambiado).
            bool starter = s.Category == "Regalo" && s.Level == 5 && starters < 3;
            string category = starter ? "Inicial" : s.Category;
            var st = new RomStaticPokemon
            {
                SlotId = slot++,
                Category = category,
                Location = s.Detail,
                OriginalSpeciesId = s.Species,
                OriginalSpeciesName = s.Name,
                OriginalLevel = s.Level,
                OriginalForme = s.Form,
                CurrentSpeciesId = s.Species,
                CurrentSpeciesName = s.Name,
                CurrentLevel = s.Level,
                InitialRomSpeciesId = s.Species,
                InitialRomLevel = s.Level,
                IsStarter = starter,
                StarterIndex = starter ? starters : -1,
            };
            if (starter) starters++;
            list.Add(st);
        }
        return list;
    }

    public static List<RomPokemon> ToPokedex(SwitchDump dump) => dump.Pokedex.Select(p => new RomPokemon
    {
        Id = p.Id,
        Name = p.Name,
        Type1 = p.Type1,
        Type2 = p.Type2,
        Type1Es = p.Type1,
        Type2Es = p.Type2,
        Type1Color = TypeColors.GetHexColor(p.Type1),
        Type2Color = TypeColors.GetHexColor(p.Type2),
        Stats = new PokemonStats { Hp = p.Hp, Atk = p.Atk, Def = p.Def, SpA = p.SpA, SpD = p.SpD, Spe = p.Spe },
        Ability1Id = p.Ability1Id, Ability1 = p.Ability1,
        Ability2Id = p.Ability2Id, Ability2 = p.Ability2,
        AbilityHiddenId = p.AbilityHiddenId, AbilityHidden = p.AbilityHidden,
        CatchRate = p.CatchRate,
        BaseExp = p.BaseExp,
        GenderRatio = p.GenderRatio,
        Learnset = p.Learnset.Select(l => new RomLearnsetMove { Level = l.Level, MoveId = l.MoveId, MoveName = l.Move }).ToList(),
        Evolutions = p.Evolutions.Select(e => new RomEvolution { ToId = e.ToId, ToName = e.ToName, Level = e.Level, Method = e.Method }).ToList(),
    }).ToList();
}
