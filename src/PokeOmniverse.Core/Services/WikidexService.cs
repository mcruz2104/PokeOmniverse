#nullable enable
using System.Reflection;
using System.Text.Json;
using PKHeX.Core;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

public class WikidexService
{
    private static readonly Lazy<WikidexService> _instance = new(() => new WikidexService());
    public static WikidexService Instance => _instance.Value;

    private readonly List<WikidexPokemon> _allPokemon = new();
    private readonly Dictionary<int, WikidexPokemon> _pokemonById = new();
    private readonly Dictionary<int, MoveMetadata> _moveDatabase = new();
    private readonly object _lock = new();
    private bool _isInitialized = false;

    private record MoveMetadata(int Id, string Name, int Power, int Accuracy, string Category, int PP, string Type);

    private static readonly string[] Standard18Types = new[]
    {
        "Normal", "Fire", "Water", "Grass", "Electric", "Ice",
        "Fighting", "Poison", "Ground", "Flying", "Psychic", "Bug",
        "Rock", "Ghost", "Dragon", "Steel", "Dark", "Fairy"
    };

    private static readonly string[] TypesEnTable = new[]
    {
        "Normal", "Fighting", "Flying", "Poison", "Ground",
        "Rock", "Bug", "Ghost", "Steel", "Fire",
        "Water", "Grass", "Electric", "Psychic", "Ice",
        "Dragon", "Dark", "Fairy"
    };

    private static readonly string[] EggGroupNamesEs = new[]
    {
        "Ninguno", "Monstruo", "Agua 1", "Bicho", "Volador", "Campo", "Hada",
        "Planta", "Humanoide", "Agua 3", "Mineral", "Amorfo",
        "Agua 2", "Ditto", "Dragón", "Desconocido"
    };

    public WikidexService()
    {
        Initialize();
    }

    public void Initialize()
    {
        lock (_lock)
        {
            if (_isInitialized) return;

            LoadMoveDatabase();
            LoadAllPokemon();
            _isInitialized = true;
        }
    }

    private void LoadMoveDatabase()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("PokeOmniverse.Core.Resources.moves.json");
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                string json = reader.ReadToEnd();
                var doc = JsonDocument.Parse(json);
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    var elem = prop.Value;
                    int id = elem.GetProperty("id").GetInt32();
                    string name = elem.GetProperty("name").GetString() ?? "";
                    int power = elem.GetProperty("power").GetInt32();
                    int acc = elem.GetProperty("accuracy").GetInt32();
                    string cat = elem.GetProperty("category").GetString() ?? "Status";
                    int pp = elem.GetProperty("pp").GetInt32();
                    string type = elem.GetProperty("type").GetString() ?? "Normal";

