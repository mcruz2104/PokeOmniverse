using pkNX.Containers;
using pkNX.Game;
using pkNX.Structures;
using pkNX.Structures.FlatBuffers;
using pkNX.Structures.FlatBuffers.SWSH;

namespace PokeOmniverse.SwitchBridge;

// Datos del juego tal y como los ve el emulador (base + actualización + mods activos),
// para el explorador de rutas, entrenadores, estáticos y Pokédex de la app.

public sealed class SwitchDump
{
    public string TitleId { get; set; } = "";
    public string Game { get; set; } = "";
    public List<string> AppliedMods { get; set; } = new();
    public List<DumpRoute> Routes { get; set; } = new();
    public List<DumpTrainer> Trainers { get; set; } = new();
    public List<DumpStatic> Statics { get; set; } = new();
    public List<DumpPokemon> Pokedex { get; set; } = new();
}

public sealed class DumpRoute
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<DumpZone> Zones { get; set; } = new();
}

public sealed class DumpZone
{
    public string Type { get; set; } = "";
    public string Icon { get; set; } = "trees";
    public List<DumpSlot> Slots { get; set; } = new();
}

public sealed class DumpSlot
{
    public int Species { get; set; }
    public string Name { get; set; } = "";
    public int Form { get; set; }
    public int MinLevel { get; set; }
    public int MaxLevel { get; set; }
    public int Rate { get; set; }
}

public sealed class DumpTrainer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Class { get; set; } = "";
    public int ClassId { get; set; }
    public List<DumpTrainerPokemon> Team { get; set; } = new();
}

public sealed class DumpTrainerPokemon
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

public sealed class DumpStatic
{
    public string Category { get; set; } = "";
    public int Species { get; set; }
    public string Name { get; set; } = "";
    public int Form { get; set; }
    public int Level { get; set; }
    public string Detail { get; set; } = "";
}

public sealed class DumpPokemon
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
    public List<DumpLearn> Learnset { get; set; } = new();
    public List<DumpEvolution> Evolutions { get; set; } = new();
}

public sealed class DumpLearn
{
    public int Level { get; set; }
    public int MoveId { get; set; }
    public string Move { get; set; } = "";
}

public sealed class DumpEvolution
{
    public int ToId { get; set; }
    public string ToName { get; set; } = "";
    public int Level { get; set; }
    public string Method { get; set; } = "";
}

/// <summary>Lee Espada/Escudo con pkNX y lo pasa a <see cref="SwitchDump"/>.</summary>
public static class SwshDumper
{
    // Orden de las subtablas de cada zona en Espada/Escudo.
    private static readonly string[] SubTableNames =
    {
        "Normal", "Nublado", "Lluvia", "Tormenta", "Sol intenso", "Nieve", "Ventisca", "Tormenta de arena", "Niebla",
        "Árboles que se mueven", "Pesca",
    };

    public static SwitchDump Dump(GameManagerSWSH rom, string titleId)
    {
        var species = rom.GetStrings(TextName.SpeciesNames);
        var moves = rom.GetStrings(TextName.MoveNames);
        var items = rom.GetStrings(TextName.ItemNames);
        var abilities = rom.GetStrings(TextName.AbilityNames);
        var natures = rom.GetStrings(TextName.Natures);
        string S(int i) => At(species, i, $"#{i}");

        var dump = new SwitchDump { TitleId = titleId, Game = rom.Game == GameVersion.SW ? "Espada" : "Escudo" };
        dump.Routes = Routes(rom, S);
        dump.Trainers = Trainers(rom, S, i => At(moves, i, ""), i => At(items, i, ""), i => At(abilities, i, ""), i => At(natures, i, ""));
        dump.Statics = Statics(rom, S);
        dump.Pokedex = Pokedex(rom, S, i => At(moves, i, $"Movimiento {i}"), i => At(abilities, i, ""), i => At(items, i, $"objeto {i}"));
        return dump;
    }

