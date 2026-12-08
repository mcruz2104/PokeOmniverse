using System.Text;
using pkNX.Containers;
using pkNX.Game;
using pkNX.Randomization;
using pkNX.Structures;
using pkNX.Structures.FlatBuffers;
using pkNX.Structures.FlatBuffers.SWSH;
using RandUtil = pkNX.Randomization.Util;

namespace PokeOmniverse.SwitchBridge;

/// <summary>
/// Randomizer de Espada/Escudo sobre una copia de trabajo del romfs. Recibe las mismas opciones
/// que el randomizer de las demás generaciones (claves estilo PokeRandoZX) y las traduce a los
/// datos de la 8.ª generación. Lee y escribe con pkNX; los cambios se guardan con GameManager.SaveAll.
/// </summary>
public sealed class SwshRandomizer
{
    private static readonly int[] StarterSpecies = { 810, 813, 816 }; // Grookey, Scorbunny, Sobble
    private static readonly string[] WildArchiveNames = { "encount_k.bin", "encount_t.bin", "encount_symbol_k.bin", "encount_symbol_t.bin" };
    private static readonly string[] TypeNames =
        { "Normal", "Lucha", "Volador", "Veneno", "Tierra", "Roca", "Bicho", "Fantasma", "Acero", "Fuego", "Agua", "Planta", "Eléctrico", "Psíquico", "Hielo", "Dragón", "Siniestro", "Hada" };
    /// <summary>Posición = valor de EXPGrowth en los datos del juego.</summary>
    private static readonly string[] ExpCurves = { "Medium Fast", "Erratic", "Fluctuating", "Medium Slow", "Fast", "Slow" };
    private static readonly string[] ExpCurvesEs = { "Medio rápido", "Errático", "Fluctuante", "Medio lento", "Rápido", "Lento" };
    private const int SlowCurve = 5;
    private const int MaxAbility = 267;
    private const int WonderGuard = 25;
    private static readonly int[] TrappingAbilities = { 23, 42, 71 };                   // Sombra Trampa, Imán, Trampa Arena
    private static readonly int[] NegativeAbilities = { 54, 100, 103, 112, 129 };       // Ausente, Rezagado, Zoquete, Inicio Lento, Flaqueza
    private static readonly int[] BadAbilities = { 35, 50, 53, 57, 58, 107, 108, 118, 119, 131, 132, 140, 180, 237 };
    /// <summary>Habilidades ligadas a una especie o forma concreta: en otra especie no hacen nada o rompen el juego.</summary>
    private static readonly int[] UnusableAbilities = { 59, 121, 122, 149, 161, 176, 197, 208, 209, 210, 211, 213, 225, 241, 248, 258, 266, 267 };
    private static readonly int[] MinCatchRates = { 0, 75, 120, 180, 230, 255 };
    private static readonly string[] RivalNames = { "Paul", "Berto", "Roxy", "Lionel", "Hop", "Bede", "Marnie", "Leon" };

    /// <summary>Opciones de la pantalla común que no existen en Espada/Escudo (la app ya las desactiva).</summary>
    private static readonly (string Key, string Off, string Text)[] Unsupported =
    {
        ("updateBaseStats", "false", "Actualizar estadísticas a otra generación"),
        ("updateMoves", "false", "Actualizar movimientos a otra generación"),
        ("tmsMod", "UNCHANGED", "Cambiar qué movimiento enseña cada MT (está en el ejecutable del juego)"),
        ("moveTutorMovesMod", "UNCHANGED", "Cambiar los movimientos de los tutores"),
        ("totemPokemonMod", "UNCHANGED", "Pokémon dominantes (no hay en la 8.ª generación)"),
        ("allyPokemonMod", "UNCHANGED", "Aliados de dominantes (no hay en la 8.ª generación)"),
        ("auraMod", "UNCHANGED", "Auras (no hay en la 8.ª generación)"),
        ("pickupItemsMod", "UNCHANGED", "Objetos de Recogida"),
        ("balanceShopPrices", "false", "Equilibrar precios de las tiendas"),
        ("randomizeInGameTradesNicknames", "false", "Motes de los intercambios"),
        ("randomizeInGameTradesOTs", "false", "Entrenador original de los intercambios"),
        ("randomizeTrainerNames", "false", "Nombres de entrenadores"),
        ("randomizeTrainerClassNames", "false", "Nombres de clases de entrenador"),
        ("doubleBattleMode", "false", "Todos los combates dobles"),
        ("eliteFourUniquePokemonNumber", "0", "Pokémon únicos en la Liga"),
    };

    private enum TrainerKind { Regular, Important, Boss }

    private readonly GameManagerSWSH _rom;
    private readonly BridgeOptions _opt;
    private readonly Random _rand;
    private readonly long _seed;
    private readonly string[] _speciesNames;
    private readonly string[] _abilityNames;
    private readonly string[] _itemNames;
    private readonly string[] _moveNames;
    private readonly EvolutionSet[] _evoSets;
    private readonly Learnset[] _learnsets;
    private readonly IMove[] _moves;
    private SpeciesPicker _picker;
    private readonly Dictionary<int, int> _starterMap = new();
    private bool _personalChanged;
    private int _evoChanges;
    private readonly StringBuilder _log = new();
    private readonly StringBuilder _nuzlocke = new();
    private readonly StringBuilder _evos = new();
    public List<string> Warnings { get; } = new();

    /// <summary>Archivos que pkNX no guarda solo (ruta relativa al romfs → contenido).</summary>
    public Dictionary<string, byte[]> ExtraFiles { get; } = new();

    /// <summary>Parches del ejecutable para &lt;mod&gt;/exefs (nombre de archivo → contenido).</summary>
    public Dictionary<string, byte[]> ExefsFiles { get; } = new();

    public SwshRandomizer(GameManagerSWSH rom, BridgeOptions options, long seed)
    {
        _rom = rom;
        _opt = options;
        _seed = seed;
        _rand = new Random((int)(seed ^ (seed >> 32)));
        RandUtil.ReseedRand((int)(seed ^ (seed >> 32)));
        _speciesNames = rom.GetStrings(TextName.SpeciesNames);
        _abilityNames = rom.GetStrings(TextName.AbilityNames);
        _itemNames = rom.GetStrings(TextName.ItemNames);
        _moveNames = rom.GetStrings(TextName.MoveNames);
        _evoSets = rom.Data.EvolutionData.LoadAll();
        _learnsets = rom.Data.LevelUpData.LoadAll();
        _moves = rom.Data.MoveData.LoadAll();
        _picker = new SpeciesPicker(_rand, BuildStats());
    }

    // ── Utilidades ───────────────────────────────────────────────────────────

    private string Name(int species) => species >= 0 && species < _speciesNames.Length ? _speciesNames[species] : $"#{species}";
    private string Item(int item) => item > 0 && item < _itemNames.Length ? _itemNames[item] : "nada";
    private string Ability(int a) => a > 0 && a < _abilityNames.Length ? _abilityNames[a] : $"habilidad {a}";
    private static string TypeName(int t) => t >= 0 && t < TypeNames.Length ? TypeNames[t] : $"tipo {t}";

    private IPersonalTable Personal => _rom.Data.PersonalData;
    private int MaxSpecies => Personal.MaxSpeciesID;
    private PersonalInfo8SWSH P(int species) => (PersonalInfo8SWSH)Personal.GetFormEntry((ushort)species, 0);
    private static int Bst(PersonalInfo8SWSH p) => p.HP + p.ATK + p.DEF + p.SPA + p.SPD + p.SPE;

    /// <summary>Especies con datos (forma base), de la 1 a la última.</summary>
    private IEnumerable<int> Species() => Enumerable.Range(1, MaxSpecies).Where(s => P(s).HP > 0);

    /// <summary>Entradas de formas alternativas (Galar, Alola…), que están detrás de las especies.</summary>
    private IEnumerable<PersonalInfo8SWSH> AltForms()
        => Personal.Table.Skip(MaxSpecies + 1).OfType<PersonalInfo8SWSH>().Where(p => p.HP > 0);

    private static readonly HashSet<int> LegendSet = BuildLegendSet();
    private static HashSet<int> BuildLegendSet()
    {
        var set = new HashSet<int>();
        foreach (var s in Legal.Legends) set.Add(Convert.ToInt32(s));
        foreach (var s in Legal.SubLegends) set.Add(Convert.ToInt32(s));
        foreach (var s in Legal.Mythicals) set.Add(Convert.ToInt32(s));
        return set;
    }
    private static bool IsLegend(int species) => LegendSet.Contains(species);

    private int[] Targets(int species) => species > 0 && species < _evoSets.Length
        ? _evoSets[species].PossibleEvolutions.Where(e => e.HasData && e.Species > 0 && e.Species <= MaxSpecies).Select(e => (int)e.Species).Distinct().ToArray()
        : Array.Empty<int>();

    private Dictionary<int, int> PreEvolutions()
    {
        var pre = new Dictionary<int, int>();
        foreach (int s in Species())
            foreach (int t in Targets(s))
                pre.TryAdd(t, s);
        return pre;
    }

    /// <summary>Las especies ordenadas por etapa: primero las básicas, luego sus evoluciones.</summary>
    private List<int> SpeciesByStage(Dictionary<int, int> pre)
    {
        int Depth(int s)
        {
            int d = 0;
            var seen = new HashSet<int> { s };
            while (pre.TryGetValue(s, out int p) && seen.Add(p)) { d++; s = p; }
            return d;
        }
        return Species().OrderBy(Depth).ThenBy(s => s).ToList();
    }

    private int FinalEvolution(int species)
    {
        for (int i = 0; i < 4; i++)
        {
            var t = Targets(species);
            if (t.Length == 0) break;
            species = t[_rand.Next(t.Length)];
        }
        return species;
    }

    private IEnumerable<SpeciesStats> BuildStats()
    {
        for (int s = 1; s <= MaxSpecies; s++)
        {
            if (!Personal.IsPresentInGame((ushort)s, 0)) continue;
            var p = P(s);
            bool twoEvos = p.EvoStage == 1 && Targets(s).Any(t => Targets(t).Length > 0);
            bool unevolved = p.EvoStage == 1 && Targets(s).Length > 0;
            yield return new SpeciesStats(s, Bst(p), (int)p.Type1, (int)p.Type2, IsLegend(s), twoEvos, unevolved);
        }
    }

    private static int ModLevel(int level, int percent) => Math.Clamp((int)Math.Round(level * (100 + percent) / 100.0), 1, 100);

    private int[] Shuffled(IEnumerable<int> items) => items.OrderBy(_ => _rand.Next()).ToArray();

    /// <summary>Objetos equipables según las opciones (sin MT/DT ni objetos clave).</summary>
    private int[] HeldPool(bool banBad, bool consumableOnly = false, bool sensibleOnly = false)
    {
        IEnumerable<int> pool = ItemLists.Holdable.Where(i => !ItemLists.Untouchable.Contains(i) && !ItemLists.Overpowered.Contains(i) && !ItemLists.UselessHeld.Contains(i));
        if (banBad) pool = pool.Where(i => !ItemLists.Bad.Contains(i));
        if (consumableOnly) pool = pool.Where(ItemLists.Consumable.Contains);
        else if (sensibleOnly) pool = pool.Where(ItemLists.Sensible.Contains);
        var list = pool.ToArray();
        return list.Length > 0 ? list : ItemLists.Holdable.ToArray();
    }

    private int[] BannedMoves()
    {
        var banned = new HashSet<int>(Legal.GetBannedMoves(_rom.Info.Game, _moves.Length));
        banned.UnionWith(Legal.Max_Moves);
        banned.UnionWith(Legal.Z_Moves);
        return banned.ToArray();
    }

    // ── Ejecución ────────────────────────────────────────────────────────────

    public void Run()
    {
        Header(_log, "REGISTRO DE RANDOMIZACIÓN (SWITCH)");
        Header(_nuzlocke, "GUÍA NUZLOCKE - ENCUENTROS POR ZONA");
        Header(_evos, "GUÍA DE EVOLUCIONES MODIFICADAS");
        foreach (var (key, off, text) in Unsupported)
            if (!string.IsNullOrEmpty(_opt.Get(key)) && !_opt.Is(key, off))
                Warnings.Add($"{text}: no existe en Espada/Escudo y se ha ignorado.");

        RandomizeMoveData();
        RandomizeTraits();
        RandomizeEvolutions();
        _picker = new SpeciesPicker(_rand, BuildStats()); // tipos y evoluciones ya cambiados
        RandomizeGiftsAndStarters();
        RandomizeStatics();
        RandomizeTrades();
        RandomizeLearnsets();
        RandomizeWild();
        RandomizeTrainers();
        RandomizeItems();
        RemoveDynamax();
        SaveScripts();

        if (_personalChanged) SavePersonal();
        _rom.SaveAll(true);
    }