                    _moveDatabase[id] = new MoveMetadata(id, name, power, acc, cat, pp, type);
                }
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("WIKIDEX", $"Error loading moves database: {ex.Message}");
        }
    }

    private void LoadAllPokemon()
    {
        try
        {
            var personal = PersonalTable.SV;
            var evoTree = EvolutionTree.GetEvolutionTree(EntityContext.Gen9);
            var stringsEs = GameInfo.GetStrings("es");
            var stringsEn = GameInfo.GetStrings("en");

            for (ushort species = 1; species <= 1025; species++)
            {
                var entry = personal.GetFormEntry(species, 0);
                if (entry == null) continue;

                var poke = new WikidexPokemon
                {
                    Id = species,
                    NameEs = species < stringsEs.Species.Count ? stringsEs.Species[species] : $"Pokémon #{species}",
                    NameEn = species < stringsEn.Species.Count ? stringsEn.Species[species] : $"Pokémon #{species}",
                    Name = species < stringsEs.Species.Count ? stringsEs.Species[species] : $"Pokémon #{species}",
                    Generation = GetGeneration(species),
                    Hp = entry.HP,
                    Atk = entry.ATK,
                    Def = entry.DEF,
                    SpA = entry.SPA,
                    SpD = entry.SPD,
                    Spe = entry.SPE,
                    HeightM = entry.Height / 10.0,
                    WeightKg = entry.Weight / 10.0,
                    CatchRate = entry.CatchRate,
                    BaseExp = entry.BaseEXP,
                    GenderRatio = entry.Gender
                };

                // Types
                int t1Idx = entry.Type1;
                int t2Idx = entry.Type2;
                poke.Type1 = t1Idx >= 0 && t1Idx < TypesEnTable.Length ? TypesEnTable[t1Idx] : "Normal";
                poke.Type2 = t2Idx >= 0 && t2Idx < TypesEnTable.Length && t2Idx != t1Idx ? TypesEnTable[t2Idx] : "";
                poke.Type1Es = TypeColors.GetNameEs(poke.Type1);
                poke.Type2Es = !string.IsNullOrEmpty(poke.Type2) ? TypeColors.GetNameEs(poke.Type2) : "";
                poke.Type1Color = TypeColors.GetHexColor(poke.Type1);
                poke.Type2Color = !string.IsNullOrEmpty(poke.Type2) ? TypeColors.GetHexColor(poke.Type2) : "#334155";

                // Egg Groups
                int eg1 = entry.EggGroup1;
                int eg2 = entry.EggGroup2;
                poke.EggGroup1 = eg1 >= 0 && eg1 < EggGroupNamesEs.Length ? EggGroupNamesEs[eg1] : "Ninguno";
                poke.EggGroup2 = eg2 >= 0 && eg2 < EggGroupNamesEs.Length ? EggGroupNamesEs[eg2] : "";

                // Abilities
                AddAbility(poke, entry.Ability1, "Habilidad 1", "Ability 1", false, stringsEs, stringsEn);
                if (entry.Ability2 > 0 && entry.Ability2 != entry.Ability1)
                {
                    AddAbility(poke, entry.Ability2, "Habilidad 2", "Ability 2", false, stringsEs, stringsEn);
                }
                if (entry.AbilityH > 0 && entry.AbilityH != entry.Ability1 && entry.AbilityH != entry.Ability2)
                {
                    AddAbility(poke, entry.AbilityH, "Habilidad Oculta", "Hidden Ability", true, stringsEs, stringsEn);
                }

                // Type Matchups (Defensive & Offensive)
                poke.DefensiveMatchups = CalculateDefensiveMatchups(poke.Type1, poke.Type2);
                poke.OffensiveMatchups = CalculateOffensiveMatchups(poke.Type1, poke.Type2);

                // Evolutions
                poke.Evolutions = BuildEvolutionChain(species, evoTree, stringsEs, stringsEn);

                // Learnset
                poke.Learnset = BuildLearnset(species, stringsEs, stringsEn);

                _allPokemon.Add(poke);
                _pokemonById[species] = poke;
            }

            SystemLogger.Instance.Info("WIKIDEX", $"Loaded {_allPokemon.Count} Pokémon into Universal Wikidex");
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Error("WIKIDEX", $"Error initializing Wikidex Pokémon: {ex.Message}");
        }
    }

    private static void AddAbility(WikidexPokemon poke, int abilityId, string slot, string slotEn, bool isHidden, GameStrings es, GameStrings en)
    {
        if (abilityId <= 0) return;
        string nameEs = abilityId < es.Ability.Count ? es.Ability[abilityId] : $"Habilidad {abilityId}";
        string nameEn = abilityId < en.Ability.Count ? en.Ability[abilityId] : $"Ability {abilityId}";
        poke.Abilities.Add(new WikidexAbilityEntry
        {
            AbilityId = abilityId,
            Name = nameEs,
            NameEs = nameEs,
            NameEn = nameEn,
            SlotLabel = slot,
            SlotLabelEn = slotEn,
            IsHidden = isHidden
        });
    }

    private List<WikidexEvolutionNode> BuildEvolutionChain(ushort species, EvolutionTree evoTree, GameStrings es, GameStrings en)
    {
        var result = new List<WikidexEvolutionNode>();
        try
        {
            var (baseSpecies, _) = evoTree.GetBaseSpeciesForm(species, 0);
            var visited = new HashSet<int>();
            var queue = new Queue<(ushort Sp, string Method, string MethodEn)>();
            queue.Enqueue((baseSpecies, "Forma Básica", "Base form"));

            var fwd = (EvolutionForwardPersonal)evoTree.Forward;

            while (queue.Count > 0)
            {
                var (curSp, method, methodEn) = queue.Dequeue();
                if (!visited.Add(curSp)) continue;

                string spName = curSp < es.Species.Count ? es.Species[curSp] : $"#{curSp}";
                string spNameEn = curSp < en.Species.Count ? en.Species[curSp] : $"#{curSp}";

                result.Add(new WikidexEvolutionNode
                {
                    SpeciesId = curSp,
                    SpeciesName = spName,
                    SpeciesNameEn = spNameEn,
                    MethodDescription = method,
                    MethodDescriptionEn = methodEn,
                    IsCurrent = (curSp == species)
                });

                var links = fwd.GetForward(curSp, 0);
                for (int i = 0; i < links.Length; i++)
                {
                    var link = links.Span[i];
                    if (link.Species > 0 && !visited.Contains(link.Species))
                    {
                        string evoDesc = FormatEvolutionMethod(link, es, false);
                        string evoDescEn = FormatEvolutionMethod(link, en, true);
                        queue.Enqueue(((ushort)link.Species, evoDesc, evoDescEn));
                    }
                }
            }
        }
        catch
        {
            string spName = species < es.Species.Count ? es.Species[species] : $"#{species}";
            result.Add(new WikidexEvolutionNode
            {
                SpeciesId = species,
                SpeciesName = spName,
                SpeciesNameEn = species < en.Species.Count ? en.Species[species] : spName,
                MethodDescription = "Forma Única",
                MethodDescriptionEn = "Only form",
                IsCurrent = true
            });
        }
        return result;
    }

    private static string FormatEvolutionMethod(EvolutionMethod link, GameStrings s, bool en)
    {
        string T(string es, string eng) => en ? eng : es;
        string lv = T("Nivel", "Level");
        return link.Method switch
        {
            EvolutionType.LevelUp => link.Level > 0 ? $"{lv} {link.Level}" : T("Subir Nivel", "Level up"),
            EvolutionType.LevelUpFriendship => T("Amistad alta", "High friendship"),
            EvolutionType.LevelUpFriendshipMorning => T("Amistad (Día)", "Friendship (Day)"),
            EvolutionType.LevelUpFriendshipNight => T("Amistad (Noche)", "Friendship (Night)"),
            EvolutionType.Trade => T("Intercambio", "Trade"),
            EvolutionType.TradeHeldItem => link.Argument > 0 && link.Argument < s.Item.Count
                ? $"{T("Intercambio", "Trade")} + {s.Item[link.Argument]}"
                : T("Intercambio con objeto", "Trade holding item"),
            EvolutionType.UseItem => link.Argument > 0 && link.Argument < s.Item.Count
                ? $"{T("Usar", "Use")} {s.Item[link.Argument]}"
                : T("Usar Objeto", "Use item"),
            EvolutionType.LevelUpKnowMove => link.Argument > 0 && link.Argument < s.Move.Count
                ? $"{T("Conocer", "Knows")} {s.Move[link.Argument]}"
                : T("Conocer movimiento", "Knows a move"),
            EvolutionType.LevelUpWithTeammate => T("Con compañero en equipo", "With a teammate"),
            EvolutionType.LevelUpMale => $"{lv} {link.Level} {T("(Macho)", "(Male)")}",
            EvolutionType.LevelUpFemale => $"{lv} {link.Level} {T("(Hembra)", "(Female)")}",
            EvolutionType.LevelUpMorning => $"{lv} {link.Level} {T("(Día)", "(Day)")}",
            EvolutionType.LevelUpNight => $"{lv} {link.Level} {T("(Noche)", "(Night)")}",
            EvolutionType.LevelUpDusk => $"{lv} {link.Level} {T("(Atardecer)", "(Dusk)")}",
            EvolutionType.LevelUpWeather => T("Lluvia o Niebla", "Rain or fog"),
            EvolutionType.LevelUpWalkStepsWith => T("1000 pasos en Modo Envíos", "1000 steps in Let's Go mode"),
            EvolutionType.LevelUpUnionCircle => T("Círculo Unión (Multijugador)", "Union Circle (multiplayer)"),
            EvolutionType.LevelUpCollect999 => T("999 Monedas Gimmighoul", "999 Gimmighoul Coins"),
            EvolutionType.LevelUpDefeatEquals => T("Derrotar 3 Bisharp líderes", "Defeat 3 leader Bisharp"),
            EvolutionType.Spin => T("Girar con dulce equipado", "Spin holding a Sweet"),
            EvolutionType.CriticalHitsInBattle => T("3 golpes críticos en 1 combate", "3 critical hits in 1 battle"),
            EvolutionType.HitPointsLostInBattle => T("Perder 49+ PS sin debilitarse", "Lose 49+ HP without fainting"),
            _ => link.Level > 0 ? $"{lv} {link.Level}" : T("Evolución especial", "Special evolution")
        };
    }

    private List<WikidexMoveEntry> BuildLearnset(ushort species, GameStrings es, GameStrings en)
    {
        var result = new List<WikidexMoveEntry>();
        try
        {
            var ls = LearnSource9SV.Instance.GetLearnset(species, 0);
            var moves = ls.GetAllMoves();
            var levels = ls.GetAllLevels();

            for (int i = 0; i < moves.Length; i++)
            {
                int moveId = moves[i];
                int lvl = levels[i];

                string mNameEs = moveId < es.Move.Count ? es.Move[moveId] : $"Movimiento {moveId}";
                string mNameEn = moveId < en.Move.Count ? en.Move[moveId] : $"Move {moveId}";

                int power = 0;
                int accuracy = 100;
                string category = "Physical";
                int pp = MoveInfo.GetPP(EntityContext.Gen9, (ushort)moveId);
                byte typeByte = MoveInfo.GetType((ushort)moveId, EntityContext.Gen9);
                string moveType = typeByte < TypesEnTable.Length ? TypesEnTable[typeByte] : "Normal";

                if (_moveDatabase.TryGetValue(moveId, out var meta))
                {
                    power = meta.Power;
                    accuracy = meta.Accuracy;
                    category = meta.Category;
                    if (pp == 0) pp = meta.PP;
                    if (!string.IsNullOrEmpty(meta.Type)) moveType = meta.Type;
                }

                result.Add(new WikidexMoveEntry
                {
                    Level = lvl,
                    MoveId = moveId,
                    MoveName = mNameEs,
                    MoveNameEn = mNameEn,
                    MoveType = moveType,
                    MoveTypeEs = TypeColors.GetNameEs(moveType),
                    MoveTypeColor = TypeColors.GetHexColor(moveType),
                    Category = category,
                    Power = power,
                    Accuracy = accuracy,
                    PP = pp > 0 ? pp : 10
                });
            }

            result.Sort((a, b) => a.Level.CompareTo(b.Level));
        }
        catch
        {
            // Fallback empty learnset
        }
        return result;
    }

    public static int GetGeneration(int speciesId)
    {
        if (speciesId <= 151) return 1;
        if (speciesId <= 251) return 2;
        if (speciesId <= 386) return 3;
        if (speciesId <= 493) return 4;
        if (speciesId <= 649) return 5;
        if (speciesId <= 721) return 6;
        if (speciesId <= 809) return 7;
        if (speciesId <= 905) return 8;
        return 9;
    }

    // -------------------------------------------------------------
    // TYPE EFFECTIVENESS MATRIX (18 Standard Pokémon Types)
    // -------------------------------------------------------------
    public static double GetEffectiveness(string attackType, string defendType)
    {
        if (string.IsNullOrWhiteSpace(attackType) || string.IsNullOrWhiteSpace(defendType))
            return 1.0;

        string atk = attackType.Trim();
        string def = defendType.Trim();

        return (atk.ToLowerInvariant(), def.ToLowerInvariant()) switch
        {
            // Normal
            ("normal", "rock") => 0.5,
            ("normal", "steel") => 0.5,
            ("normal", "ghost") => 0.0,

            // Fighting
            ("fighting", "normal") => 2.0,
            ("fighting", "ice") => 2.0,
            ("fighting", "rock") => 2.0,
            ("fighting", "dark") => 2.0,
            ("fighting", "steel") => 2.0,
            ("fighting", "flying") => 0.5,
            ("fighting", "poison") => 0.5,
            ("fighting", "bug") => 0.5,
            ("fighting", "psychic") => 0.5,
            ("fighting", "fairy") => 0.5,
            ("fighting", "ghost") => 0.0,

            // Flying
            ("flying", "grass") => 2.0,
            ("flying", "fighting") => 2.0,
            ("flying", "bug") => 2.0,
            ("flying", "electric") => 0.5,
            ("flying", "rock") => 0.5,
            ("flying", "steel") => 0.5,

            // Poison
            ("poison", "grass") => 2.0,
            ("poison", "fairy") => 2.0,
            ("poison", "poison") => 0.5,
            ("poison", "ground") => 0.5,
            ("poison", "rock") => 0.5,
            ("poison", "ghost") => 0.5,
            ("poison", "steel") => 0.0,

            // Ground
            ("ground", "fire") => 2.0,
            ("ground", "electric") => 2.0,
            ("ground", "poison") => 2.0,
            ("ground", "rock") => 2.0,
            ("ground", "steel") => 2.0,
            ("ground", "grass") => 0.5,
            ("ground", "bug") => 0.5,
            ("ground", "flying") => 0.0,

            // Rock
            ("rock", "fire") => 2.0,
            ("rock", "ice") => 2.0,
            ("rock", "flying") => 2.0,
            ("rock", "bug") => 2.0,
            ("rock", "fighting") => 0.5,
            ("rock", "ground") => 0.5,
            ("rock", "steel") => 0.5,

            // Bug
            ("bug", "grass") => 2.0,
            ("bug", "psychic") => 2.0,
            ("bug", "dark") => 2.0,
            ("bug", "fire") => 0.5,
            ("bug", "fighting") => 0.5,
            ("bug", "poison") => 0.5,
            ("bug", "flying") => 0.5,
            ("bug", "ghost") => 0.5,
            ("bug", "steel") => 0.5,
            ("bug", "fairy") => 0.5,

            // Ghost
            ("ghost", "psychic") => 2.0,
            ("ghost", "ghost") => 2.0,
            ("ghost", "dark") => 0.5,
            ("ghost", "normal") => 0.0,

            // Steel
            ("steel", "ice") => 2.0,
            ("steel", "rock") => 2.0,
            ("steel", "fairy") => 2.0,
            ("steel", "fire") => 0.5,
            ("steel", "water") => 0.5,
            ("steel", "electric") => 0.5,
            ("steel", "steel") => 0.5,

            // Fire
            ("fire", "grass") => 2.0,
            ("fire", "ice") => 2.0,
            ("fire", "bug") => 2.0,
            ("fire", "steel") => 2.0,
            ("fire", "fire") => 0.5,
            ("fire", "water") => 0.5,
            ("fire", "rock") => 0.5,
            ("fire", "dragon") => 0.5,

            // Water
            ("water", "fire") => 2.0,
            ("water", "ground") => 2.0,
            ("water", "rock") => 2.0,
            ("water", "water") => 0.5,
            ("water", "grass") => 0.5,
            ("water", "dragon") => 0.5,

            // Grass
            ("grass", "water") => 2.0,
            ("grass", "ground") => 2.0,
            ("grass", "rock") => 2.0,
            ("grass", "fire") => 0.5,
            ("grass", "grass") => 0.5,
            ("grass", "poison") => 0.5,
            ("grass", "flying") => 0.5,
            ("grass", "bug") => 0.5,
            ("grass", "dragon") => 0.5,
            ("grass", "steel") => 0.5,

            // Electric
            ("electric", "water") => 2.0,
            ("electric", "flying") => 2.0,
            ("electric", "electric") => 0.5,
            ("electric", "grass") => 0.5,
            ("electric", "dragon") => 0.5,
            ("electric", "ground") => 0.0,

            // Psychic
            ("psychic", "fighting") => 2.0,
            ("psychic", "poison") => 2.0,
            ("psychic", "psychic") => 0.5,
            ("psychic", "steel") => 0.5,
            ("psychic", "dark") => 0.0,

            // Ice
            ("ice", "grass") => 2.0,
            ("ice", "ground") => 2.0,
            ("ice", "flying") => 2.0,
            ("ice", "dragon") => 2.0,
            ("ice", "fire") => 0.5,
            ("ice", "water") => 0.5,
            ("ice", "ice") => 0.5,
            ("ice", "steel") => 0.5,

            // Dragon
            ("dragon", "dragon") => 2.0,
            ("dragon", "steel") => 0.5,
            ("dragon", "fairy") => 0.0,

            // Dark
            ("dark", "psychic") => 2.0,
            ("dark", "ghost") => 2.0,
            ("dark", "fighting") => 0.5,
            ("dark", "dark") => 0.5,
            ("dark", "fairy") => 0.5,

            // Fairy
            ("fairy", "fighting") => 2.0,
            ("fairy", "dragon") => 2.0,
            ("fairy", "dark") => 2.0,
            ("fairy", "fire") => 0.5,
            ("fairy", "poison") => 0.5,
            ("fairy", "steel") => 0.5,

            _ => 1.0
        };
    }

    public static WikidexTypeMatchupsGroup CalculateDefensiveMatchups(string type1, string? type2)
    {
        var group = new WikidexTypeMatchupsGroup();
        bool hasType2 = !string.IsNullOrWhiteSpace(type2) && !type2.Equals("None", StringComparison.OrdinalIgnoreCase) && !type2.Equals(type1, StringComparison.OrdinalIgnoreCase);

        foreach (var atkType in Standard18Types)
        {
            double mult1 = GetEffectiveness(atkType, type1);
            double mult2 = hasType2 ? GetEffectiveness(atkType, type2!) : 1.0;
            double total = mult1 * mult2;

            var item = new WikidexTypeMatchup
            {
                TypeName = atkType,
                TypeNameEs = TypeColors.GetNameEs(atkType),
                TypeColor = TypeColors.GetHexColor(atkType),
                Multiplier = total
            };

            group.AllTypes.Add(item);

            if (total >= 4.0) group.ExtremeWeakness.Add(item);
            else if (total >= 2.0) group.Weakness.Add(item);
            else if (total == 1.0) group.Normal.Add(item);
            else if (total == 0.5) group.Resistance.Add(item);
            else if (total > 0.0 && total < 0.5) group.ExtremeResistance.Add(item);
            else if (total == 0.0) group.Immunity.Add(item);
        }

        return group;
    }

    public static WikidexTypeMatchupsGroup CalculateOffensiveMatchups(string type1, string? type2)
    {
        var group = new WikidexTypeMatchupsGroup();
        bool hasType2 = !string.IsNullOrWhiteSpace(type2) && !type2.Equals("None", StringComparison.OrdinalIgnoreCase) && !type2.Equals(type1, StringComparison.OrdinalIgnoreCase);

        foreach (var defType in Standard18Types)
        {
            double m1 = GetEffectiveness(type1, defType);
            double m2 = hasType2 ? GetEffectiveness(type2!, defType) : 0.0;
            double best = hasType2 ? Math.Max(m1, m2) : m1;

            var item = new WikidexTypeMatchup
            {
                TypeName = defType,
                TypeNameEs = TypeColors.GetNameEs(defType),
                TypeColor = TypeColors.GetHexColor(defType),
                Multiplier = best
            };

            group.AllTypes.Add(item);

            if (best >= 4.0) group.ExtremeWeakness.Add(item);
            else if (best >= 2.0) group.Weakness.Add(item);
            else if (best == 1.0) group.Normal.Add(item);
            else if (best == 0.5) group.Resistance.Add(item);
            else if (best > 0.0 && best < 0.5) group.ExtremeResistance.Add(item);
            else if (best == 0.0) group.Immunity.Add(item);
        }

        // Also check if any dual-typed defender is hit for x4 by STAB types
        // (E.g. Ice hits Grass/Flying for x4; Water hits Fire/Ground for x4; Grass hits Water/Ground for x4)
        for (int i = 0; i < Standard18Types.Length; i++)
        {
            for (int j = i + 1; j < Standard18Types.Length; j++)
            {
                string dt1 = Standard18Types[i];
                string dt2 = Standard18Types[j];

                double dual1 = GetEffectiveness(type1, dt1) * GetEffectiveness(type1, dt2);
                double dual2 = hasType2 ? GetEffectiveness(type2!, dt1) * GetEffectiveness(type2!, dt2) : 0.0;
                double bestDual = Math.Max(dual1, dual2);

                if (bestDual >= 4.0)
                {
                    string comboName = $"{TypeColors.GetNameEs(dt1)} / {TypeColors.GetNameEs(dt2)}";
                    group.ExtremeWeakness.Add(new WikidexTypeMatchup
                    {
                        TypeName = $"{dt1}/{dt2}",
                        TypeNameEs = comboName,
                        TypeColor = TypeColors.GetHexColor(dt1),
                        Multiplier = 4.0
                    });
                }
            }
        }

        return group;
    }

    public IReadOnlyList<WikidexPokemon> GetAllPokemon() => _allPokemon;

    public WikidexPokemon? GetPokemon(int id)
    {
        return _pokemonById.TryGetValue(id, out var poke) ? poke : null;
    }

    public List<WikidexPokemon> Filter(string? search, int? generationFilter, string? typeFilter)
    {
        IEnumerable<WikidexPokemon> query = _allPokemon;

        if (generationFilter.HasValue && generationFilter.Value > 0)
        {
            query = query.Where(p => p.Generation == generationFilter.Value);
        }

        if (!string.IsNullOrWhiteSpace(typeFilter) && !typeFilter.Equals("Todos", StringComparison.OrdinalIgnoreCase) && !typeFilter.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(p => p.Type1.Equals(typeFilter, StringComparison.OrdinalIgnoreCase) ||
                                     p.Type2.Equals(typeFilter, StringComparison.OrdinalIgnoreCase) ||
                                     p.Type1Es.Equals(typeFilter, StringComparison.OrdinalIgnoreCase) ||
                                     p.Type2Es.Equals(typeFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            string s = search.Trim().ToLowerInvariant();
            query = query.Where(p => p.Name.ToLowerInvariant().Contains(s) ||
                                     p.NameEs.ToLowerInvariant().Contains(s) ||
                                     p.NameEn.ToLowerInvariant().Contains(s) ||
                                     p.Id.ToString().Contains(s) ||
                                     p.FormattedId.ToLowerInvariant().Contains(s) ||
                                     p.ShortFormattedId.ToLowerInvariant().Contains(s) ||
                                     p.Type1.ToLowerInvariant().Contains(s) ||
                                     p.Type2.ToLowerInvariant().Contains(s) ||
                                     p.Type1Es.ToLowerInvariant().Contains(s) ||
                                     p.Type2Es.ToLowerInvariant().Contains(s));
        }

        return query.ToList();
    }
}