    private static string At(string[] list, int i, string fallback) =>
        i >= 0 && i < list.Length && !string.IsNullOrWhiteSpace(list[i]) ? list[i] : fallback;

    // ── Salvajes ─────────────────────────────────────────────────────────────

    private static List<DumpRoute> Routes(GameManagerSWSH rom, Func<int, string> name)
    {
        // k = Espada, t = Escudo. "symbol" son los que se ven por el campo; los otros salen de la hierba.
        string v = rom.Game == GameVersion.SW ? "k" : "t";
        var archives = new[] { ($"encount_{v}.bin", "hierba"), ($"encount_symbol_{v}.bin", "a la vista") };

        var locations = rom.GetStrings(TextName.metlist_00000);
        var pack = new GFPack(rom.GetFile(GameFile.WildData)[0]);
        var byPlace = new Dictionary<string, DumpRoute>();
        var order = new List<string>();

        foreach (var (file, kind) in archives)
        {
            if (pack.GetIndexFileName(file) < 0) continue;
            var archive = FlatBufferConverter.DeserializeFrom<EncounterArchive>(pack.GetDataFileName(file));
            foreach (var table in archive.EncounterTables)
            {
                var (place, area) = ZoneNames.Get(table.ZoneID, locations);
                if (!byPlace.TryGetValue(place, out var route))
                {
                    route = new DumpRoute { Name = place };
                    byPlace[place] = route;
                    order.Add(place);
                }

                // Las 9 primeras subtablas son climas y suelen repetirse: las iguales se juntan.
                // Árboles que se mueven (9) y pesca (10) van siempre aparte.
                var groups = new List<(List<string> Names, DumpZone Zone, string Key)>();
                for (int i = 0; i < table.SubTables.Count; i++)
                {
                    var sub = table.SubTables[i];
                    var slots = sub.Slots.Where(s => s.Species > 0 && s.Probability > 0)
                        .GroupBy(s => (s.Species, s.Form))
                        .Select(g => new DumpSlot
                        {
                            Species = g.Key.Species, Form = g.Key.Form, Name = name(g.Key.Species),
                            MinLevel = sub.LevelMin, MaxLevel = sub.LevelMax, Rate = g.Sum(s => s.Probability),
                        })
                        .OrderByDescending(s => s.Rate).ThenBy(s => s.Species).ToList();
                    if (slots.Count == 0) continue;

                    bool weather = i < 9;
                    string key = (weather ? "w" : "x" + i) + ":" + string.Join(";", slots.Select(s => $"{s.Species}/{s.Form}/{s.Rate}/{s.MinLevel}/{s.MaxLevel}"));
                    string label = i < SubTableNames.Length ? SubTableNames[i] : $"Tabla {i}";
                    var same = groups.FirstOrDefault(g => g.Key == key);
                    if (same.Zone != null) { same.Names.Add(label); continue; }
                    string icon = i == 10 ? "water" : i == 9 ? "trees" : area.StartsWith("surf") ? "water" : kind == "a la vista" ? "eye" : "grass";
                    groups.Add((new List<string> { label }, new DumpZone { Icon = icon, Slots = slots }, key));
                }

                int weatherGroups = groups.Count(g => g.Key.StartsWith("w:"));
                foreach (var (names, zone, key) in groups)
                {
                    string what = key.StartsWith("w:")
                        ? (weatherGroups == 1 ? "" : names.Count >= 5 ? "resto de climas" : string.Join(", ", names).ToLowerInvariant())
                        : names[0].ToLowerInvariant();
                    var parts = new[] { Capitalize(kind), area, what }.Where(p => p.Length > 0);
                    zone.Type = string.Join(" · ", parts);
                    route.Zones.Add(zone);
                }
            }
        }

        var list = order.Select(p => byPlace[p]).Where(r => r.Zones.Count > 0).ToList();
        for (int i = 0; i < list.Count; i++) list[i].Id = i + 1;
        return list;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    // ── Entrenadores ─────────────────────────────────────────────────────────

    private static List<DumpTrainer> Trainers(GameManagerSWSH rom, Func<int, string> name, Func<int, string> move,
        Func<int, string> item, Func<int, string> ability, Func<int, string> nature)
    {
        var editor = new TrainerEditor
        {
            ReadClass = data => new TrainerClass8(data),
            ReadPoke = data => new TrainerPoke8(data),
            ReadTrainer = data => new TrainerData8(data),
            ReadTeam = TrainerPoke8.ReadTeam,
            WriteTeam = TrainerPoke8.WriteTeam,
            TrainerData = rom.GetFilteredFolder(GameFile.TrainerSpecData, f => f.EndsWith(".bin")),
            TrainerPoke = rom.GetFilteredFolder(GameFile.TrainerSpecPoke, f => f.EndsWith(".bin")),
            TrainerClass = rom.GetFilteredFolder(GameFile.TrainerSpecClass, f => f.EndsWith(".bin")),
        };
        editor.Initialize();
        var trainers = editor.LoadAll();
        var names = rom.GetStrings(TextName.TrainerNames);
        var classes = rom.GetStrings(TextName.TrainerClasses);
        var personal = rom.Data.PersonalData;

        var list = new List<DumpTrainer>();
        for (int i = 0; i < trainers.Length; i++)
        {
            var t = trainers[i];
            if (t.Team.Count == 0) continue;
            var dt = new DumpTrainer
            {
                Id = i,
                Name = At(names, i, $"Entrenador {i}"),
                ClassId = t.Self.Class,
                Class = At(classes, t.Self.Class, ""),
            };
            foreach (var p in t.Team)
            {
                var pk = (TrainerPoke8)p;
                if (pk.Species <= 0) continue;
                var info = (PersonalInfo8SWSH)personal.GetFormEntry((ushort)pk.Species, (byte)pk.Form);
                int abilityId = pk.Ability switch { 1 => info.Ability1, 2 => info.Ability2, 3 or 4 => info.AbilityH, _ => 0 };
                var moveIds = new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }.Where(m => m > 0).ToList();
                dt.Team.Add(new DumpTrainerPokemon
                {
                    Species = pk.Species, Form = pk.Form, Name = name(pk.Species), Level = pk.Level,
                    ItemId = pk.HeldItem, Item = pk.HeldItem > 0 ? item(pk.HeldItem) : "",
                    AbilityId = abilityId, Ability = abilityId > 0 ? ability(abilityId) : "",
                    NatureId = pk.Nature < 25 ? pk.Nature : -1, Nature = pk.Nature < 25 ? nature(pk.Nature) : "",
                    MoveIds = moveIds, Moves = moveIds.Select(move).ToList(),
                });
            }
            if (dt.Team.Count > 0) list.Add(dt);
        }
        return list;
    }