    private void Header(StringBuilder sb, string title)
    {
        sb.AppendLine("================================================================================");
        sb.AppendLine($" POKÉOMNIVERSE - {title}");
        sb.AppendLine($" Juego: Pokémon {(_rom.Game == GameVersion.SW ? "Espada" : "Escudo")} | Semilla: {_seed}");
        sb.AppendLine($" Fecha: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine("================================================================================");
        sb.AppendLine();
    }

    private static void Section(StringBuilder sb, string title)
    {
        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine($" {title}");
        sb.AppendLine("--------------------------------------------------------------------------------");
    }

    // ── Datos de movimientos ─────────────────────────────────────────────────

    private void RandomizeMoveData()
    {
        bool power = _opt.Is("randomizeMovePowers"), acc = _opt.Is("randomizeMoveAccuracies"), pp = _opt.Is("randomizeMovePPs");
        bool type = _opt.Is("randomizeMoveTypes"), cat = _opt.Is("randomizeMoveCategory");
        if (!power && !acc && !pp && !type && !cat) return;

        var skip = new HashSet<int>(Legal.Max_Moves.Concat(Legal.Z_Moves)) { 0, 165 }; // 165 = Forcejeo
        int count = 0;
        for (int i = 1; i < _moves.Length; i++)
        {
            if (skip.Contains(i)) continue;
            var m = _moves[i];
            if (m is Waza w && !w.CanUseMove) continue;
            bool damaging = m.Category != 0 && m.Power >= 10;
            if (power && damaging) m.Power = 5 * _rand.Next(4, 31);                       // 20-150
            if (acc && m.Accuracy is > 0 and <= 100) m.Accuracy = _rand.NextDouble() < 0.5 ? 100 : 5 * _rand.Next(14, 20); // 70-95
            if (pp && m.PP > 1) m.PP = 5 * _rand.Next(1, 9);                                // 5-40
            if (type) m.Type = _rand.Next(TypeNames.Length);
            if (cat && damaging) m.Category = 1 + _rand.Next(2);
            count++;
        }
        _rom.Data.MoveData.Save();

        Section(_log, "DATOS DE LOS MOVIMIENTOS");
        var parts = new List<string>();
        if (power) parts.Add("potencia");
        if (acc) parts.Add("precisión");
        if (pp) parts.Add("PP");
        if (type) parts.Add("tipo");
        if (cat) parts.Add("categoría física/especial");
        _log.AppendLine($"• {count} movimientos con {string.Join(", ", parts)} al azar.");
        _log.AppendLine();
    }

    // ── Rasgos: estadísticas, curvas de experiencia, tipos, habilidades, MT ──

    private void RandomizeTraits()
    {
        var lines = new List<string>();
        var pre = PreEvolutions();
        var order = SpeciesByStage(pre);

        string statsMode = _opt.Get("baseStatisticsMod", "UNCHANGED");
        if (statsMode is "SHUFFLE" or "RANDOM")
        {
            RandomizeStats(statsMode == "SHUFFLE", _opt.Is("baseStatsFollowEvolutions"), pre, order);
            lines.Add($"• Estadísticas base: {(statsMode == "SHUFFLE" ? "barajadas" : "al azar con el mismo total")}{(_opt.Is("baseStatsFollowEvolutions") ? ", siguiendo la línea evolutiva" : "")}.");
        }

        if (_opt.Is("standardizeEXPCurves"))
        {
            int curve = Math.Max(0, Array.IndexOf(ExpCurves, _opt.Get("selectedEXPCurve", "Medium Fast")));
            string mode = _opt.Get("expCurveMod", "LEGENDARIES");
            void Apply(PersonalInfo8SWSH p, int species)
            {
                bool slow = mode switch
                {
                    "ALL_POKEMON" => false,
                    "STRONG_LEGENDARIES" => IsLegend(species) && Bst(p) >= 600,
                    _ => IsLegend(species),
                };
                p.EXPGrowth = slow ? SlowCurve : curve;
            }
            foreach (int s in Species()) Apply(P(s), s);
            foreach (var p in AltForms()) Apply(p, p.DexIndexNational);
            _personalChanged = true;
            lines.Add($"• Curva de experiencia: {ExpCurvesEs[curve]} para todos{(mode == "ALL_POKEMON" ? "" : mode == "STRONG_LEGENDARIES" ? " (legendarios fuertes: Lento)" : " (legendarios: Lento)")}.");
        }

        string typesMode = _opt.Get("typesMod", "UNCHANGED");
        if (typesMode is "RANDOM_FOLLOW_EVOLUTIONS" or "COMPLETELY_RANDOM")
        {
            RandomizeTypes(typesMode == "RANDOM_FOLLOW_EVOLUTIONS", _opt.Is("dualTypeOnly"), pre, order);
            lines.Add($"• Tipos: {(typesMode == "COMPLETELY_RANDOM" ? "totalmente al azar" : "al azar, siguiendo la línea evolutiva")}{(_opt.Is("dualTypeOnly") ? ", siempre dos tipos" : "")}.");
        }

        if (_opt.Is("abilitiesMod", "RANDOMIZE"))
        {
            RandomizeAbilities(pre, order);
            lines.Add("• Habilidades al azar" + (_opt.Is("abilitiesFollowEvolutions") ? ", siguiendo la línea evolutiva." : "."));
        }

        if (_opt.Is("randomizeWildPokemonHeldItems"))
        {
            var pool = HeldPool(_opt.Is("banBadRandomWildPokemonHeldItems"));
            int Roll(double chance) => _rand.NextDouble() < chance ? pool[_rand.Next(pool.Length)] : 0;
            foreach (var p in Species().Select(P).Concat(AltForms()))
            {
                p.Item1 = Roll(0.5);
                p.Item2 = Roll(0.25);
                p.Item3 = Roll(0.1);
            }
            _personalChanged = true;
            lines.Add("• Objetos que llevan los Pokémon salvajes: al azar.");
        }

        if (_opt.Is("useMinimumCatchRate"))
        {
            int level = Math.Clamp(_opt.Int("minimumCatchRateLevel", 1), 1, 5);
            int min = MinCatchRates[level];
            foreach (var p in Species().Select(P).Concat(AltForms()))
                if (p.CatchRate < min) p.CatchRate = min;
            _personalChanged = true;
            lines.Add($"• Ratio de captura mínimo: {min} (nivel {level}).");
        }

        string tmMode = _opt.Get("tmsHmsCompatibilityMod", "UNCHANGED");
        if (tmMode != "UNCHANGED")
        {
            var tms = Legal.TMHM_SWSH.Select(m => (int)m).ToArray();
            var trs = Legal.TR_SWSH.Select(m => (int)m).ToArray();
            RandomizeCompatibility(tmMode, _opt.Is("tmsFollowEvolutions"), pre, order,
                p => p.TMHM, (p, v) => p.TMHM = v, tms);
            RandomizeCompatibility(tmMode, _opt.Is("tmsFollowEvolutions"), pre, order,
                p => p.TR, (p, v) => p.TR = v, trs);
            lines.Add($"• Compatibilidad con MT y DT: {CompatText(tmMode)}.");
        }

        string tutorMode = _opt.Get("moveTutorsCompatibilityMod", "UNCHANGED");
        if (tutorMode != "UNCHANGED")
        {
            RandomizeCompatibility(tutorMode, _opt.Is("tutorFollowEvolutions"), pre, order,
                p => p.TypeTutors, (p, v) => p.TypeTutors = v, Legal.TypeTutor8);
            RandomizeCompatibility(tutorMode, _opt.Is("tutorFollowEvolutions"), pre, order,
                p => p.SpecialTutors, (p, v) => p.SpecialTutors = v, Legal.Tutors_SWSH_1);
            lines.Add($"• Compatibilidad con los tutores: {CompatText(tutorMode)}.");
        }

        if (lines.Count == 0) return;
        Section(_log, "RASGOS DE LOS POKÉMON");
        foreach (var l in lines) _log.AppendLine(l);
        _log.AppendLine();
    }

    private static string CompatText(string mode) => mode switch
    {
        "FULL" => "todos aprenden todo",
        "COMPLETELY_RANDOM" => "al azar",
        _ => "al azar, más probable si es de su tipo",
    };

    private void RandomizeStats(bool shuffle, bool follow, Dictionary<int, int> pre, List<int> order)
    {
        var perms = new Dictionary<int, int[]>();
        var weights = new Dictionary<int, double[]>();

        int[] NewPerm(bool fixedHp)
        {
            var rest = Shuffled(Enumerable.Range(fixedHp ? 1 : 0, fixedHp ? 5 : 6));
            return fixedHp ? new[] { 0 }.Concat(rest).ToArray() : rest;
        }
        double[] NewWeights() => Enumerable.Range(0, 6).Select(_ => 0.3 + _rand.NextDouble()).ToArray();

        void Apply(PersonalInfo8SWSH p, int species, bool useParent)
        {
            int[] st = { p.HP, p.ATK, p.DEF, p.SPA, p.SPD, p.SPE };
            bool shedinja = p.HP == 1;
            int[] result;
            if (shuffle)
            {
                int[] perm = useParent && pre.TryGetValue(species, out int parent) && perms.TryGetValue(parent, out var pp) && !shedinja ? pp : NewPerm(shedinja);
                if (useParent) perms[species] = perm;
                result = perm.Select(i => st[i]).ToArray();
            }
            else
            {
                double[] w = useParent && pre.TryGetValue(species, out int parent) && weights.TryGetValue(parent, out var pw) ? pw : NewWeights();
                if (useParent) weights[species] = w;
                result = Distribute(st.Sum(), w, shedinja);
            }
            p.HP = result[0]; p.ATK = result[1]; p.DEF = result[2]; p.SPA = result[3]; p.SPD = result[4]; p.SPE = result[5];
        }

        foreach (int s in order) Apply(P(s), s, follow);
        foreach (var p in AltForms()) Apply(p, p.DexIndexNational, false);
        _personalChanged = true;
    }

    /// <summary>Reparte el total entre las 6 estadísticas según los pesos (PS mínimo 20, resto 10, máximo 255).</summary>
    private static int[] Distribute(int total, double[] w, bool shedinja)
    {
        int[] min = { shedinja ? 1 : 20, 10, 10, 10, 10, 10 };
        double wsum = shedinja ? w.Skip(1).Sum() : w.Sum();
        int rest = Math.Max(0, total - min.Sum());
        var r = new int[6];
        for (int i = 0; i < 6; i++)
            r[i] = shedinja && i == 0 ? 1 : Math.Min(255, min[i] + (int)Math.Round(rest * w[i] / wsum));
        int diff = total - r.Sum();
        for (int guard = 0; diff != 0 && guard < 600; guard++)
        {
            int i = shedinja ? 1 + guard % 5 : guard % 6;
            int step = Math.Sign(diff);
            if (r[i] + step is < 10 or > 255) continue;
            r[i] += step;
            diff -= step;
        }
        return r;
    }

    private void RandomizeTypes(bool follow, bool dualOnly, Dictionary<int, int> pre, List<int> order)
    {
        int Other(int t) { int o; do o = _rand.Next(TypeNames.Length); while (o == t); return o; }
        void Fresh(PersonalInfo8SWSH p)
        {
            int t1 = _rand.Next(TypeNames.Length);
            int t2 = dualOnly || _rand.NextDouble() < 0.5 ? Other(t1) : t1;
            p.Type1 = (Types)t1;
            p.Type2 = (Types)t2;
        }

        foreach (int s in order)
        {
            var p = P(s);
            if (follow && pre.TryGetValue(s, out int parent))
            {
                var pp = P(parent);
                p.Type1 = pp.Type1;
                p.Type2 = pp.Type2;
                if (p.Type1 == p.Type2 && (dualOnly || _rand.NextDouble() < 0.35))
                    p.Type2 = (Types)Other((int)p.Type1);
            }
            else Fresh(p);
        }
        foreach (var p in AltForms()) Fresh(p);
        _personalChanged = true;
    }

    private void RandomizeAbilities(Dictionary<int, int> pre, List<int> order)
    {
        var banned = new HashSet<int>(UnusableAbilities);
        if (!_opt.Is("allowWonderGuard")) banned.Add(WonderGuard);
        if (_opt.Is("banTrappingAbilities")) banned.UnionWith(TrappingAbilities);
        if (_opt.Is("banNegativeAbilities")) banned.UnionWith(NegativeAbilities);
        if (_opt.Is("banBadAbilities")) banned.UnionWith(BadAbilities);
        int max = Math.Min(MaxAbility, _abilityNames.Length - 1);
        var pool = Enumerable.Range(1, max).Where(a => !banned.Contains(a)).ToArray();
        bool follow = _opt.Is("abilitiesFollowEvolutions");
        bool two = _opt.Is("ensureTwoAbilities");

        int Pick(params int[] avoid)
        {
            for (int i = 0; i < 50; i++)
            {
                int a = pool[_rand.Next(pool.Length)];
                if (!avoid.Contains(a)) return a;
            }
            return pool[_rand.Next(pool.Length)];
        }
        void Fresh(PersonalInfo8SWSH p)
        {
            p.Ability1 = Pick();
            p.Ability2 = two || _rand.NextDouble() < 0.6 ? Pick(p.Ability1) : p.Ability1;
            p.AbilityH = Pick(p.Ability1, p.Ability2);
        }

        foreach (int s in order)
        {
            var p = P(s);
            if (follow && pre.TryGetValue(s, out int parent))
            {
                var pp = P(parent);
                p.Ability1 = pp.Ability1;
                p.Ability2 = pp.Ability2;
                p.AbilityH = pp.AbilityH;
            }
            else Fresh(p);
        }
        foreach (var p in AltForms()) Fresh(p);
        _personalChanged = true;
    }

    private void RandomizeCompatibility(string mode, bool follow, Dictionary<int, int> pre, List<int> order,
        Func<PersonalInfo8SWSH, bool[]> get, Action<PersonalInfo8SWSH, bool[]> set, IReadOnlyList<int> moves)
    {
        bool[] Roll(PersonalInfo8SWSH p, int length)
        {
            var r = new bool[length];
            for (int i = 0; i < length; i++)
            {
                if (mode == "FULL") { r[i] = true; continue; }
                int type = i < moves.Count && moves[i] > 0 && moves[i] < _moves.Length ? _moves[moves[i]].Type : -1;
                double chance = mode == "COMPLETELY_RANDOM" ? 0.5
                    : type == (int)p.Type1 || type == (int)p.Type2 ? 0.9
                    : type == 0 ? 0.5 : 0.25;
                r[i] = _rand.NextDouble() < chance;
            }
            return r;
        }

        foreach (int s in order)
        {
            var p = P(s);
            int length = get(p).Length;
            if (length == 0) continue;
            if (follow && pre.TryGetValue(s, out int parent) && mode != "FULL")
            {
                // La evolución sabe lo mismo que su preevolución y puede aprender algo más.
                var inherited = get(P(parent));
                var extra = Roll(p, length);
                set(p, Enumerable.Range(0, length).Select(i => (i < inherited.Length && inherited[i]) || (extra[i] && _rand.NextDouble() < 0.3)).ToArray());
            }
            else set(p, Roll(p, length));
        }
        foreach (var p in AltForms())
        {
            int length = get(p).Length;
            if (length > 0) set(p, Roll(p, length));
        }
        _personalChanged = true;
    }

    /// <summary>
    /// PersonalTable8SWSH.Save() no está implementado en pkNX y SaveAll no guarda la tabla:
    /// se vuelve a escribir personal_total.bin a mano, entrada a entrada.
    /// </summary>
    private void SavePersonal()
    {
        var table = (PersonalTable8SWSH)Personal;
        ExtraFiles["bin/pml/personal/personal_total.bin"] = table.Table.SelectMany(p => p.Write()).ToArray();
    }

    // ── Evoluciones ──────────────────────────────────────────────────────────

    private void RandomizeEvolutions()
    {
        string mode = _opt.Get("evolutionsMod", "UNCHANGED");
        bool impossible = _opt.Is("changeImpossibleEvolutions");
        bool timeBased = _opt.Is("removeTimeBasedEvolutions");
        bool easier = _opt.Is("makeEvolutionsEasier");
        if (mode == "UNCHANGED" && !impossible && !timeBased && !easier) return;

        var before = Snapshot(_evoSets);
        var notes = new List<string>();

        if (mode == "RANDOM")
        {
            RandomEvolutions();
            notes.Add("Cada Pokémon evoluciona en otra especie al azar" + EvoOptionsText() + ".");
        }
        else if (mode == "RANDOM_EVERY_LEVEL")
        {
            new EvolutionRandomizer(_rom.Info, _evoSets, Personal).ExecuteEvolveEveryLevel();
            notes.Add("Todos los Pokémon evolucionan al subir cada nivel en otra especie al azar.");
        }

        if (impossible)
        {
            new EvolutionRandomizer(_rom.Info, _evoSets, Personal).ExecuteTrade();
            foreach (var e in AllEvolutions())
            {
                if (e.Method is EvolutionType.CriticalHitsInBattle or EvolutionType.HitPointsLostInBattle or EvolutionType.Spin)
                {
                    e.Method = EvolutionType.LevelUp;
                    e.Argument = 0;
                    e.Level = 30;
                }
            }
            notes.Add("Las evoluciones por intercambio o imposibles sin otra consola ahora se consiguen subiendo de nivel o con objetos.");
        }

        if (timeBased)
        {
            foreach (var e in AllEvolutions())
            {
                switch (e.Method)
                {
                    case EvolutionType.LevelUpFriendshipMorning: SetItem(e, 80); break;  // Piedra Solar
                    case EvolutionType.LevelUpFriendshipNight: SetItem(e, 81); break;    // Piedra Lunar
                    case EvolutionType.LevelUpMorning: e.Method = EvolutionType.LevelUp; break;
                    case EvolutionType.LevelUpNight: SetItem(e, 81); break;
                    case EvolutionType.LevelUpDusk: SetItem(e, 108); break;              // Piedra Noche
                    case EvolutionType.LevelUpHeldItemDay:
                    case EvolutionType.LevelUpHeldItemNight:
                        e.Method = EvolutionType.LevelUp;
                        e.Argument = 0;
                        e.Level = 30;
                        break;
                }
            }
            notes.Add("Las evoluciones de día o de noche se consiguen con Piedra Solar, Piedra Lunar, Piedra Noche o subiendo de nivel.");
        }

        if (easier)
        {
            foreach (var e in AllEvolutions())
                if (e.Level > 40 && e.Method is EvolutionType.LevelUp or EvolutionType.LevelUpATK or EvolutionType.LevelUpDEF or EvolutionType.LevelUpAeqD
                        or EvolutionType.LevelUpECl5 or EvolutionType.LevelUpECgeq5 or EvolutionType.LevelUpMale or EvolutionType.LevelUpFemale
                        or EvolutionType.LevelUpNinjask or EvolutionType.LevelUpShedinja or EvolutionType.LevelUpNatureAmped or EvolutionType.LevelUpNatureLowKey)
                    e.Level = 40;
            notes.Add("Ninguna evolución por nivel pide más del nivel 40.");
        }

        _rom.Data.EvolutionData.Save();

        Section(_evos, "CAMBIOS");
        foreach (var n in notes) _evos.AppendLine("• " + n);
        _evos.AppendLine();
        Section(_evos, "EVOLUCIONES QUE HAN CAMBIADO");
        var after = Snapshot(_evoSets);
        var lines = new List<string>();
        foreach (var (key, method) in after)
            if (!before.TryGetValue(key, out var old) || old != method)
                lines.Add($"• {Name(key.From)} ➔ {Name(key.To)}: {method}");
        foreach (var l in lines.Distinct()) _evos.AppendLine(l);
        if (lines.Count == 0) _evos.AppendLine("• (ningún cambio)");
        _evos.AppendLine();
        _evoChanges = lines.Count;

        Section(_log, "EVOLUCIONES");
        foreach (var n in notes) _log.AppendLine("• " + n);
        _log.AppendLine($"• {lines.Count} evoluciones cambiadas (detalle en la guía de evoluciones).");
        _log.AppendLine();
    }

    private static void SetItem(EvolutionMethod e, int item)
    {
        e.Method = EvolutionType.UseItem;
        e.Argument = (ushort)item;
        e.Level = 0;
    }

    private IEnumerable<EvolutionMethod> AllEvolutions() => _evoSets.SelectMany(s => s.PossibleEvolutions).Where(e => e.HasData);

    private string EvoOptionsText()
    {
        var parts = new List<string>();
        if (_opt.Is("evosSimilarStrength")) parts.Add("fuerza parecida");
        if (_opt.Is("evosSameTyping")) parts.Add("comparten un tipo");
        if (_opt.Is("evosMaxThreeStages")) parts.Add("máximo tres etapas");
        if (_opt.Is("evosForceChange")) parts.Add("siempre distinta a la original");
        return parts.Count > 0 ? $" ({string.Join(", ", parts)})" : "";
    }

    /// <summary>
    /// Evoluciones al azar sin ciclos: cada especie tiene como mucho una preevolución
    /// y, si se pide, las líneas no pasan de tres etapas.
    /// </summary>
    private void RandomEvolutions()
    {
        bool similar = _opt.Is("evosSimilarStrength"), sameType = _opt.Is("evosSameTyping");
        bool max3 = _opt.Is("evosMaxThreeStages"), force = _opt.Is("evosForceChange");
        var pool = Species().Where(s => Personal.IsPresentInGame((ushort)s, 0) && !IsLegend(s)).ToList();
        var parent = new Dictionary<int, int>();
        var children = new Dictionary<int, List<int>>();

        int Ancestors(int s) { int n = 0; while (parent.TryGetValue(s, out s)) n++; return n; }
        int Height(int s) => children.TryGetValue(s, out var c) && c.Count > 0 ? 1 + c.Max(Height) : 0;
        bool IsAncestor(int a, int s) { while (parent.TryGetValue(s, out s)) if (s == a) return true; return false; }
        bool Shares(int a, int b) { var pa = P(a); var pb = P(b); return pa.Type1 == pb.Type1 || pa.Type1 == pb.Type2 || pa.Type2 == pb.Type1 || pa.Type2 == pb.Type2; }

        var sources = Species().Where(s => s < _evoSets.Length && _evoSets[s].PossibleEvolutions.Any(e => e.HasData && e.Species <= MaxSpecies))
            .OrderBy(_ => _rand.Next()).ToList();
        foreach (int s in sources)
        {
            foreach (var e in _evoSets[s].PossibleEvolutions.Where(e => e.HasData && e.Species > 0 && e.Species <= MaxSpecies))
            {
                int orig = e.Species;
                int origBst = Bst(P(orig));
                bool Ok(int t, int strictness)
                {
                    if (t == s || parent.ContainsKey(t) || IsAncestor(t, s)) return false;
                    if (max3 && Ancestors(s) + 2 + Height(t) > 3) return false;
                    if (force && t == orig) return false;
                    if (strictness >= 1 && similar && Math.Abs(Bst(P(t)) - origBst) > Math.Max(40, origBst / 8)) return false;
                    if (strictness >= 2 && sameType && !Shares(s, t)) return false;
                    return true;
                }

                int pick = -1;
                for (int strict = 2; strict >= 0 && pick < 0; strict--)
                {
                    var c = pool.Where(t => Ok(t, strict)).ToList();
                    if (c.Count > 0) pick = c[_rand.Next(c.Count)];
                }
                if (pick < 0) continue;
                e.Species = (ushort)pick;
                e.Form = 0;
                parent[pick] = s;
                if (!children.TryGetValue(s, out var list)) children[s] = list = new List<int>();
                list.Add(pick);
            }
        }
    }

    // ── Iniciales y regalos ──────────────────────────────────────────────────

    private void RandomizeGiftsAndStarters()
    {
        string starterMode = _opt.Get("startersMod", "UNCHANGED");
        string staticMode = _opt.Get("staticPokemonMod", "UNCHANGED");
        bool starterItems = _opt.Is("randomizeStartersHeldItems");
        bool levels = _opt.Is("staticLevelModified");
        if (starterMode == "UNCHANGED" && staticMode == "UNCHANGED" && !starterItems && !levels) return;

        var file = _rom.GetFile(GameFile.EncounterTableGift);
        var archive = FlatBufferConverter.DeserializeFrom<EncounterGiftArchive>(file[0]);
        int[] custom = _opt.Get("customStarters").Split(',').Select(x => int.TryParse(x.Trim(), out int v) ? v : 0).ToArray();
        var itemPool = HeldPool(true, sensibleOnly: _opt.Is("banBadRandomStarterHeldItems"));
        var staticMap = new Dictionary<int, int>();
        var starterLines = new List<string>();
        var giftLines = new List<string>();

        foreach (var gift in archive.Table)
        {
            int orig = gift.Species;
            if (orig <= 0) continue;
            int starterIndex = Array.IndexOf(StarterSpecies, orig);
            if (starterIndex >= 0 && gift.Level == 5)
            {
                int replacement = orig;
                if (starterMode != "UNCHANGED")
                {
                    if (!_starterMap.TryGetValue(orig, out replacement))
                    {
                        replacement = PickStarter(starterMode, starterIndex, custom);
                        _starterMap[orig] = replacement;
                    }
                    ApplyGift(gift, replacement);
                }
                if (starterItems) gift.HeldItem = itemPool[_rand.Next(itemPool.Length)];
                starterLines.Add($"• {Name(orig)} ➔ {Name(replacement)} (#{replacement:D3}){(starterItems ? $" con {Item(gift.HeldItem)}" : "")}");
                continue;
            }

            int level = gift.Level;
            if (staticMode != "UNCHANGED")
            {
                bool early = IsEarlyStatic(orig, gift.Level);
                int key = early ? -orig : orig;
                if (!staticMap.TryGetValue(key, out int replacement))
                    staticMap[key] = replacement = early ? PickEarlyStatic(orig) : PickStatic(orig, staticMode);
                ApplyGift(gift, replacement);
            }
            if (levels) gift.Level = (byte)ModLevel(gift.Level, _opt.Int("staticLevelModifier"));
            giftLines.Add($"• {(gift.IsEgg != 0 ? "[Huevo] " : "")}{Name(orig)} (Nv. {level}) ➔ {Name(gift.Species)} (Nv. {gift.Level})");
        }

        file[0] = FlatBufferConverter.SerializeFrom(archive);
        if (starterLines.Count > 0)
        {
            Section(_log, "POKÉMON INICIALES");
            foreach (var l in starterLines.Distinct()) _log.AppendLine(l);
            UpdateStarterModels();
            _log.AppendLine();
        }
        if (giftLines.Count > 0)
        {
            Section(_log, "POKÉMON DE REGALO Y FÓSILES");
            foreach (var l in giftLines) _log.AppendLine(l);
            _log.AppendLine();
        }
    }

    /// <summary>
    /// Que los iniciales randomizados se vean en todas partes:
    /// <list type="bullet">
    /// <item>La alfombra de Pueblo Par: los tres Pokémon son "criaturas" del campo (placement.gfpak)
    /// con su número de especie (<see cref="UpdateStarterCritters"/>).</item>
    /// <item>El script de elegir: el nombre del diálogo y qué inicial cuenta como elegido
    /// (<see cref="UpdateStarterChoiceScript"/>).</item>
    /// <item>Los sitios que enseñan "el inicial del jugador / del rival": scripts que pasan las tres
    /// especies juntas a una función que escoge una (push 816, push 813, push 810 en cualquier
    /// orden y push 24, 3 argumentos).</item>
    /// <item>La escena en la que Lionel suelta las Poké Balls (<see cref="UpdateStarterDemo"/>).</item>
    /// </list>
    /// </summary>
    private void UpdateStarterModels()
    {
        if (_starterMap.Count == 0) return;
        UpdateStarterCritters();
        var scripts = Scripts("Modelos de los iniciales en la alfombra");
        if (scripts == null) return;
        UpdateStarterChoiceScript(scripts);
        int triples = 0, files = 0;
        foreach (var s in scripts)
        {
            int before = triples;
            for (int i = 0; i + 3 < s.CodeCells; i++)
            {
                if (AmxScript.Opcode(s.Cells[i + 3]) != AmxScript.OpPushPC || AmxScript.PackedValue(s.Cells[i + 3]) != 24) continue;
                var cells = new[] { i, i + 1, i + 2 };
                if (cells.Any(c => AmxScript.Opcode(s.Cells[c]) != AmxScript.OpPushPC)) continue;
                var values = cells.Select(c => AmxScript.PackedValue(s.Cells[c])).ToArray();
                if (!values.OrderBy(v => v).SequenceEqual(StarterSpecies)) continue;
                foreach (int c in cells)
                    if (_starterMap.TryGetValue(AmxScript.PackedValue(s.Cells[c]), out int species))
                        s.SetPackedValue(c, species);
                triples++;
                i += 3;
            }
            if (triples > before) files++;
        }
        if (triples == 0)
            Warnings.Add("Modelos de los iniciales: no se encontraron en los scripts; en el campo se verán los originales.");
        else
            _log.AppendLine($"• En el campo se ven los iniciales randomizados ({triples} sitios en {files} scripts).");
        UpdateStarterDemo();
    }

    /// <summary>
    /// Los tres iniciales que esperan en la alfombra son "criaturas" del campo (las mismas que los
    /// Wooloo de Pueblo Par): cada una lleva su número de especie. Se cambian en las zonas donde
    /// salen los tres juntos (810, 813 y 816); las evoluciones sueltas que hay por ahí no se tocan.
    /// </summary>
    private void UpdateStarterCritters()
    {
        var container = _rom.GetFile(GameFile.Placement);
        var pack = new GFPack(container[0]);
        int zones = 0;
        for (int i = 0; i < pack.Count; i++)
        {
            PlacementZoneArchive archive;
            try { archive = FlatBufferConverter.DeserializeFrom<PlacementZoneArchive>(pack[i]); }
            catch { continue; /* no es un archivo de zona */ }
            bool changed = false;
            foreach (var zone in archive.Table)
            {
                var trio = zone.Critters.Where(c => Array.IndexOf(StarterSpecies, (int)c.Species) >= 0).ToList();
                if (!trio.Select(c => (int)c.Species).OrderBy(s => s).SequenceEqual(StarterSpecies)) continue;
                foreach (var critter in trio)
                    if (_starterMap.TryGetValue((int)critter.Species, out int species))
                    {
                        critter.Species = (uint)species;
                        critter.Form = 0;
                    }
                changed = true;
                zones++;
            }
            if (changed) pack[i] = FlatBufferConverter.SerializeFrom(archive);
        }
        if (zones == 0)
        {
            Warnings.Add("Alfombra de elegir inicial: no se encontraron los tres iniciales en el campo; se verán los originales.");
            return;
        }
        container[0] = pack.Write();
        _log.AppendLine("• En la alfombra de elegir inicial esperan los iniciales randomizados.");
    }

    private const int OpConstS = 157;   // const.s <desplazamiento> <valor>: guarda una constante en una variable local
    private const int OpCaseTbl = 130;  // casetbl <n> <salto por defecto> (<valor> <salto>)×n

    /// <summary>
    /// El script de elegir inicial guarda la especie del Pokémon que miras (const.s … 813/816/810)
    /// para el nombre del diálogo, y luego la convierte en "qué inicial has elegido" con un switch
    /// (casetbl con 810, 813 y 816). Se cambian las dos cosas a la vez para que el diálogo diga el
    /// nombre nuevo y el juego siga sabiendo cuál has elegido. Si dos iniciales randomizados
    /// coinciden, el switch no podría distinguirlos y se deja el script como está.
    /// </summary>
    private void UpdateStarterChoiceScript(List<AmxScript> scripts)
    {
        var mapped = StarterSpecies.Select(s => _starterMap.TryGetValue(s, out int r) ? r : s).ToArray();
        if (mapped.Distinct().Count() != mapped.Length) return;
        int patched = 0;
        foreach (var s in scripts)
        {
            var consts = new List<int>();
            var tables = new List<int>();
            for (int i = 0; i + 2 < s.CodeCells; i++)
            {
                if (s.Cells[i] == OpConstS && s.Cells[i + 1] < 0 && Array.IndexOf(StarterSpecies, (int)s.Cells[i + 2]) >= 0)
                    consts.Add(i + 2);
                if (s.Cells[i] == OpCaseTbl && s.Cells[i + 1] == 3 && i + 8 < s.CodeCells
                    && new[] { s.Cells[i + 3], s.Cells[i + 5], s.Cells[i + 7] }.Select(v => (int)v).OrderBy(v => v).SequenceEqual(StarterSpecies))
                    tables.Add(i);
            }
            if (tables.Count != 1 || consts.Count != 3
                || !consts.Select(c => (int)s.Cells[c]).OrderBy(v => v).SequenceEqual(StarterSpecies)) continue;

            foreach (int c in consts) s.SetCell(c, _starterMap.TryGetValue((int)s.Cells[c], out int r) ? r : s.Cells[c]);

            // Cada salto es relativo a la celda anterior a la suya: se guarda el destino absoluto
            // y se reescribe la tabla ordenada por el nuevo valor (como la deja el compilador).
            int t = tables[0];
            var cases = Enumerable.Range(0, 3).Select(k =>
            {
                int valueCell = t + 3 + 2 * k;
                long target = valueCell * 8L + s.Cells[valueCell + 1];
                long value = s.Cells[valueCell];
                return (Value: _starterMap.TryGetValue((int)value, out int r) ? r : value, Target: target);
            }).OrderBy(x => x.Value).ToArray();
            for (int k = 0; k < 3; k++)
            {
                int valueCell = t + 3 + 2 * k;
                s.SetCell(valueCell, cases[k].Value);
                s.SetCell(valueCell + 1, cases[k].Target - valueCell * 8L);
            }
            patched++;
        }
        if (patched > 0)
            _log.AppendLine("• Al elegir inicial, el diálogo dice el nombre del Pokémon randomizado.");
    }

    public const string StarterDemoFile = "bin/demo/sequence/sd9050_3select.bseq";
    /// <summary>Hash del parámetro "especie" de cada Pokémon de la escena (va justo antes del número).</summary>
    private static readonly byte[] DemoSpeciesKey = { 0x23, 0xC8, 0xEA, 0xA7, 0x9D, 0x56, 0x19, 0x1E };

    /// <summary>
    /// La escena de elegir inicial (Lionel suelta las tres Poké Balls) no usa los scripts: su
    /// secuencia carga cada modelo por número de especie (810, 813 y 816, cada uno justo detrás
    /// de <see cref="DemoSpeciesKey"/>). El modelo sale del archivo de cada Pokémon, así que basta
    /// con cambiar esos tres números.
    /// </summary>
    private void UpdateStarterDemo()
    {
        string? path = RomfsDir == null ? null : Path.Combine(RomfsDir, StarterDemoFile.Replace('/', Path.DirectorySeparatorChar));
        if (path == null || !File.Exists(path))
        {
            Warnings.Add("Escena de elegir inicial: falta en la extracción (vuelve a cargar el juego en la app); se verán los iniciales originales.");
            return;
        }
        byte[] data = File.ReadAllBytes(path);
        var found = new List<int>();
        for (int i = 0; i + DemoSpeciesKey.Length + 4 <= data.Length; i++)
        {
            if (!data.AsSpan(i, DemoSpeciesKey.Length).SequenceEqual(DemoSpeciesKey)) continue;
            int at = i + DemoSpeciesKey.Length;
            if (Array.IndexOf(StarterSpecies, BitConverter.ToInt32(data, at)) >= 0) found.Add(at);
        }
        // Una vez cada inicial: si el archivo no es el esperado, mejor no tocarlo.
        var species = found.Select(at => BitConverter.ToInt32(data, at)).OrderBy(s => s).ToArray();
        if (!species.SequenceEqual(StarterSpecies))
        {
            Warnings.Add("Escena de elegir inicial: no tiene el formato esperado; se verán los iniciales originales.");
            return;
        }
        foreach (int at in found)
            if (_starterMap.TryGetValue(BitConverter.ToInt32(data, at), out int replacement))
                BitConverter.TryWriteBytes(data.AsSpan(at, 4), replacement);
        ExtraFiles[StarterDemoFile] = data;
        _log.AppendLine("• En la escena de elegir inicial salen los iniciales randomizados.");
    }

    private int PickStarter(string mode, int index, int[] custom)
    {
        if (mode == "CUSTOM" && index < custom.Length && custom[index] > 0 && custom[index] <= MaxSpecies && _picker.Knows(custom[index]))
            return custom[index];
        for (int tries = 0; tries < 50; tries++)
        {
            int s = _picker.Pick(StarterSpecies[index], mode == "RANDOM_WITH_TWO_EVOLUTIONS" ? "TwoEvos" : "CompletelyRandom", banLegendaries: true);
            if (!_starterMap.ContainsValue(s)) return s;
        }
        return _picker.Pick(StarterSpecies[index], "CompletelyRandom", banLegendaries: true);
    }

    /// <summary>Hasta este nivel, un estático o regalo es "de principio de aventura".</summary>
    private const int EarlyStaticMaxLevel = 20;

    /// <summary>
    /// Estáticos y regalos de nivel bajo (Skwovet y Rookidee del principio, el lobo de la niebla
    /// del Bosque Onírico a nivel 1…): salen Pokémon sin evolucionar, no un Steelix o un legendario.
    /// Los legendarios de nivel bajo de verdad (Cosmog, Kubfu…) siguen la regla normal, salvo el lobo.
    /// </summary>
    private static bool IsEarlyStatic(int orig, int level, bool fog = false)
        => level <= EarlyStaticMaxLevel && (fog || !IsLegend(orig));

    private int PickEarlyStatic(int orig)
        => _picker.Pick(orig, "CompletelyRandom", true, filter: x => x.IsUnevolved && x.Bst < 450);

    private int PickStatic(int orig, string mode)
    {
        bool legend = IsLegend(orig);
        Func<SpeciesStats, bool>? limit = _opt.Is("limit600") && !legend ? x => x.Bst < 600 : null;
        return mode switch
        {
            "RANDOM_MATCHING" => legend ? _picker.Pick(orig, "LegendaryForLegendary", false) : _picker.Pick(orig, "CompletelyRandom", true, filter: limit),
            "SIMILAR_STRENGTH" => _picker.Pick(orig, "SimilarBST", !legend, filter: limit),
            _ => _picker.Pick(orig, "CompletelyRandom", false, filter: limit),
        };
    }

    private static void ApplyGift(pkNX.Structures.FlatBuffers.SWSH.EncounterGift gift, int species)
    {
        gift.Species = species;
        gift.Form = 0;
        gift.CanGigantamax = false;
        gift.SpecialMove = 0;
        gift.Ability = 0; // habilidad 1 o 2 al azar
    }

    // ── Estáticos y legendarios ─────────────────────────────────────────────

    private void RandomizeStatics()
    {
        string mode = _opt.Get("staticPokemonMod", "UNCHANGED");
        bool levels = _opt.Is("staticLevelModified");
        if (mode == "UNCHANGED" && !levels) return;

        var file = _rom.GetFile(GameFile.EncounterTableStatic);
        var archive = FlatBufferConverter.DeserializeFrom<EncounterStaticArchive>(file[0]);
        var map = new Dictionary<int, int>(); // misma especie → mismo sustituto (combates repetidos)
        var lines = new List<string>();

        foreach (var enc in archive.Table)
        {
            int orig = enc.Species;
            if (orig <= 0) continue;
            int level = enc.Level;
            if (mode != "UNCHANGED")
            {
                // Los de principio de aventura van aparte: el lobo de nivel 1 no comparte
                // sustituto con el Zacian/Zamazenta de nivel 70.
                bool early = IsEarlyStatic(orig, enc.Level, enc.EncounterScenario.ToString() == "Zacian_Zamazenta_Fog");
                int key = early ? -orig : orig;
                if (!map.TryGetValue(key, out int replacement))
                    map[key] = replacement = early ? PickEarlyStatic(orig) : PickStatic(orig, mode);
                enc.Species = replacement;
                enc.Form = 0;
                enc.CanGigantamax = false;
                enc.Move0 = enc.Move1 = enc.Move2 = enc.Move3 = 0; // movimientos por nivel
                enc.Ability = 0;
            }
            if (levels) enc.Level = (byte)ModLevel(enc.Level, _opt.Int("staticLevelModifier"));
            string line = $"• [{(IsLegend(orig) ? "LEGENDARIO" : "ESTÁTICO")}] {Name(orig)} (Nv. {level}) ➔ {Name(enc.Species)} (Nv. {enc.Level})";
            if (!lines.Contains(line)) lines.Add(line);
        }

        file[0] = FlatBufferConverter.SerializeFrom(archive);
        Section(_log, "ENCUENTROS ESTÁTICOS Y LEGENDARIOS");
        foreach (var l in lines) _log.AppendLine(l);
        _log.AppendLine();
    }

    // ── Intercambios con NPC ─────────────────────────────────────────────────

    private void RandomizeTrades()
    {
        string mode = _opt.Get("inGameTradesMod", "UNCHANGED");
        bool ivs = _opt.Is("randomizeInGameTradesIVs"), items = _opt.Is("randomizeInGameTradesItems");
        if (mode == "UNCHANGED" && !ivs && !items) return;

        var file = _rom.GetFile(GameFile.EncounterTableTrade);
        var archive = FlatBufferConverter.DeserializeFrom<EncounterTradeArchive>(file[0]);
        var itemPool = HeldPool(true);
        var lines = new List<string>();

        // Intercambio prodigioso: el ejecutable filtra qué Pokémon se pueden elegir en la caja del intercambio;
        // un parche IPS apaga ese filtro. Si no se puede, se sigue pidiendo uno al azar.
        bool anyPokemon = false;
        if (mode == "RANDOMIZE_GIVEN_ANY_REQUESTED")
        {
            string main = Path.Combine(Path.GetDirectoryName(RomfsDir ?? "") ?? "", "exefs", "main");
            try
            {
                if (ExefsPatches.AnyPokemonTrades(main, out string detail) is { } patch)
                {
                    ExefsFiles[patch.FileName] = patch.Ips;
                    anyPokemon = true;
                }
                else Warnings.Add($"Intercambio prodigioso: {detail}; cada intercambio pide un Pokémon al azar.");
            }
            catch (Exception ex)
            {
                Warnings.Add($"Intercambio prodigioso: no se pudo leer el ejecutable ({ex.Message}); cada intercambio pide un Pokémon al azar.");
            }
        }

        foreach (var trade in archive.Table)
        {
            int orig = trade.Species;
            if (orig <= 0) continue;
            int origReq = trade.RequiredSpecies;
            if (mode != "UNCHANGED")
            {
                trade.Species = _picker.Pick(orig, "CompletelyRandom", banLegendaries: true);
                trade.Form = 0;
                trade.CanGigantamax = false;
                trade.Relearn1 = trade.Relearn2 = trade.Relearn3 = trade.Relearn4 = 0;
                if (mode is "RANDOMIZE_GIVEN_AND_REQUESTED" or "RANDOMIZE_GIVEN_ANY_REQUESTED" && origReq > 0)
                {
                    trade.RequiredSpecies = _picker.Pick(origReq, "CompletelyRandom", banLegendaries: true);
                    trade.RequiredForm = 0;
                }
            }
            if (ivs)
            {
                trade.IVHP = (sbyte)_rand.Next(32); trade.IVATK = (sbyte)_rand.Next(32); trade.IVDEF = (sbyte)_rand.Next(32);
                trade.IVSPA = (sbyte)_rand.Next(32); trade.IVSPD = (sbyte)_rand.Next(32); trade.IVSPE = (sbyte)_rand.Next(32);
            }
            if (items) trade.HeldItem = itemPool[_rand.Next(itemPool.Length)];
            string wanted = anyPokemon ? $"cualquier Pokémon (el NPC dice {Name(trade.RequiredSpecies)})" : Name(trade.RequiredSpecies);
            lines.Add($"• Te dan {Name(trade.Species)} (Nv. {trade.Level}, antes {Name(orig)}) a cambio de {wanted}{(items ? $", con {Item(trade.HeldItem)}" : "")}");
        }

        file[0] = FlatBufferConverter.SerializeFrom(archive);
        Section(_log, "INTERCAMBIOS");
        if (anyPokemon) _log.AppendLine("Intercambio prodigioso: los intercambios aceptan cualquier Pokémon de tu caja (parche del ejecutable en exefs).");
        foreach (var l in lines) _log.AppendLine(l);
        _log.AppendLine();
    }

    // ── Movimientos por nivel ────────────────────────────────────────────────

    private void RandomizeLearnsets()
    {
        string mode = _opt.Get("movesetsMod", "UNCHANGED");
        if (mode == "UNCHANGED") return;

        var rand = new LearnsetRandomizer(_rom.Info, _learnsets, Personal);
        string text;
        if (mode == "METRONOME_ONLY")
        {
            rand.Initialize(_moves, new LearnSettings(), new MovesetRandSettings(), BannedMoves());
            rand.ExecuteMetronome();
            text = "Todos los Pokémon solo saben Metrónomo.";
        }
        else
        {
            bool stab = mode != "COMPLETELY_RANDOM";
            int goodPct = Math.Clamp(_opt.Int("movesetsGoodDamagingPercent", 0), 0, 100);
            rand.Initialize(_moves,
                new LearnSettings
                {
                    OrderByPower = _opt.Is("reorderDamagingMoves") || mode == "LOGICAL_SCALED",
                    STABFirst = stab,
                    Learn4Level1 = false,
                },
                new MovesetRandSettings
                {
                    STAB = stab,
                    STABPercent = stab ? Math.Clamp(_opt.Int("movesetsStabPercent", 50), 0, 100) : 0,
                    DMG = _opt.Is("movesetsForceGoodDamaging"),
                    DMGCount = Math.Clamp((int)Math.Round(goodPct / 25.0), 1, 4),
                    BanFixedDamageMoves = _opt.Is("blockBrokenMovesetMoves"),
                },
                BannedMoves());
            rand.Execute();

            if (_opt.Is("startWithGuaranteedMoves"))
            {
                int n = Math.Clamp(_opt.Int("guaranteedMoveCount", 2), 1, 4);
                foreach (var ls in _learnsets)
                {
                    if (ls.Count == 0) continue;
                    var levels = ls.Levels.ToArray();
                    for (int i = 0; i < Math.Min(n, levels.Length); i++) levels[i] = Math.Min(levels[i], 1);
                    ls.Update(ls.Moves, levels);
                }
            }
            text = mode switch
            {
                "COMPLETELY_RANDOM" => "Movimientos por nivel totalmente al azar.",
                "LOGICAL_SCALED" => "Movimientos por nivel al azar, más fuertes cuanto más nivel.",
                _ => $"Movimientos por nivel al azar, con preferencia por su tipo ({_opt.Int("movesetsStabPercent", 50)} %).",
            };
        }
        _rom.Data.LevelUpData.Save();

        Section(_log, "MOVIMIENTOS");
        _log.AppendLine("• " + text);
        if (_opt.Is("startWithGuaranteedMoves") && mode != "METRONOME_ONLY")
            _log.AppendLine($"• Empiezan con {_opt.Int("guaranteedMoveCount", 2)} movimientos a nivel 1.");
        if (_opt.Is("movesetsForceGoodDamaging")) _log.AppendLine("• Se garantizan ataques que hacen daño.");
        _log.AppendLine();
    }

    // ── Salvajes ─────────────────────────────────────────────────────────────

    private void RandomizeWild()
    {
        string mode = _opt.Get("wildPokemonMod", "UNCHANGED");
        string restriction = _opt.Get("wildPokemonRestrictionMod", "NONE");
        bool levels = _opt.Is("wildLevelsModified");
        int levelMod = _opt.Int("wildLevelModifier");
        bool change = mode != "UNCHANGED";
        string pickMode = restriction == "SIMILAR_STRENGTH" ? "SimilarBST" : "CompletelyRandom";
        bool catchAll = restriction == "CATCH_EM_ALL";
        bool typeTheme = restriction == "TYPE_THEME_AREAS";
        bool banLegends = _opt.Is("blockWildLegendaries");
        bool smart = _opt.Is("wildSmartLevelScaling");
        int scaled = 0;
        bool noVisible = _opt.Is("removeVisibleWild");
        int removedTables = 0;

        var locations = _rom.GetStrings(TextName.metlist_00000);
        var container = _rom.GetFile(GameFile.WildData);
        var pack = new GFPack(container[0]);
        var areaMap = new Dictionary<(string Place, int Orig), int>();
        var globalMap = new Dictionary<int, int>();
        var areaType = new Dictionary<string, int>();
        var perPlace = new SortedDictionary<string, SortedSet<string>>(StringComparer.CurrentCulture);
        int archives = 0;

        int Replace(string place, int orig)
        {
            Func<SpeciesStats, bool>? filter = null;
            if (typeTheme)
            {
                if (!areaType.TryGetValue(place, out int t)) areaType[place] = t = _rand.Next(TypeNames.Length);
                filter = x => x.HasType(t);
            }
            int Pick() => _picker.Pick(orig, pickMode, banLegends, catchAll, filter);
            switch (mode)
            {
                case "AREA_MAPPING":
                    if (!areaMap.TryGetValue((place, orig), out int a)) areaMap[(place, orig)] = a = Pick();
                    return a;
                case "GLOBAL_MAPPING":
                    if (!globalMap.TryGetValue(orig, out int g)) globalMap[orig] = g = Pick();
                    return g;
                default:
                    return Pick();
            }
        }

        foreach (string name in WildArchiveNames)
        {
            if (pack.GetIndexFileName(name) < 0) continue;
            var archive = FlatBufferConverter.DeserializeFrom<EncounterArchive>(pack.GetDataFileName(name));
            archives++;
            // Los "symbol" son los Pokémon visibles: sin tablas, la zona solo tiene los que saltan sin verse.
            if (noVisible && name.Contains("symbol"))
            {
                removedTables += archive.EncounterTables.Count;
                archive.EncounterTables.Clear();
                pack.SetDataFileName(name, FlatBufferConverter.SerializeFrom(archive));
                continue;
            }
            // Espada usa los archivos _k y Escudo los _t: la guía solo enseña los del juego cargado.
            bool current = name.Contains(_rom.Game == GameVersion.SW ? "_k" : "_t");

            foreach (var table in archive.EncounterTables)
            {
                string place = ZoneNames.Get(table.ZoneID, locations).Place;
                foreach (var sub in table.SubTables)
                {
                    if (levels)
                    {
                        sub.LevelMin = (byte)ModLevel(sub.LevelMin, levelMod);
                        sub.LevelMax = (byte)Math.Max(sub.LevelMin, ModLevel(sub.LevelMax, levelMod));
                    }
                    foreach (var slot in sub.Slots)
                    {
                        if (slot.Species <= 0) continue;
                        if (change)
                        {
                            slot.Species = Replace(place, slot.Species);
                            slot.Form = 0;
                        }
                        if (smart)
                        {
                            Func<SpeciesStats, bool>? themeFilter = typeTheme && areaType.TryGetValue(place, out int tt) ? x => x.HasType(tt) : null;
                            int s = SmartScale(slot.Species, sub.LevelMax, themeFilter);
                            if (s != slot.Species) { slot.Species = s; slot.Form = 0; scaled++; }
                        }
                        if (!current) continue;
                        if (!perPlace.TryGetValue(place, out var set)) perPlace[place] = set = new SortedSet<string>(StringComparer.CurrentCulture);
                        set.Add($"{Name(slot.Species)} (Nv. {sub.LevelMin}-{sub.LevelMax})");
                    }
                }
            }
            if (change || levels || smart) pack.SetDataFileName(name, FlatBufferConverter.SerializeFrom(archive));
        }

        if (archives == 0)
        {
            Warnings.Add("No se encontraron las tablas de salvajes en data_table.gfpak; los salvajes no se han tocado.");
            return;
        }
        if (change || levels || smart || noVisible) container[0] = pack.Write();

        Section(_nuzlocke, "ENCUENTROS POR ZONA");
        foreach (var (place, species) in perPlace)
            _nuzlocke.AppendLine($"• {place}: {string.Join(", ", species)}");
        _nuzlocke.AppendLine();

        if (!change && !levels && !smart && !noVisible) return;
        Section(_log, "POKÉMON SALVAJES");
        if (noVisible) _log.AppendLine($"• Sin Pokémon visibles: {removedTables} tablas de encuentros a la vista quitadas; solo quedan los que saltan sin verse (hierba alta, agua y pesca).");
        string how = mode switch
        {
            "AREA_MAPPING" => "cada especie se cambia por otra en cada zona",
            "GLOBAL_MAPPING" => "cada especie se cambia por la misma en todo el juego",
            "RANDOM" => "cada hueco al azar",
            _ => "sin cambios de especie",
        };
        string extra = restriction switch
        {
            "SIMILAR_STRENGTH" => ", fuerza parecida",
            "CATCH_EM_ALL" => ", atrápalos a todos",
            "TYPE_THEME_AREAS" => ", un tipo por zona",
            _ => "",
        };
        _log.AppendLine($"• Modo: {how}{extra}{(banLegends ? ", sin legendarios" : "")}.");
        if (levels) _log.AppendLine($"• Niveles {(levelMod >= 0 ? "+" : "")}{levelMod} %.");
        if (smart) _log.AppendLine($"• Escalado inteligente por nivel: {scaled} huecos ajustados a su etapa de evolución.");
        foreach (var (place, species) in perPlace)
            _log.AppendLine($"• {place}: {string.Join(", ", species)}");
        _log.AppendLine();
    }

    // ── Entrenadores ─────────────────────────────────────────────────────────

    private void RandomizeTrainers()
    {
        string mode = _opt.Get("trainersMod", "UNCHANGED");
        bool change = mode != "UNCHANGED";
        bool better = _opt.Is("betterTrainerMovesets");
        bool levels = _opt.Is("trainersLevelModified");
        int levelMod = _opt.Int("trainersLevelModifier");
        bool force = _opt.Is("trainersForceFullyEvolved");
        int forceLevel = _opt.Int("trainersForceFullyEvolvedLevel", 40);
        bool shiny = _opt.Is("shinyChance");
        bool rival = _opt.Is("rivalCarriesStarterThroughout") && _starterMap.Count > 0;
        var extra = new Dictionary<TrainerKind, int>
        {
            [TrainerKind.Boss] = Math.Clamp(_opt.Int("additionalBossTrainerPokemon"), 0, 5),
            [TrainerKind.Important] = Math.Clamp(_opt.Int("additionalImportantTrainerPokemon"), 0, 5),
            [TrainerKind.Regular] = Math.Clamp(_opt.Int("additionalRegularTrainerPokemon"), 0, 5),
        };
        var items = new Dictionary<TrainerKind, bool>
        {
            [TrainerKind.Boss] = _opt.Is("randomizeHeldItemsForBossTrainerPokemon"),
            [TrainerKind.Important] = _opt.Is("randomizeHeldItemsForImportantTrainerPokemon"),
            [TrainerKind.Regular] = _opt.Is("randomizeHeldItemsForRegularTrainerPokemon"),
        };
        bool smart = _opt.Is("trainersSmartLevelScaling");
        bool early = _opt.Is("trainersEarlyGameProtection");
        bool noDyn = _opt.Is("noDynamax");
        if (!change && !better && !levels && !force && !shiny && !rival && !smart && !early && !noDyn && extra.Values.All(v => v == 0) && !items.Values.Any(v => v))
            return;

        var editor = new TrainerEditor
        {
            ReadClass = data => new TrainerClass8(data),
            ReadPoke = data => new TrainerPoke8(data),
            ReadTrainer = data => new TrainerData8(data),
            ReadTeam = TrainerPoke8.ReadTeam,
            WriteTeam = TrainerPoke8.WriteTeam,
            // Las carpetas se abren vacías hasta que se inicializan con un filtro.
            TrainerData = _rom.GetFilteredFolder(GameFile.TrainerSpecData, f => f.EndsWith(".bin")),
            TrainerPoke = _rom.GetFilteredFolder(GameFile.TrainerSpecPoke, f => f.EndsWith(".bin")),
            TrainerClass = _rom.GetFilteredFolder(GameFile.TrainerSpecClass, f => f.EndsWith(".bin")),
        };
        editor.Initialize();
        var trainers = editor.LoadAll();
        var names = _rom.GetStrings(TextName.TrainerNames);
        var classes = _rom.GetStrings(TextName.TrainerClasses);
        string At(string[] list, int i) => i >= 0 && i < list.Length ? list[i] : "";

        var learn = new LearnsetRandomizer(_rom.Info, _learnsets, Personal);
        learn.Initialize(_moves, new LearnSettings(), new MovesetRandSettings(), BannedMoves());
        var picker = new SpeciesPicker(_rand, BuildStats()); // reparto propio para "repartidos"
        bool distributed = mode is "DISTRIBUTED" or "MAINPLAYTHROUGH";
        string pickMode = _opt.Is("trainersUsePokemonOfSimilarStrength") ? "SimilarBST" : "CompletelyRandom";
        bool banLegends = _opt.Is("trainersBlockLegendaries");
        bool blockWonderGuard = _opt.Is("trainersBlockEarlyWonderGuard");
        var themes = new Dictionary<string, int>();
        var itemPool = HeldPool(true, _opt.Is("consumableItemsOnlyForTrainerPokemon"), _opt.Is("sensibleItemsOnlyForTrainerPokemon"));
        bool highestOnly = _opt.Is("highestLevelOnlyGetsItemsForTrainerPokemon");
        var lines = new List<string>();
        int touched = 0, scaled = 0, trimmed = 0;

        // Protección del principio: hasta el primer gimnasio (el líder de nivel más bajo), equipos cortos.
        // Se mira el nivel original; los líderes de nivel < 10 son entradas de relleno del juego.
        static int TopLevel(IEnumerable<TrainerPoke> team) => team.Max(p => p.Level);
        int cutoff = 18;
        if (early)
        {
            var gymLevels = Enumerable.Range(0, trainers.Length)
                .Where(i => trainers[i].Team.Count > 0 && Kind(i, At(names, i), At(classes, trainers[i].Self.Class), trainers[i].Self.Class) == TrainerKind.Boss)
                .Select(i => TopLevel(trainers[i].Team))
                .Where(l => l >= 10)
                .ToList();
            if (gymLevels.Count > 0) cutoff = gymLevels.Min();
            if (cutoff > 22) cutoff = 18;
        }

        for (int i = 0; i < trainers.Length; i++)
        {
            var t = trainers[i];
            if (t.Team.Count == 0) continue;
            string name = At(names, i);
            string cls = At(classes, t.Self.Class);
            var kind = Kind(i, name, cls, t.Self.Class);

            for (int k = 0; k < extra[kind] && t.Team.Count < 6; k++)
                t.Team.Add(t.Team[_rand.Next(t.Team.Count)].Clone());

            if (early && t.Team.Count > 1)
            {
                int top = TopLevel(t.Team);
                if (top <= cutoff)
                {
                    int allowed = top <= 8 ? 2 : top <= 13 ? 3 : 4;
                    if (t.Team.Count > allowed)
                    {
                        while (t.Team.Count > allowed) t.Team.RemoveAt(t.Team.Count - 1);
                        trimmed++;
                    }
                }
            }
            t.Self.NumPokemon = t.Team.Count;

            int? theme = null;
            if (mode == "TYPE_THEMED" || (mode == "TYPE_THEMED_ELITE4_GYMS" && kind == TrainerKind.Boss))
            {
                string key = string.IsNullOrEmpty(name) ? $"#{i}" : name;
                if (!themes.TryGetValue(key, out int th)) themes[key] = th = _rand.Next(TypeNames.Length);
                theme = th;
            }

            int maxLevel = t.Team.Max(p => p.Level);
            foreach (var pk in t.Team.OfType<TrainerPoke8>())
            {
                int orig = pk.Species;
                bool changed = false;
                if (levels) pk.Level = ModLevel(pk.Level, levelMod);

                int level = pk.Level;
                Func<SpeciesStats, bool> filter = x => (theme == null || x.HasType(theme.Value))
                    && !(blockWonderGuard && level < 20 && HasAbility(x.Species, WonderGuard))
                    && !(banLegends && x.IsLegendary);
                bool isRivalStarter = false;
                if (rival && StarterLine(orig, out int starter))
                {
                    pk.Species = starter;
                    changed = true;
                    isRivalStarter = true;
                }
                else if (change)
                {
                    pk.Species = picker.Pick(orig, pickMode, banLegends, distributed, filter);
                    changed = true;
                }
                if (force && pk.Level >= forceLevel)
                {
                    int final = FinalEvolution(pk.Species);
                    if (final != pk.Species) { pk.Species = final; changed = true; }
                }
                if (smart && !isRivalStarter)
                {
                    int s = SmartScale(pk.Species, pk.Level, filter);
                    if (force && pk.Level >= forceLevel) s = FinalEvolution(s); // la evolución forzada manda
                    if (s != pk.Species) { pk.Species = s; changed = true; scaled++; }
                }
                if (changed)
                {
                    pk.Form = 0;
                    pk.Gender = 0;
                    pk.CanGigantamax = false;
                }
                if (changed || better) SetMoves(pk, learn, better);
                if (items[kind] && (!highestOnly || pk.Level >= maxLevel))
                    pk.HeldItem = itemPool[_rand.Next(itemPool.Length)];
                if (shiny && _rand.Next(256) == 0) pk.Shiny = true;
                if (noDyn) { pk.CanDynamax = false; pk.CanGigantamax = false; }
            }
            touched++;

            string label = $"{(string.IsNullOrEmpty(cls) ? "" : cls + " ")}{(string.IsNullOrEmpty(name) ? $"n.º {i}" : name)}";
            string team = string.Join(", ", t.Team.Select(p => $"{Name(p.Species)} Nv. {p.Level}{(p.HeldItem > 0 && items[kind] ? $" @ {Item(p.HeldItem)}" : "")}"));
            lines.Add($"• {(kind == TrainerKind.Boss ? "[JEFE] " : kind == TrainerKind.Important ? "[IMPORTANTE] " : "")}{label}{(theme != null ? $" (tipo {TypeName(theme.Value)})" : "")}: {team}");
        }
        editor.Save();

        Section(_log, "ENTRENADORES");
        string how = mode switch
        {
            "RANDOM" => "al azar",
            "TYPE_THEMED" => "cada entrenador con un tipo",
            "TYPE_THEMED_ELITE4_GYMS" => "al azar; líderes y campeón con un tipo",
            "DISTRIBUTED" or "MAINPLAYTHROUGH" => "repartidos para que salgan todas las especies",
            _ => "especies sin cambiar",
        };
        _log.AppendLine($"• {touched} entrenadores: {how}{(_opt.Is("trainersUsePokemonOfSimilarStrength") && change ? ", fuerza parecida" : "")}.");
        if (levels) _log.AppendLine($"• Niveles {(levelMod >= 0 ? "+" : "")}{levelMod} %.");
        if (force) _log.AppendLine($"• Desde el nivel {forceLevel}, sus Pokémon están completamente evolucionados.");
        if (rival) _log.AppendLine("• El rival lleva siempre la línea de su inicial.");
        if (smart) _log.AppendLine($"• Escalado inteligente por nivel: {scaled} Pokémon ajustados a su etapa de evolución.");
        if (early) _log.AppendLine($"• Protección del principio: {trimmed} equipos recortados (hasta el nivel {cutoff}, máximo 2-4 Pokémon).");
        foreach (var l in lines) _log.AppendLine(l);
        _log.AppendLine();
    }

    private TrainerKind Kind(int id, string name, string cls, int classId)
    {
        if (cls.Contains("Líder", StringComparison.OrdinalIgnoreCase) || cls.Contains("Campe", StringComparison.OrdinalIgnoreCase))
            return TrainerKind.Boss;
        if (RivalNames.Contains(name) || Legal.ImportantTrainers_SWSH.Contains(id) || Legal.SpecialClasses_SWSH.Contains(classId))
            return TrainerKind.Important;
        return TrainerKind.Regular;
    }

    private bool HasAbility(int species, int ability)
    {
        var p = P(species);
        return p.Ability1 == ability || p.Ability2 == ability || p.AbilityH == ability;
    }

    /// <summary>Si la especie es de la línea de un inicial, devuelve la del nuevo inicial en la misma etapa.</summary>
    private bool StarterLine(int species, out int replacement)
    {
        replacement = species;
        if (species is < 810 or > 818) return false;
        int line = (species - 810) / 3, stage = (species - 810) % 3;
        if (!_starterMap.TryGetValue(StarterSpecies[line], out int cur)) return false;
        for (int i = 0; i < stage; i++)
        {
            var t = Targets(cur);
            if (t.Length == 0) break;
            cur = t[0];
        }
        replacement = cur;
        return true;
    }

    private void SetMoves(TrainerPoke8 pk, LearnsetRandomizer learn, bool better)
    {
        int[] moves = better
            ? learn.GetHighPoweredMoves(_moves, (ushort)pk.Species, 0, 4)
            : learn.GetCurrentMoves((ushort)pk.Species, 0, pk.Level, 4);
        int M(int i) => i < moves.Length ? moves[i] : 0;
        pk.Move1 = M(0); pk.Move2 = M(1); pk.Move3 = M(2); pk.Move4 = M(3);
    }

    // ── Escalado inteligente por nivel (mismas reglas que en Gen 4-7) ────────

    private static readonly HashSet<int> PseudoBases = new() { 147, 246, 371, 374, 443, 633, 704, 782, 885 };
    private Dictionary<int, int>? _scalePre;
    private List<SpeciesStats>? _scaleStats;

    private bool InGame(int s) => s > 0 && s <= MaxSpecies && Personal.IsPresentInGame((ushort)s, 0);
    private int[] NextStages(int s) => Targets(s).Where(InGame).ToArray();

    private int BaseOf(int s)
    {
        _scalePre ??= PreEvolutions();
        var seen = new HashSet<int> { s };
        while (_scalePre.TryGetValue(s, out int p) && InGame(p) && seen.Add(p)) s = p;
        return s;
    }

    private int StageCount(int b)
    {
        var n = NextStages(b);
        if (n.Length == 0) return 1;
        return n.Any(t => NextStages(t).Length > 0) ? 3 : 2;
    }

    private int Stage2(int b)
    {
        var n = NextStages(b);
        return n.Length == 0 ? b : n[_rand.Next(n.Length)];
    }

    private int FinalStage(int b)
    {
        int s2 = Stage2(b);
        if (s2 == b) return b;
        var n = NextStages(s2);
        return n.Length == 0 ? s2 : n[_rand.Next(n.Length)];
    }

    private int BstOf(int s) => Bst(P(s));

    /// <summary>Otra especie no legendaria con estadísticas base entre min y max (mejor si comparte el primer tipo).</summary>
    private int PickByBst(int orig, int min, int max, Func<SpeciesStats, bool>? filter)
    {
        _scaleStats ??= BuildStats().ToList();
        var pool = _scaleStats.Where(x => !x.IsLegendary && x.Bst >= min && x.Bst <= max && (filter == null || filter(x))).ToList();
        if (pool.Count == 0) return orig;
        int type1 = (int)P(orig).Type1;
        var same = pool.Where(x => x.Type1 == type1).ToList();
        var from = same.Count > 0 ? same : pool;
        return from[_rand.Next(from.Count)].Species;
    }

    /// <summary>
    /// Ajusta una especie a su nivel: etapas de evolución que tocan (2.ª etapa desde el 20,
    /// final desde el 33, pseudolegendarios completos desde el 48) y fuera los Pokémon débiles
    /// a niveles altos o demasiado fuertes al principio.
    /// </summary>
    private int SmartScale(int species, int level, Func<SpeciesStats, bool>? filter = null)
    {
        if (!InGame(species)) return species;
        if (IsLegend(species) && level >= 35) return species;
        int b = BaseOf(species);
        int stages = StageCount(b);
        bool pseudo = PseudoBases.Contains(b);
        int res = species;

        if (level < 20)
        {
            if (stages == 3) res = b;
            else if (stages == 2)
            {
                int s2 = Stage2(b);
                res = BstOf(s2) <= 420 && level >= 15 && species == s2 ? s2 : b;
            }
            if (BstOf(res) > 420) res = PickByBst(res, 180, 400, filter);
        }
        else if (level < 33)
        {
            if (stages == 3) res = Stage2(b);
            else if (stages == 2)
            {
                int s2 = Stage2(b);
                res = BstOf(s2) > 460 ? b : s2;
            }
            if (BstOf(res) < 280)
            {
                int s2 = Stage2(b);
                res = BstOf(s2) is >= 280 and <= 460 ? s2 : PickByBst(res, 300, 450, filter);
            }
            if (BstOf(res) > 460) res = PickByBst(res, 300, 450, filter);
        }
        else if (level < 48)
        {
            if (pseudo && stages == 3) res = Stage2(b);
            else if (stages >= 2) res = FinalStage(b);
            if (BstOf(res) < 380) res = PickByBst(res, 400, 540, filter);
            if (BstOf(res) > 540) res = pseudo ? Stage2(b) : PickByBst(res, 440, 540, filter);
        }
        else
        {
            if (stages >= 2) res = FinalStage(b);
            if (BstOf(res) < 450) res = PickByBst(res, 460, 600, filter);
        }
        return InGame(res) ? res : species;
    }

    // ── Objetos del suelo y tiendas ──────────────────────────────────────────

    private (Dictionary<ulong, int> ToItem, Dictionary<int, ulong> ToHash) ItemHashes()
    {
        var table = ItemHash8.GetItemHashTable(_rom.GetFile(GameFile.ItemHash)[0]);
        var toItem = new Dictionary<ulong, int>();
        var toHash = new Dictionary<int, ulong>();
        foreach (var (item, hash) in table)
        {
            toItem[hash] = item;
            toHash.TryAdd(item, hash);
        }
        return (toItem, toHash);
    }

    /// <summary>Carpeta romfs de la copia de trabajo, para leer los scripts. La pone Program antes de Run.</summary>
    public string? RomfsDir { get; set; }

    private static readonly ushort[] TmPouch = Legal.Pouch_TM_SWSH;
    private static readonly ushort[] TrPouch = Legal.Pouch_TR_SWSH;
    private static bool IsTm(int item) => Array.IndexOf(TmPouch, (ushort)item) >= 0;
    private static bool IsTr(int item) => Array.IndexOf(TrPouch, (ushort)item) >= 0;
    private static bool IsMachine(int item) => IsTm(item) || IsTr(item);

    /// <summary>"MT40 (Golpe Aéreo)".</summary>
    private string MachineName(int item)
    {
        string name = Item(item);
        int move = MachineMove(item);
        return move > 0 && move < _moveNames.Length ? $"{name} ({_moveNames[move]})" : name;
    }

    /// <summary>
    /// Un sitio donde el juego da una MT o DT. <paramref name="Fixed"/>: no se cambia (p. ej. tiendas
    /// sin randomizar) pero cuenta como sitio donde se puede conseguir. <paramref name="Group"/>: los
    /// sitios del mismo grupo (una tienda) no repiten MT.
    /// </summary>
    private sealed record MachineSpot(string Where, int Original, Action<int> Set, bool Fixed = false, int Group = -1, Func<int, bool>? Accepts = null)
    {
        public int Current { get; set; } = Original;
    }

    /// <summary>Quién da cada regalo de MT de los scripts (nombres de Espada/Escudo en español).</summary>
    private static readonly Dictionary<string, string> GiftGivers = new()
    {
        ["main_event_0340.amx"] = "Paul (Ruta 2)",
        ["main_event_0610.amx"] = "Percy, líder del gimnasio de tipo Planta",
        ["main_event_0670.amx"] = "Cathy, líder del gimnasio de tipo Agua",
        ["main_event_0690.amx"] = "Sonia",
        ["main_event_0800.amx"] = "Naboru, líder del gimnasio de tipo Fuego",
        ["main_event_0990.amx"] = "Judith, líder del gimnasio de tipo Lucha (Espada)",
        ["main_event_1000.amx"] = "Alistair, líder del gimnasio de tipo Fantasma (Escudo)",
        ["main_event_1140.amx"] = "Sally, líder del gimnasio de tipo Hada",
        ["main_event_1242.amx"] = "Morris, líder del gimnasio de tipo Roca (Espada)",
        ["main_event_1252.amx"] = "Mel, líder del gimnasio de tipo Hielo (Escudo)",
        ["main_event_1390.amx"] = "Nerio, líder del gimnasio de tipo Siniestro",
        ["main_event_1430.amx"] = "Roy, líder del gimnasio de tipo Dragón",
    };

    /// <summary>
    /// Objetos del suelo (Poké Balls visibles y destellos), tiendas, y todas las MT/DT del juego:
    /// donde había una MT ahora hay otra MT al azar (y una DT donde había una DT), también en los
    /// regalos de líderes y personajes. Con los objetos del suelo randomizados, las 100 MT y las
    /// 100 DT siguen pudiéndose conseguir.
    /// </summary>
    private void RandomizeItems()
    {
        string fieldMode = _opt.Get("fieldItemsMod", "UNCHANGED");
        string shopMode = _opt.Get("shopItemsMod", "UNCHANGED");
        bool evo = _opt.Is("guaranteeEvolutionItems"), x = _opt.Is("guaranteeXItems");
        bool field = fieldMode != "UNCHANGED";
        if (!field && shopMode == "UNCHANGED" && !evo && !x) return;

        var spots = new List<MachineSpot>();
        var saves = new List<Action>();
        try
        {
            var (toItem, toHash) = ItemHashes();
            if (field) RandomizeFieldItems(fieldMode, toItem, toHash, spots, saves);
            RandomizeShops(shopMode, evo, x, spots, saves);
            if (field) CollectScriptGifts(spots);
            if (field || shopMode != "UNCHANGED") AssignMachines(spots, complete: field);
            if (spots.Any(s => s.Group >= 0 && !s.Fixed)) RebalanceTmPrices(saves);
            foreach (var save in saves) save();
        }
        catch (Exception ex)
        {
            Warnings.Add($"Objetos: no se pudieron cambiar ({ex.Message}).");
        }
    }

    /// <summary>
    /// En el juego original el precio va con el número de MT según dónde se vende (las de las
    /// últimas tiendas cuestan 50 000-100 000). Al mezclar las tiendas eso deja Concha Filo a 100 000
    /// en la segunda ciudad, así que cada MT pasa a costar según el movimiento que enseña.
    /// </summary>
    private void RebalanceTmPrices(List<Action> saves)
    {
        var file = _rom.GetFile(GameFile.ItemStats);
        byte[] original = file[0];
        var items = Item8.GetArray(original);
        int changed = 0;
        foreach (ushort tm in TmPouch)
        {
            if (tm >= items.Length) continue;
            int move = MachineMove(tm);
            if (move <= 0 || move >= _moves.Length) continue;
            uint price = TmPrice(_moves[move]);
            if (items[tm].Price == price) continue;
            items[tm].Price = price;
            changed++;
        }
        if (changed == 0) return;
        saves.Add(() => file[0] = Item8.SetArray(items, original));
        _log.AppendLine($"• Precios de las MT según su movimiento: de 2 000 (flojos) a 50 000 (los más fuertes); {changed} cambiados.");
    }

    /// <summary>
    /// Movimiento que enseña una MT/DT (0 si no se sabe). El número sale del nombre ("MT10"): la bolsa
    /// de pkNX empieza en la MT01 y deja la MT00 al final, mientras que la lista de movimientos empieza en la MT00.
    /// </summary>
    private int MachineMove(int item)
    {
        string name = Item(item);
        bool ok = int.TryParse(new string(name.Where(char.IsDigit).ToArray()), out int n) && n is >= 0 and < 100;
        return !ok ? 0 : IsTm(item) ? Legal.TMHM_SWSH[n] : IsTr(item) ? Legal.TR_SWSH[n] : 0;
    }

    /// <summary>Precio según la potencia (la ya randomizada, si se cambió). Los de estado, 10 000.</summary>
    private static uint TmPrice(IMove m)
    {
        if (m.Category == 0 || m.Power < 10) return 10000;
        return m.Power switch
        {
            <= 50 => 2000,
            <= 70 => 5000,
            <= 85 => 10000,
            <= 100 => 20000,
            <= 115 => 30000,
            _ => 50000,
        };
    }

    private int[] FieldPool(Dictionary<int, ulong> toHash)
    {
        bool banBad = _opt.Is("banBadRandomFieldItems");
        return ItemLists.Holdable.Where(i => toHash.ContainsKey(i) && !ItemLists.Untouchable.Contains(i) && i != 1 && !(banBad && ItemLists.Bad.Contains(i))).ToArray();
    }

    private int[] NewValues(string mode, IReadOnlyList<int> originals, int[] pool) => mode switch
    {
        "SHUFFLE" => Shuffled(originals),
        "RANDOM_EVEN" => Enumerable.Range(0, originals.Count).Select(i => pool[i % pool.Length]).OrderBy(_ => _rand.Next()).ToArray(),
        _ => originals.Select(_ => pool[_rand.Next(pool.Length)]).ToArray(),
    };

    /// <summary>
    /// placement.gfpak: Poké Balls visibles (su objeto es el hash de la lista que pkNX llama
    /// "Flags"; la lista "Items" es la cantidad) y destellos (lotería de objetos de cada punto).
    /// </summary>
    private void RandomizeFieldItems(string mode, Dictionary<ulong, int> toItem, Dictionary<int, ulong> toHash, List<MachineSpot> spots, List<Action> saves)
    {
        var locations = _rom.GetStrings(TextName.metlist_00000);
        var container = _rom.GetFile(GameFile.Placement);
        var pack = new GFPack(container[0]);
        var archives = new List<(int Index, PlacementZoneArchive Archive)>();
        for (int i = 0; i < pack.Count; i++)
        {
            try { archives.Add((i, FlatBufferConverter.DeserializeFrom<PlacementZoneArchive>(pack[i]))); }
            catch { /* no es un archivo de zona */ }
        }

        var ground = new List<(IList<ulong> List, int Index)>();
        var hidden = new List<PlacementZoneHiddenItemChance>();
        foreach (var (_, archive) in archives)
            foreach (var zone in archive.Table)
            {
                string place = ZoneNames.Get(zone.Meta.ZoneID, locations).Place;
                foreach (var holder in zone.FieldItems)
                {
                    var list = holder.Field00.Flags;
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (!toItem.TryGetValue(list[j], out int item) || item <= 0) continue;
                        if (IsMachine(item))
                        {
                            int jj = j;
                            spots.Add(new MachineSpot($"Poké Ball del suelo: {place}", item, v => list[jj] = toHash[v], Accepts: toHash.ContainsKey));
                        }
                        else if (ItemLists.Holdable.Contains(item) && !ItemLists.Untouchable.Contains(item))
                            ground.Add((list, j));
                    }
                }
                foreach (var holder in zone.HiddenItems)
                    foreach (var chance in holder.Field00.Field02)
                    {
                        if (!toItem.TryGetValue(chance.Hash, out int item) || item <= 0) continue;
                        if (IsMachine(item))
                        {
                            var ch = chance;
                            spots.Add(new MachineSpot($"Destello: {place}", item, v => ch.Hash = toHash[v], Accepts: toHash.ContainsKey));
                        }
                        else if (!ItemLists.Untouchable.Contains(item))
                            hidden.Add(chance);
                    }
            }

        if (ground.Count + hidden.Count == 0)
        {
            Warnings.Add("Objetos del suelo: no se encontró ninguno en placement.gfpak.");
            return;
        }
        var pool = FieldPool(toHash);
        var groundValues = NewValues(mode, ground.Select(g => toItem[g.List[g.Index]]).ToList(), pool);
        for (int i = 0; i < ground.Count; i++) ground[i].List[ground[i].Index] = toHash[groundValues[i]];
        var hiddenValues = NewValues(mode, hidden.Select(h => toItem[h.Hash]).ToList(), pool);
        for (int i = 0; i < hidden.Count; i++) hidden[i].Hash = toHash[hiddenValues[i]];

        saves.Add(() =>
        {
            foreach (var (index, archive) in archives) pack[index] = FlatBufferConverter.SerializeFrom(archive);
            container[0] = pack.Write();
        });

        string how = mode == "SHUFFLE" ? "barajados entre sí" : mode == "RANDOM_EVEN" ? "al azar, repartidos por igual" : "al azar";
        Section(_log, "OBJETOS DEL SUELO");
        _log.AppendLine($"• {ground.Count} objetos de las Poké Balls visibles {how}.");
        _log.AppendLine($"• {hidden.Count} objetos posibles de los destellos {how}.");
        _log.AppendLine("• Las MT y DT del suelo se cambian por otras MT y DT (ver la sección MT Y DT). Los objetos clave no se tocan.");
        _log.AppendLine();
    }

    /// <summary>Regalos de MT/DT de los personajes (scripts bin/script/amx).</summary>
    private void CollectScriptGifts(List<MachineSpot> spots)
    {
        var scripts = Scripts("Regalos de MT de líderes y personajes");
        if (scripts == null) return;
        var gifts = ScriptItemGifts.Find(scripts, IsMachine);
        foreach (var g in gifts)
        {
            string who = GiftGivers.TryGetValue(g.Script.Name, out var name) ? name
                : g.Script.Name.StartsWith("sub_event_") ? $"un personaje (evento secundario {g.Script.Name[10..^4]})"
                : $"un personaje ({g.Script.Name})";
            spots.Add(new MachineSpot($"Regalo de {who}", g.Item, v => { foreach (int cell in g.Cells) g.Script.SetPackedValue(cell, v); }));
        }
    }

    private List<AmxScript>? _scripts;

    /// <summary>Los scripts del juego (bin/script/amx), leídos una sola vez; null si no se extrajeron.</summary>
    private List<AmxScript>? Scripts(string what)
    {
        if (_scripts != null) return _scripts;
        string? dir = RomfsDir == null ? null : Path.Combine(RomfsDir, AmxScript.RomfsFolder.Replace('/', Path.DirectorySeparatorChar));
        if (dir == null || !Directory.Exists(dir))
        {
            Warnings.Add($"{what}: no están los scripts del juego (vuelve a extraer la ROM), así que no se ha podido hacer.");
            return null;
        }
        return _scripts = Directory.GetFiles(dir, "*.amx")
            .Select(f => AmxScript.TryLoad(Path.GetFileName(f), File.ReadAllBytes(f)))
            .OfType<AmxScript>()
            .ToList();
    }