    // ── Estáticos, regalos e intercambios ────────────────────────────────────

    private static List<DumpStatic> Statics(GameManagerSWSH rom, Func<int, string> name)
    {
        var list = new List<DumpStatic>();

        var gifts = FlatBufferConverter.DeserializeFrom<EncounterGiftArchive>(rom.GetFile(GameFile.EncounterTableGift)[0]);
        foreach (var g in gifts.Table.Where(g => g.Species > 0))
            list.Add(new DumpStatic { Category = g.IsEgg != 0 ? "Huevo" : "Regalo", Species = g.Species, Form = g.Form, Name = name(g.Species), Level = g.Level });

        var statics = FlatBufferConverter.DeserializeFrom<EncounterStaticArchive>(rom.GetFile(GameFile.EncounterTableStatic)[0]);
        foreach (var s in statics.Table.Where(s => s.Species > 0))
            list.Add(new DumpStatic { Category = "Estático", Species = s.Species, Form = s.Form, Name = name(s.Species), Level = s.Level, Detail = s.EncounterScenario.ToString() });

        var trades = FlatBufferConverter.DeserializeFrom<EncounterTradeArchive>(rom.GetFile(GameFile.EncounterTableTrade)[0]);
        foreach (var t in trades.Table.Where(t => t.Species > 0))
            list.Add(new DumpStatic { Category = "Intercambio", Species = t.Species, Form = t.Form, Name = name(t.Species), Level = t.Level, Detail = $"Pide {name(t.RequiredSpecies)}" });

        return list;
    }