    /// <summary>Los scripts cambiados van al mod.</summary>
    private void SaveScripts()
    {
        foreach (var s in _scripts?.Where(s => s.Changed) ?? Enumerable.Empty<AmxScript>())
            ExtraFiles[$"{AmxScript.RomfsFolder}/{s.Name}"] = s.Write();
    }

    // ── Sin Dinamax ni Gigamax ───────────────────────────────────────────────

    private const int DynamaxBand = 1077;
    private const int PokeBall = 4;
    private const string DynamaxBandScript = "main_event_0330.amx";

    /// <summary>
    /// Regalos, estáticos e intercambios sin factor Gigamax (los entrenadores se tratan en
    /// RandomizeTrainers) y, si se pide, Magnolia da una Poké Ball en vez de la Maximuñequera.
    /// </summary>
    private void RemoveDynamax()
    {
        bool noDyn = _opt.Is("noDynamax"), noBand = _opt.Is("removeDynamaxBand");
        if (!noDyn && !noBand) return;
        Section(_log, "DINAMAX");

        if (noDyn)
        {
            int n = 0;
            var giftFile = _rom.GetFile(GameFile.EncounterTableGift);
            var gifts = FlatBufferConverter.DeserializeFrom<EncounterGiftArchive>(giftFile[0]);
            int giftsBefore = n;
            foreach (var g in gifts.Table.Where(x => x.CanGigantamax)) { g.CanGigantamax = false; n++; }
            if (n > giftsBefore) giftFile[0] = FlatBufferConverter.SerializeFrom(gifts);

            var staticFile = _rom.GetFile(GameFile.EncounterTableStatic);
            var statics = FlatBufferConverter.DeserializeFrom<EncounterStaticArchive>(staticFile[0]);
            int staticsBefore = n;
            foreach (var s in statics.Table.Where(x => x.CanGigantamax)) { s.CanGigantamax = false; n++; }
            if (n > staticsBefore) staticFile[0] = FlatBufferConverter.SerializeFrom(statics);

            var tradeFile = _rom.GetFile(GameFile.EncounterTableTrade);
            var trades = FlatBufferConverter.DeserializeFrom<EncounterTradeArchive>(tradeFile[0]);
            int tradesBefore = n;
            foreach (var t in trades.Table.Where(x => x.CanGigantamax)) { t.CanGigantamax = false; n++; }
            if (n > tradesBefore) tradeFile[0] = FlatBufferConverter.SerializeFrom(trades);

            _log.AppendLine("• Ningún entrenador puede usar el Dinamax ni el Gigamax (líderes y campeón incluidos).");
            if (n > 0) _log.AppendLine($"• {n} Pokémon regalados, estáticos o de intercambio sin factor Gigamax.");
        }

        if (noBand)
        {
            var script = Scripts("Quitar la Maximuñequera")?.FirstOrDefault(s => s.Name == DynamaxBandScript);
            var gift = script == null ? null : ScriptItemGifts.Find(new[] { script }, i => i == DynamaxBand).FirstOrDefault();
            if (gift == null)
            {
                Warnings.Add("Quitar la Maximuñequera: no se encontró el regalo de Magnolia en los scripts; se queda como está.");
            }
            else
            {
                foreach (int cell in gift.Cells) gift.Script.SetPackedValue(cell, PokeBall);
                _log.AppendLine("• Magnolia te da una Poké Ball en vez de la Maximuñequera, así que tú tampoco puedes dinamaxizar (experimental).");
            }
        }
        _log.AppendLine();
    }

    /// <summary>
    /// Reparte las MT entre los sitios de MT y las DT entre los de DT. Si <paramref name="complete"/>
    /// (están todos los sitios del juego), primero va una de cada para que ninguna se pierda; si no,
    /// se barajan las que ya había.
    /// </summary>
    private void AssignMachines(List<MachineSpot> spots, bool complete)
    {
        var lines = new List<string>();
        int changed = 0;
        foreach (var pouch in new[] { TmPouch, TrPouch })
        {
            var kind = spots.Where(s => Array.IndexOf(pouch, (ushort)s.Original) >= 0).ToList();
            var movable = kind.Where(s => !s.Fixed).OrderBy(_ => _rand.Next()).ToList();
            if (movable.Count == 0) continue;

            var deck = new List<int>();
            if (complete)
            {
                var have = new HashSet<int>(kind.Where(s => s.Fixed).Select(s => s.Original));
                deck.AddRange(Shuffled(pouch.Select(i => (int)i).Where(i => !have.Contains(i))));
                while (deck.Count < movable.Count) deck.AddRange(Shuffled(pouch.Select(i => (int)i)));
            }
            else deck.AddRange(Shuffled(movable.Select(s => s.Original)));

            for (int i = 0; i < movable.Count; i++)
            {
                var spot = movable[i];
                // Si la carta no vale aquí (repetida en la misma tienda, o una MT que el suelo no
                // puede guardar), se cambia por la primera de más adelante en el mazo que sí valga.
                var inShop = spot.Group < 0 ? new HashSet<int>()
                    : new HashSet<int>(movable.Take(i).Where(s => s.Group == spot.Group).Select(s => s.Current)
                        .Concat(kind.Where(s => s.Fixed && s.Group == spot.Group).Select(s => s.Original)));
                bool Fits(int card) => !inShop.Contains(card) && (spot.Accepts == null || spot.Accepts(card));
                if (!Fits(deck[i]))
                {
                    int j = deck.FindIndex(i + 1, Fits);
                    if (j > 0) (deck[i], deck[j]) = (deck[j], deck[i]);
                    else if (!Fits(deck[i])) deck[i] = spot.Original;
                }
                spot.Current = deck[i];
                spot.Set(deck[i]);
                if (spot.Current != spot.Original) changed++;
                if (spot.Group < 0) lines.Add($"• {spot.Where}: {MachineName(spot.Original)} → {MachineName(spot.Current)}");
            }

            if (complete)
            {
                var have = new HashSet<int>(kind.Select(s => s.Current));
                var missing = pouch.Where(i => !have.Contains(i)).Select(i => MachineName(i)).ToList();
                if (missing.Count > 0) Warnings.Add($"MT/DT que ya no se pueden conseguir: {string.Join(", ", missing)}.");
            }
        }

        Section(_log, "MT Y DT");
        int shopSlots = spots.Count(s => s.Group >= 0 && !s.Fixed);
        _log.AppendLine($"• {changed} MT/DT cambiadas por otras al azar (una MT por otra MT y una DT por otra DT){(complete ? "; todas siguen pudiéndose conseguir" : "")}.");
        if (shopSlots > 0) _log.AppendLine($"• Tiendas: {shopSlots} MT/DT a la venta cambiadas (cada tienda sin repetidas).");
        foreach (var l in lines.OrderBy(l => l, StringComparer.CurrentCulture)) _log.AppendLine(l);
        _log.AppendLine();
    }