    // ── Pokédex (estadísticas, tipos, habilidades, movimientos y evoluciones del juego con el mod) ──

    private static List<DumpPokemon> Pokedex(GameManagerSWSH rom, Func<int, string> name, Func<int, string> move,
        Func<int, string> ability, Func<int, string> item)
    {
        var personal = rom.Data.PersonalData;
        var types = rom.GetStrings(TextName.TypeNames);
        var learn = rom.Data.LevelUpData.LoadAll();
        var evos = rom.Data.EvolutionData.LoadAll();
        var list = new List<DumpPokemon>();

        for (int s = 1; s <= personal.MaxSpeciesID; s++)
        {
            var p = (PersonalInfo8SWSH)personal.GetFormEntry((ushort)s, 0);
            if (p.HP == 0) continue;
            var dp = new DumpPokemon
            {
                Id = s, Name = name(s),
                Type1 = At(types, (int)p.Type1, p.Type1.ToString()),
                Type2 = p.Type2 == p.Type1 ? "" : At(types, (int)p.Type2, p.Type2.ToString()),
                Hp = p.HP, Atk = p.ATK, Def = p.DEF, SpA = p.SPA, SpD = p.SPD, Spe = p.SPE,
                Ability1Id = p.Ability1, Ability1 = ability(p.Ability1),
                Ability2Id = p.Ability2, Ability2 = p.Ability2 != p.Ability1 ? ability(p.Ability2) : "",
                AbilityHiddenId = p.AbilityH, AbilityHidden = ability(p.AbilityH),
                CatchRate = p.CatchRate, BaseExp = p.BaseEXP, GenderRatio = p.Gender, Growth = p.EXPGrowth,
            };
            if (s < learn.Length)
            {
                var ls = learn[s];
                for (int m = 0; m < ls.Moves.Length && m < ls.Levels.Length; m++)
                    dp.Learnset.Add(new DumpLearn { Level = ls.Levels[m], MoveId = ls.Moves[m], Move = move(ls.Moves[m]) });
            }
            if (s < evos.Length)
            {
                foreach (var e in evos[s].PossibleEvolutions.Where(e => e.HasData))
                    dp.Evolutions.Add(new DumpEvolution { ToId = e.Species, ToName = name(e.Species), Level = e.Level, Method = Evolution(e, item) });
            }
            list.Add(dp);
        }
        return list;
    }

    private static string Evolution(EvolutionMethod e, Func<int, string> item) => e.Method switch
    {
        EvolutionType.LevelUp => e.Level > 0 ? $"Nivel {e.Level}" : "Subir de nivel",
        EvolutionType.UseItem => $"Usar {item(e.Argument)}",
        EvolutionType.Trade => "Intercambio",
        EvolutionType.TradeHeldItem => $"Intercambio con {item(e.Argument)}",
        EvolutionType.LevelUpFriendship or EvolutionType.LevelUpFriendshipMorning or EvolutionType.LevelUpFriendshipNight => "Amistad",
        EvolutionType.LevelUpHeldItemDay => $"Subir de nivel de día con {item(e.Argument)}",
        EvolutionType.LevelUpHeldItemNight => $"Subir de nivel de noche con {item(e.Argument)}",
        _ => e.Level > 0 ? $"{e.Method} (Nv. {e.Level})" : e.Method.ToString(),
    };
}