    private void RandomizeShops(string mode, bool evo, bool x, List<MachineSpot> spots, List<Action> saves)
    {
        var file = _rom.GetFile(GameFile.Shops);
        var shops = FlatBufferConverter.DeserializeFrom<ShopInventory>(file[0]);
        // Las tiendas de los Centros Pokémon (las que crecen con las medallas) se dejan como están;
        // cambian las tiendas especiales (grandes almacenes, herbolario, MT, vendedores de DT…).
        var lists = shops.Single.Select(s => s.Inventories.Items).Where(l => l.Count > 0).ToList();
        bool Changeable(int item) => item > 0 && !ItemLists.Untouchable.Contains(item);

        // Las MT y DT de las tiendas: se reparten aparte (fijas si las tiendas no cambian).
        for (int g = 0; g < lists.Count; g++)
        {
            var l = lists[g];
            for (int i = 0; i < l.Count; i++)
                if (IsMachine(l[i]))
                {
                    int ii = i;
                    spots.Add(new MachineSpot($"Tienda {g}", l[i], v => l[ii] = v, Fixed: mode == "UNCHANGED", Group: g));
                }
        }
        if (mode == "UNCHANGED" && !evo && !x) return;

        var banned = new HashSet<int>(ItemLists.Untouchable);
        if (_opt.Is("banOPShopItems")) banned.UnionWith(ItemLists.Overpowered);
        if (_opt.Is("banBadRandomShopItems")) banned.UnionWith(ItemLists.Bad);
        if (_opt.Is("banRegularShopItems")) banned.UnionWith(Legal.Regular_Items_SWSH.Select(i => (int)i));
        var pool = ItemLists.Holdable.Where(i => !banned.Contains(i)).ToArray();

        int changed = 0;
        if (mode == "SHUFFLE")
        {
            var all = Shuffled(lists.SelectMany(l => l).Where(Changeable));
            int k = 0;
            foreach (var l in lists)
                for (int i = 0; i < l.Count && k < all.Length; i++)
                    if (Changeable(l[i])) { l[i] = all[k++]; changed++; }
        }
        else if (mode == "RANDOM")
        {
            foreach (var l in lists)
            {
                var used = new HashSet<int>();
                for (int i = 0; i < l.Count; i++)
                {
                    if (!Changeable(l[i])) continue;
                    int pick, tries = 0;
                    do pick = pool[_rand.Next(pool.Length)]; while (!used.Add(pick) && ++tries < 20);
                    l[i] = pick;
                    changed++;
                }
            }
        }

        var added = new List<string>();
        void Guarantee(IEnumerable<int> items)
        {
            var present = new HashSet<int>(lists.SelectMany(l => l).Concat(shops.Multi.SelectMany(m => m.Inventories).SelectMany(i => i.Items)));
            foreach (int item in items.Where(i => !present.Contains(i)))
            {
                lists[_rand.Next(lists.Count)].Add(item);
                added.Add(Item(item));
            }
        }
        if (lists.Count > 0 && evo) Guarantee(ItemLists.Evolution.Where(ItemLists.Holdable.Contains));
        if (lists.Count > 0 && x) Guarantee(ItemLists.XItems);

        saves.Add(() => file[0] = FlatBufferConverter.SerializeFrom(shops));
        Section(_log, "TIENDAS");
        if (mode != "UNCHANGED") _log.AppendLine($"• {changed} productos {(mode == "SHUFFLE" ? "barajados entre tiendas" : "al azar")} en {lists.Count} tiendas especiales (las tiendas de los Centros Pokémon no cambian; las MT y DT, en la sección MT Y DT).");
        if (added.Count > 0) _log.AppendLine($"• Añadidos para que se puedan comprar: {string.Join(", ", added)}.");
        _log.AppendLine();
    }

    // ── Guía de evoluciones ──────────────────────────────────────────────────

    /// <summary>Clave: (especie de origen, especie destino). El índice de la tabla es el de forma, no el de especie.</summary>
    private Dictionary<(int From, int To), string> Snapshot(EvolutionSet[] evos)
    {
        var items = _rom.GetStrings(TextName.ItemNames);
        string Item(int id) => id > 0 && id < items.Length ? items[id] : $"objeto {id}";

        var result = new Dictionary<(int, int), string>();
        for (int s = 0; s < evos.Length; s++)
        {
            int from = s <= Personal.MaxSpeciesID ? s
                : s < Personal.Table.Length && Personal.Table[s] is PersonalInfo8SWSH p ? p.DexIndexNational : s;
            foreach (var e in evos[s].PossibleEvolutions.Where(e => e.HasData))
                result[(from, e.Species)] = DescribeEvolution(e, Item);
        }
        return result;
    }

    private static string DescribeEvolution(EvolutionMethod e, Func<int, string> item)
    {
        string level = e.Level > 0 ? $" (a partir del Nv. {e.Level})" : "";
        return e.Method switch
        {
            EvolutionType.LevelUp => $"subir al Nv. {e.Level}",
            EvolutionType.LevelUpHeldItemDay => $"subir de nivel de día con {item(e.Argument)} equipado{level}",
            EvolutionType.LevelUpHeldItemNight => $"subir de nivel de noche con {item(e.Argument)} equipado{level}",
            EvolutionType.UseItem => $"usar {item(e.Argument)}{level}",
            EvolutionType.Trade => "intercambio",
            EvolutionType.TradeHeldItem => $"intercambio con {item(e.Argument)} equipado",
            EvolutionType.TradeShelmetKarrablast => "intercambio por Karrablast/Shelmet",
            _ => e.Method + level,
        };
    }


    // ── Comprobación ─────────────────────────────────────────────────────────

    /// <summary>Lee de nuevo los datos que toca el randomizer y resume lo que hay. Lanza si algo no se puede leer.</summary>
    public static IEnumerable<string> Describe(GameManagerSWSH rom)
    {
        var names = rom.GetStrings(TextName.SpeciesNames);
        string N(int s) => s >= 0 && s < names.Length ? names[s] : $"#{s}";

        var gifts = FlatBufferConverter.DeserializeFrom<EncounterGiftArchive>(rom.GetFile(GameFile.EncounterTableGift)[0]);
        var firstGifts = gifts.Table.Where(g => g.Level == 5).Take(3).Select(g => N(g.Species));
        yield return $"Regalos: {gifts.Table.Count} (primeros de Nv. 5: {string.Join(", ", firstGifts)})";

        var statics = FlatBufferConverter.DeserializeFrom<EncounterStaticArchive>(rom.GetFile(GameFile.EncounterTableStatic)[0]);
        yield return $"Estáticos: {statics.Table.Count} (Nv. 70: {string.Join(", ", statics.Table.Where(s => s.Level == 70).Select(s => N(s.Species)).Distinct())})";

        var trades = FlatBufferConverter.DeserializeFrom<EncounterTradeArchive>(rom.GetFile(GameFile.EncounterTableTrade)[0]);
        yield return $"Intercambios: {trades.Table.Count}";

        var pack = new GFPack(rom.GetFile(GameFile.WildData)[0]);
        foreach (var name in WildArchiveNames.Where(n => pack.GetIndexFileName(n) >= 0))
        {
            var arc = FlatBufferConverter.DeserializeFrom<EncounterArchive>(pack.GetDataFileName(name));
            int slots = arc.EncounterTables.Sum(t => t.SubTables.Sum(st => st.Slots.Count(s => s.Species > 0)));
            yield return $"Salvajes {name}: {arc.EncounterTables.Count} zonas, {slots} huecos";
        }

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
        yield return $"Entrenadores: {trainers.Length} (n.º 5: {string.Join(", ", trainers[5].Team.Select(p => $"{N(p.Species)} Nv. {p.Level}"))})";

        var pt = rom.Data.PersonalData;
        var bulba = (PersonalInfo8SWSH)pt.GetFormEntry(1, 0);
        yield return $"Bulbasaur: tipos {bulba.Type1}/{bulba.Type2}, PS {bulba.HP} Atq {bulba.ATK}, MT compatibles {bulba.TMHM.Count(b => b)}/{bulba.TMHM.Length}";

        var kadabra = rom.Data.EvolutionData.LoadAll()[64].PossibleEvolutions.Where(e => e.HasData).Select(e => $"{e.Method} Nv. {e.Level}");
        yield return $"Kadabra evoluciona por: {string.Join(", ", kadabra)}";
    }

    // ── Registros ────────────────────────────────────────────────────────────

    public void WriteLogs(string dir, BridgeResult result)
    {
        Directory.CreateDirectory(dir);
        if (_opt.CreateSpoilerLog)
        {
            if (Warnings.Count > 0)
            {
                Section(_log, "AVISOS");
                foreach (var w in Warnings) _log.AppendLine("• " + w);
            }
            result.SpoilerLogPath = Path.Combine(dir, $"Registro_Randomizer_{_seed}.txt");
            File.WriteAllText(result.SpoilerLogPath, _log.ToString(), Encoding.UTF8);
        }
        if (_opt.CreateNuzlockeGuide)
        {
            result.NuzlockeGuidePath = Path.Combine(dir, $"Guia_Nuzlocke_{_seed}.txt");
            File.WriteAllText(result.NuzlockeGuidePath, _nuzlocke.ToString(), Encoding.UTF8);
        }
        if (_opt.CreateEvolutionGuide && _evoChanges > 0)
        {
            result.EvolutionGuidePath = Path.Combine(dir, $"Guia_Evoluciones_{_seed}.txt");
            File.WriteAllText(result.EvolutionGuidePath, _evos.ToString(), Encoding.UTF8);
        }
    }
}
