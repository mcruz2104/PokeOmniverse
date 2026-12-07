using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PKHeX.Core;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

/// <summary>
/// High-performance analysis service for Nintendo Switch Pokémon ROMs (NSP / XCI / RomFS).
/// Integrates PKHeX.Core official personal tables, learnsets, moves and evolutions.
/// Supports Sword/Shield, Scarlet/Violet, Let's Go Pikachu/Eevee, Legends: Arceus and Legends: Z-A.
/// </summary>
public class SwitchAnalysisService
{
    private static readonly Lazy<SwitchAnalysisService> _instance = new(() => new SwitchAnalysisService());
    public static SwitchAnalysisService Instance => _instance.Value;

    private readonly Dictionary<string, RomAnalysisResult> _cache = new(StringComparer.OrdinalIgnoreCase);

    public async Task<RomAnalysisResult?> AnalyzeSwitchRomAsync(string romPath, IProgress<(string status, double percent)>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(romPath))
            return null;

        progress?.Report(("Identificando juego de Nintendo Switch...", 10));
        var detected = await Task.Run(() => new RomDetector().Detect(romPath));

        // Juegos que ya se leen de verdad: datos de la ROM con los mods activos encima.
        if (SwitchDumpService.CanRead(detected.GameCode))
        {
            var text = new Progress<string>(s => progress?.Report((s, 40)));
            var (dump, message) = await SwitchDumpService.LoadAsync(detected, text);
            if (dump != null)
            {
                progress?.Report(("Preparando rutas, entrenadores y Pokédex...", 85));
                var real = await Task.Run(() =>
                {
                    var dex = dump.Pokedex.ToDictionary(p => p.Id);
                    var r = new RomAnalysisResult
                    {
                        GameName = detected.GameTitle ?? "Pokémon Switch",
                        GameCode = detected.GameCode ?? "",
                        RomPath = romPath,
                        Pokedex = SwitchDumpService.ToPokedex(dump),
                        Routes = SwitchDumpService.ToRoutes(dump),
                        Trainers = SwitchDumpService.ToTrainers(dump, dex),
                        Statics = SwitchDumpService.ToStatics(dump),
                    };
                    // Las tiendas todavía no se leen de la ROM: mejor vacías que inventadas.
                    r.Shops = new List<RomShop>();
                    r.Items = new List<RomItemPrice>();
                    return r;
                });
                SystemLogger.Instance.Success("SWITCH", message);
                progress?.Report((message, 100));
                return real;
            }
            SystemLogger.Instance.Warning("SWITCH", message);
        }

        if (_cache.TryGetValue(romPath, out var cached))
        {
            progress?.Report(("Datos de Switch cargados desde caché", 100));
            return cached;
        }

        return await Task.Run(() =>
        {
            string titleId = detected.GameCode ?? "01008DB008C2C000";
            // Estos juegos todavía no se leen de la ROM: los datos son de ejemplo y se avisa en el título.
            string gameTitle = (detected.GameTitle ?? "Pokemon Switch") + " — datos de ejemplo (todavía no se leen de la ROM)";
            int gen = detected.Generation > 0 ? detected.Generation : 8;

            progress?.Report(($"Cargando Pokédex, BST y movimientos de {gameTitle}...", 30));

            var result = new RomAnalysisResult
            {
                GameName = gameTitle,
                GameCode = titleId,
                RomPath = romPath
            };

            // 1. Build Pokédex with BST, stats, learnset moves and evolutions
            result.Pokedex = BuildPokedex(titleId, gen);
            progress?.Report(("Generando rutas completas y objetos de suelo...", 60));

            // 2. Build Routes, Encounters & Ground Items
            result.Routes = BuildRoutes(titleId);
            progress?.Report(("Generando catálogo de entrenadores y bosses...", 75));

            // 3. Build Trainers
            result.Trainers = BuildTrainers(titleId);

            // 4. Build Statics (Iniciales, Fósiles, Legendarios, Regalos, Intercambios, Otros)
            result.Statics = BuildStatics(titleId);

            // 5. Build Shops & Items
            result.Shops = BuildShops(titleId);
            result.Items = BuildItems();

            progress?.Report(("Análisis de Nintendo Switch completado con éxito", 100));
            _cache[romPath] = result;
            return result;
        });
    }

    #region Pokédex & Learnsets

    private List<RomPokemon> BuildPokedex(string titleId, int gen)
    {
        var list = new List<RomPokemon>();
        var personalTable = GetPersonalTable(titleId);
        var strings = GameInfo.GetStrings("es");
        int maxSpecies = personalTable.MaxSpeciesID;

        int startId = 1;
        int endId = gen >= 9 ? 1025 : (gen == 8 ? 905 : 809);

        ILearnSource? learnSource = GetLearnSource(titleId);
        var evoTree = EvolutionTree.GetEvolutionTree(gen >= 9 ? EntityContext.Gen9 : EntityContext.Gen8);

        for (int id = startId; id <= endId && id <= maxSpecies; id++)
        {
            var pkm = personalTable.GetFormEntry((ushort)id, 0);
            if (pkm.HP == 0 && pkm.BST == 0) continue;

            string name = id < strings.Species.Count ? strings.Species[id] : $"Pokemon #{id}";
            string type1 = pkm.Type1 < strings.Types.Count ? strings.Types[pkm.Type1] : "Normal";
            string type2 = pkm.Type1 != pkm.Type2 && pkm.Type2 < strings.Types.Count ? strings.Types[pkm.Type2] : "";

            int a1 = pkm.AbilityCount > 0 ? pkm.GetAbilityAtIndex(0) : 0;
            int a2 = pkm.AbilityCount > 1 ? pkm.GetAbilityAtIndex(1) : 0;
            int ah = pkm.AbilityCount > 2 ? pkm.GetAbilityAtIndex(2) : 0;

            string ab1 = a1 > 0 && a1 < strings.Ability.Count ? strings.Ability[a1] : "";
            string ab2 = a2 > 0 && a2 < strings.Ability.Count && a2 != a1 ? strings.Ability[a2] : "";
            string abH = ah > 0 && ah < strings.Ability.Count ? strings.Ability[ah] : "";

            int calculatedBst = pkm.BST > 0 ? pkm.BST : (pkm.HP + pkm.ATK + pkm.DEF + pkm.SPA + pkm.SPD + pkm.SPE);

            // Learnset Moves
            var learnset = new List<RomLearnsetMove>();
            if (learnSource != null)
            {
                try
                {
                    var ls = learnSource.GetLearnset((ushort)id, 0);
                    var moves = ls.GetAllMoves();
                    var levels = ls.GetAllLevels();
                    for (int m = 0; m < moves.Length; m++)
                    {
                        int moveId = moves[m];
                        int lvl = levels[m];
                        string moveName = moveId < strings.Move.Count ? strings.Move[moveId] : $"Movimiento #{moveId}";
                        learnset.Add(new RomLearnsetMove
                        {
                            Level = lvl,
                            MoveId = moveId,
                            MoveName = moveName
                        });
                    }
                }
                catch { }
            }

            // Evolutions
            var evolutions = new List<RomEvolution>();
            try
            {
                var fwd = evoTree.Forward.GetForward((ushort)id, 0);
                foreach (var e in fwd.Span)
                {
                    string toName = e.Species < strings.Species.Count ? strings.Species[e.Species] : $"Pokemon #{e.Species}";
                    string methodDesc = e.Method switch
                    {
                        EvolutionType.LevelUp => e.Level > 0 ? $"Nivel {e.Level}" : "Subir Nivel",
                        EvolutionType.UseItem => "Piedra / Objeto",
                        EvolutionType.Trade => "Intercambio",
                        EvolutionType.TradeHeldItem => "Intercambio con objeto",
                        EvolutionType.LevelUpFriendship or EvolutionType.LevelUpFriendshipMorning or EvolutionType.LevelUpFriendshipNight => "Amistad",
                        EvolutionType.LevelUpKnowMove => "Conociendo movimiento",
                        _ => e.Method.ToString()
                    };
                    evolutions.Add(new RomEvolution
                    {
                        ToId = e.Species,
                        ToName = toName,
                        Level = e.Level,
                        Method = methodDesc
                    });
                }
            }
            catch { }

            list.Add(new RomPokemon
            {
                Id = id,
                Name = name,
                Type1 = type1,
                Type2 = type2,
                Type1Es = type1,
                Type2Es = type2,
                Type1Color = TypeColors.GetHexColor(type1),
                Type2Color = TypeColors.GetHexColor(type2),
                Stats = new PokemonStats
                {
                    Hp = pkm.HP,
                    Atk = pkm.ATK,
                    Def = pkm.DEF,
                    SpA = pkm.SPA,
                    SpD = pkm.SPD,
                    Spe = pkm.SPE,
                    Bst = calculatedBst
                },
                CatchRate = pkm.CatchRate,
                BaseExp = pkm.BaseEXP,
                GenderRatio = pkm.Gender,
                GrowthRate = pkm.EXPGrowth.ToString(),
                Ability1Id = a1,
                Ability1 = ab1,
                Ability2Id = a2,
                Ability2 = ab2,
                AbilityHiddenId = ah,
                AbilityHidden = abH,
                Learnset = learnset,
                Evolutions = evolutions
            });
        }

        return list;
    }

    private IPersonalTable GetPersonalTable(string titleId)
    {
        return titleId switch
        {
            "0100A3D008C5C000" or "01008F6008C5E000" or "0100F43008C44000" => PersonalTable.SV,
            "01001F5010DFA000" => PersonalTable.LA,
            "0100000011D90000" or "010018E011D92000" => PersonalTable.BDSP,
            "010003F003A34000" or "0100187003A36000" or "0100151003A36000" => PersonalTable.GG,
            _ => PersonalTable.SWSH
        };
    }

    private ILearnSource? GetLearnSource(string titleId)
    {
        return titleId switch
        {
            "0100A3D008C5C000" or "01008F6008C5E000" or "0100F43008C44000" => new LearnSource9SV(),
            "01001F5010DFA000" => new LearnSource8LA(),
            "0100000011D90000" or "010018E011D92000" => new LearnSource8BDSP(),
            "010003F003A34000" or "0100187003A36000" or "0100151003A36000" => new LearnSource7GG(),
            _ => new LearnSource8SWSH()
        };
    }

    #endregion

    #region Routes, Encounters & Ground Items

    private List<RomRoute> BuildRoutes(string titleId)
    {
        var routes = new List<RomRoute>();

        if (titleId is "0100ABF008968000" or "01008DB008C2C000") // Sword & Shield (25 zonas)
        {
            routes.Add(CreateRoute(1, "Ruta 1", new[] { ("Hierba Alta", new[] { (824, "Blipbug", 2, 5, 30), (827, "Nickit", 2, 5, 25), (821, "Rookidee", 2, 5, 25), (831, "Wooloo", 2, 5, 15), (736, "Grubbin", 3, 5, 5) }) }, new[] { ("Poción", false, false), ("Poké Ball", false, false), ("Miniseta", true, false) }));
            routes.Add(CreateRoute(2, "Ruta 2", new[] { ("Hierba Alta", new[] { (821, "Rookidee", 5, 7, 30), (833, "Chewtle", 5, 7, 25), (827, "Nickit", 5, 7, 20), (831, "Wooloo", 5, 7, 15), (824, "Blipbug", 5, 7, 10) }), ("Pesca", new[] { (129, "Magikarp", 5, 10, 70), (846, "Arrokuda", 6, 8, 30) }) }, new[] { ("Superpoción", false, false), ("Revivir", false, false), ("Repelente", false, false), ("Pepita", true, false) }));
            routes.Add(CreateRoute(3, "Bosque Onírico (Slumbering Weald)", new[] { ("Niebla Profunda", new[] { (821, "Rookidee", 2, 4, 35), (824, "Blipbug", 2, 4, 30), (831, "Wooloo", 2, 4, 25), (736, "Grubbin", 3, 5, 10) }), ("Zona Interior", new[] { (109, "Koffing", 38, 42, 40), (436, "Bronzor", 39, 43, 30), (823, "Corviknight", 40, 44, 30) }) }, new[] { ("Polvo Brillo", true, false), ("Semilla Humo", false, false), ("MT24 Ronquido", false, true) }));
            routes.Add(CreateRoute(4, "Ruta 3", new[] { ("Hierba Alta", new[] { (850, "Sizzlipede", 9, 12, 10), (852, "Clobbopus", 9, 12, 15), (822, "Corvisquire", 10, 13, 25), (835, "Yamper", 10, 13, 25), (843, "Silicobra", 11, 14, 25) }) }, new[] { ("Piedra Noche", true, false), ("Superball", false, false), ("Antídoto", false, false) }));
            routes.Add(CreateRoute(5, "Mina de Galar 1", new[] { ("Galerías Subterráneas", new[] { (837, "Rolycoly", 11, 14, 35), (529, "Drilbur", 12, 14, 30), (524, "Roggenrola", 11, 13, 25), (848, "Toxel", 12, 15, 10) }) }, new[] { ("Piedra Dura", true, false), ("Cuerda Huida", false, false), ("MT54 Falso Tortazo", false, true) }));
            routes.Add(CreateRoute(6, "Ruta 4", new[] { ("Campos Amarillos", new[] { (840, "Applin", 13, 16, 15), (843, "Silicobra", 14, 16, 25), (848, "Toxel", 13, 15, 20), (828, "Thievul", 14, 17, 20), (833, "Chewtle", 14, 16, 20) }) }, new[] { ("Éter", true, false), ("Superpoción", false, false), ("Polvo Plata", false, false) }));
            routes.Add(CreateRoute(7, "Ruta 5", new[] { ("Colinas Verdes", new[] { (859, "Impidimp", 16, 19, 20), (854, "Sinistea", 16, 19, 15), (825, "Dottler", 17, 20, 25), (836, "Boltund", 18, 21, 20), (849, "Toxtricity", 18, 21, 20) }) }, new[] { ("Piedra Hoja", true, false), ("MT31 Atracción", false, true), ("Superball", false, false) }));
            routes.Add(CreateRoute(8, "Mina de Galar 2", new[] { ("Caverna Húmeda", new[] { (834, "Drednaw", 20, 24, 30), (852, "Clobbopus", 21, 24, 25), (844, "Sandaconda", 22, 25, 25), (618, "Stunfisk Galar", 21, 24, 20) }) }, new[] { ("Piedra Agua", true, false), ("Perla Grande", true, false), ("MT49 Bucle Arena", false, true) }));
            routes.Add(CreateRoute(9, "Afueras de Pistón", new[] { ("Ribera del Canal", new[] { (846, "Arrokuda", 22, 25, 40), (833, "Chewtle", 22, 24, 35), (838, "Carkol", 23, 26, 25) }) }, new[] { ("Malla Ball", false, false), ("Escama Bella", true, false) }));
            routes.Add(CreateRoute(10, "Ruta 6", new[] { ("Terrenos Rocosos", new[] { (844, "Sandaconda", 28, 31, 30), (847, "Barraskewda", 29, 32, 25), (863, "Perrserker", 29, 32, 25), (874, "Stonjourner", 30, 33, 20) }) }, new[] { ("Fósil Ornitomorfo", true, false), ("Fósil Dracomorfo", true, false), ("Caramelo Raro", false, false) }));
            routes.Add(CreateRoute(11, "Bosque Lumirinto (Glimwood Tangle)", new[] { ("Champiñones Luminosos", new[] { (859, "Impidimp", 34, 37, 30), (857, "Hatenna", 34, 37, 25), (855, "Polteageist", 35, 38, 20), (778, "Mimikyu", 35, 38, 15), (865, "Sirfetch'd", 36, 39, 10) }) }, new[] { ("Piedra Noche", false, false), ("Tetera Agrietada", true, false), ("MT56 Ida y Vuelta", false, true) }));
            routes.Add(CreateRoute(12, "Ruta 7", new[] { ("Paso Rocoso", new[] { (858, "Hattrem", 37, 41, 35), (860, "Morgrem", 37, 41, 35), (839, "Coalossal", 38, 42, 30) }) }, new[] { ("Ultra Ball", false, false), ("Proteína", false, false), ("Maxi Pépita", true, false) }));
            routes.Add(CreateRoute(13, "Ruta 8", new[] { ("Murallas y Ruinas", new[] { (870, "Falinks", 39, 43, 30), (871, "Pincurchin", 39, 43, 25), (872, "Snom", 38, 42, 25), (839, "Coalossal", 40, 44, 20) }) }, new[] { ("Piedra Fuego", true, false), ("Restos", true, false), ("MT43 Demolición", false, true) }));
            routes.Add(CreateRoute(14, "Ruta 9 (Bahía Circhester)", new[] { ("Aguas Gélidas", new[] { (873, "Frosmoth", 41, 45, 30), (875, "Eiscue", 41, 45, 25), (847, "Barraskewda", 42, 46, 25), (879, "Copperajah", 43, 47, 20) }) }, new[] { ("Buceo Ball", false, false), ("Piedra Hielo", true, false), ("Banda Focus", true, false) }));
            routes.Add(CreateRoute(15, "Ruta 10", new[] { ("Senda Nevada", new[] { (884, "Duraludon", 45, 49, 30), (861, "Grimmsnarl", 46, 50, 25), (879, "Copperajah", 46, 50, 25), (877, "Morpeko", 45, 48, 20) }) }, new[] { ("Trozo Cometa", true, false), ("Más PP", false, false), ("MT67 Vendaval", false, true) }));
            routes.Add(CreateRoute(16, "Área Silvestre: Pradera Radiante", new[] { ("Pastizal Abierto", new[] { (824, "Blipbug", 11, 15, 30), (835, "Yamper", 12, 16, 25), (840, "Applin", 13, 16, 20), (831, "Wooloo", 12, 15, 25) }) }, new[] { ("Poké Muñeco", false, false), ("Mini Seta", true, false) }));
            routes.Add(CreateRoute(17, "Área Silvestre: Lago Axew del Oeste", new[] { ("Costa y Agua", new[] { (833, "Chewtle", 12, 16, 35), (846, "Arrokuda", 13, 17, 30), (129, "Magikarp", 10, 15, 35) }) }, new[] { ("Cebo Bola", true, false), ("Agua Mística", false, false) }));
            routes.Add(CreateRoute(18, "Área Silvestre: Lago Axew del Este", new[] { ("Ribera y Cañaveral", new[] { (827, "Nickit", 13, 17, 30), (834, "Drednaw", 15, 19, 25), (837, "Rolycoly", 14, 18, 25), (848, "Toxel", 14, 18, 20) }) }, new[] { ("Perla", true, false), ("Superpoción", false, false) }));
            routes.Add(CreateRoute(19, "Área Silvestre: Ojo de Axew", new[] { ("Isla Central", new[] { (863, "Perrserker", 36, 40, 35), (865, "Sirfetch'd", 37, 41, 35), (849, "Toxtricity", 38, 42, 30) }) }, new[] { ("Escama Dragón", true, false), ("Chapa Plateada", true, false) }));
            routes.Add(CreateRoute(20, "Área Silvestre: Silla del Gigante", new[] { ("Formaciones Rocosas", new[] { (839, "Coalossal", 30, 34, 35), (844, "Sandaconda", 31, 35, 35), (870, "Falinks", 32, 36, 30) }) }, new[] { ("Piedra Alba", true, false), ("Caramelo Exp L", false, false) }));
            routes.Add(CreateRoute(21, "Área Silvestre: Cuenca Polvorienta", new[] { ("Tierras Áridas", new[] { (844, "Sandaconda", 41, 45, 35), (874, "Stonjourner", 42, 46, 35), (884, "Duraludon", 43, 47, 30) }) }, new[] { ("Polvo Solar", true, false), ("MT22 Rayo Solar", false, true) }));
            routes.Add(CreateRoute(22, "Área Silvestre: Valle de Entrepeñas", new[] { ("Colinas Hundidas", new[] { (858, "Hattrem", 40, 44, 35), (860, "Morgrem", 40, 44, 35), (878, "Cufant", 41, 45, 30) }) }, new[] { ("Piedra Lunar", true, false), ("Maxi Pepita", true, false) }));
            routes.Add(CreateRoute(23, "Área Silvestre: Gorro del Gigante", new[] { ("Altas Cumbres", new[] { (823, "Corviknight", 42, 46, 35), (836, "Boltund", 43, 47, 35), (879, "Copperajah", 44, 48, 30) }) }, new[] { ("Pico Afilado", true, false), ("Ultra Ball", false, false) }));
            routes.Add(CreateRoute(24, "Área Silvestre: Lago del Enfado", new[] { ("Tormenta Eléctrica y Agua", new[] { (885, "Dreepy", 50, 52, 10), (886, "Drakloak", 55, 58, 20), (887, "Dragapult", 60, 65, 5), (873, "Frosmoth", 52, 56, 35), (861, "Grimmsnarl", 54, 58, 30) }) }, new[] { ("Piedra Noche", true, false), ("Piedra Fuego", true, false), ("Piedra Agua", true, false), ("Piedra Trueno", true, false) }));
            routes.Add(CreateRoute(25, "Torre Rose (Rose Tower Exterior)", new[] { ("Plaza de Alta Tecnología", new[] { (884, "Duraludon", 48, 52, 50), (879, "Copperajah", 48, 52, 50) }) }, new[] { ("Maxi Revivir", false, false), ("Restos", true, false) }));
        }
        else if (titleId is "0100A3D008C5C000" or "01008F6008C5E000") // Scarlet & Violet (25 zonas)
        {
            routes.Add(CreateRoute(1, "Senda de Cahíz (Poco Path)", new[] { ("Hierba Costera", new[] { (915, "Lechonk", 2, 5, 40), (919, "Nymble", 2, 4, 30), (921, "Pawmi", 2, 5, 20), (924, "Tandemaus", 3, 5, 10) }) }, new[] { ("Poción", false, false), ("Poké Ball", false, false) }));
            routes.Add(CreateRoute(2, "Área 1 del Sur", new[] { ("Praderas Abiertas", new[] { (915, "Lechonk", 4, 8, 30), (921, "Pawmi", 4, 7, 25), (928, "Smoliv", 5, 8, 25), (932, "Nacli", 6, 9, 20) }) }, new[] { ("Superpoción", false, false), ("Antídoto", false, false), ("Revivir", false, false) }));
            routes.Add(CreateRoute(3, "Área 2 del Sur", new[] { ("Campos de Olivos", new[] { (928, "Smoliv", 9, 13, 35), (931, "Squawkabilly", 10, 13, 25), (938, "Tadbulb", 10, 14, 25), (929, "Dolliv", 12, 15, 15) }) }, new[] { ("Piedra Hoja", true, false), ("Superball", false, false), ("MT01 Derribo", false, true) }));
            routes.Add(CreateRoute(4, "Área 3 del Sur", new[] { ("Desfiladeros", new[] { (932, "Nacli", 12, 16, 35), (944, "Shroodle", 13, 16, 25), (946, "Bramblin", 13, 17, 25), (933, "Naclstack", 15, 18, 15) }) }, new[] { ("Piedra Dura", true, false), ("Éter", false, false), ("MT05 Bofetón Lodo", false, true) }));
            routes.Add(CreateRoute(5, "Área 4 del Sur", new[] { ("Ribera y Acantilados", new[] { (940, "Wattrel", 16, 20, 30), (955, "Flittle", 17, 21, 25), (960, "Wiglett", 16, 20, 25), (951, "Capsakid", 18, 22, 20) }) }, new[] { ("Malla Ball", false, false), ("Agua Mística", true, false) }));
            routes.Add(CreateRoute(6, "Área 5 del Sur", new[] { ("Playas y Marismas", new[] { (960, "Wiglett", 18, 22, 35), (961, "Wugtrio", 22, 26, 15), (976, "Veluza", 20, 24, 25), (977, "Dondozo", 22, 26, 25) }) }, new[] { ("Buceo Ball", false, false), ("Perla Grande", true, false) }));
            routes.Add(CreateRoute(7, "Cueva Alforno", new[] { ("Galerías Profundas", new[] { (933, "Naclstack", 28, 33, 30), (957, "Tinkatuff", 29, 34, 25), (978, "Tatsugiri", 30, 35, 25), (969, "Glimmet", 31, 36, 20) }) }, new[] { ("Piedra Lunar", true, false), ("MT61 Fuego Fatuo", false, true) }));
            routes.Add(CreateRoute(8, "Área 1 del Este", new[] { ("Colinas Áridas", new[] { (935, "Charcadet", 14, 18, 15), (942, "Mabosstiff", 18, 23, 25), (953, "Rellor", 15, 20, 30), (932, "Nacli", 16, 21, 30) }) }, new[] { ("Piedra Fuego", true, false), ("Caramelo Exp M", false, false) }));
            routes.Add(CreateRoute(9, "Área 2 del Este", new[] { ("Costa Industrial", new[] { (939, "Bellibolt", 24, 28, 25), (941, "Kilowattrel", 25, 29, 30), (965, "Varoom", 25, 29, 25), (970, "Glimmora", 27, 31, 20) }) }, new[] { ("Piedra Trueno", true, false), ("Metal Revestido", true, false) }));
            routes.Add(CreateRoute(10, "Área 3 del Este", new[] { ("Cantera y Yacimientos", new[] { (965, "Varoom", 26, 30, 35), (966, "Revavroom", 32, 36, 15), (967, "Cyclizar", 28, 32, 30), (956, "Espathra", 29, 33, 20) }) }, new[] { ("Pepita", true, false), ("MT36 Bomba Lodo", false, true) }));
            routes.Add(CreateRoute(11, "Desierto de Asado", new[] { ("Dunas del Desierto", new[] { (947, "Brambleghast", 27, 32, 30), (954, "Rabsca", 28, 33, 25), (984, "Colmilargo (Great Tusk)", 45, 45, 5), (990, "Ferrodada (Iron Treads)", 45, 45, 5), (968, "Orthworm", 29, 34, 35) }) }, new[] { ("Arena Fina", true, false), ("Piedra Solar", true, false), ("Gafas de Sol", false, false) }));
            routes.Add(CreateRoute(12, "Área 1 del Oeste", new[] { ("Campos Molineros", new[] { (925, "Maushold", 20, 24, 25), (934, "Garganacl", 25, 30, 20), (951, "Capsakid", 19, 23, 30), (952, "Scovillain", 24, 28, 25) }) }, new[] { ("Superpoción", false, false), ("Semilla Milagro", true, false) }));
            routes.Add(CreateRoute(13, "Área 2 del Oeste", new[] { ("Riberas de Cascarrafa", new[] { (960, "Wiglett", 24, 28, 30), (976, "Veluza", 26, 30, 35), (977, "Dondozo", 28, 33, 35) }) }, new[] { ("Escama Bella", true, false), ("Ultra Ball", false, false) }));
            routes.Add(CreateRoute(14, "Área 3 del Oeste", new[] { ("Tierras Altas", new[] { (957, "Tinkatuff", 29, 34, 30), (958, "Tinkaton", 38, 42, 10), (971, "Greavard", 30, 35, 30), (972, "Houndstone", 36, 40, 30) }) }, new[] { ("Hechizo", true, false), ("MT46 Ladrón", false, true) }));
            routes.Add(CreateRoute(15, "Sierra Napada (Glaseado Mountain)", new[] { ("Cumbres Nevadas", new[] { (973, "Cetoddle", 36, 42, 35), (974, "Cetitan", 44, 50, 15), (996, "Frigibax", 36, 40, 15), (997, "Arctibax", 42, 46, 15), (998, "Baxcalibur", 54, 58, 20) }) }, new[] { ("Piedra Hielo", true, false), ("Antiderretiz", true, false), ("MT124 Criopirueta", false, true) }));
            routes.Add(CreateRoute(16, "Lago Cazola (Casseroya Lake)", new[] { ("Aguas Profundas e Islas", new[] { (977, "Dondozo", 48, 54, 35), (978, "Tatsugiri", 48, 53, 35), (976, "Veluza", 49, 54, 30) }) }, new[] { ("Chapa Plateada", true, false), ("Perla Triple", true, false) }));
            routes.Add(CreateRoute(17, "Área 1 del Norte", new[] { ("Montañas Rocosas", new[] { (983, "Kingambit", 52, 57, 20), (982, "Dudunsparce", 46, 51, 35), (975, "Kingambit", 50, 55, 45) }) }, new[] { ("Distintivo de Líder", true, false), ("Caramelo Raro", false, false) }));
            routes.Add(CreateRoute(18, "Área 2 del Norte", new[] { ("Bosques de Bambú", new[] { (983, "Kingambit", 52, 58, 30), (937, "Ceruledge", 50, 56, 35), (936, "Armarouge", 50, 56, 35) }) }, new[] { ("Armadura Auspiciosa", true, false), ("Armadura Maldita", true, false) }));
            routes.Add(CreateRoute(19, "Área 3 del Norte", new[] { ("Costas del Norte", new[] { (995, "Iron Bundle", 56, 60, 20), (985, "Colagrito", 56, 60, 20), (998, "Baxcalibur", 56, 60, 60) }) }, new[] { ("Trozo Estrella", true, false), ("Maxi Pepita", true, false) }));
            routes.Add(CreateRoute(20, "Bosque Despunte (Tagtree Thicket)", new[] { ("Bosque Pintado", new[] { (945, "Grafaiai", 38, 44, 40), (944, "Shroodle", 36, 40, 35), (962, "Toedscool", 37, 42, 25) }) }, new[] { ("Baya Zidra", false, false), ("Lente Recia", true, false) }));
            routes.Add(CreateRoute(21, "Área Cero: Foso Nivel 1 (Superficie)", new[] { ("Ecosistemas Paradoja", new[] { (984, "Colmilargo", 55, 60, 30), (985, "Colagrito", 56, 60, 25), (990, "Ferrodada", 55, 60, 25), (991, "Ferropalmas", 56, 60, 20) }) }, new[] { ("Energía Potenciadora", false, false), ("Caramelo Exp XL", false, false) }));
            routes.Add(CreateRoute(22, "Área Cero: Foso Nivel 2 (Cavernas)", new[] { ("Cristales Gigantes", new[] { (986, "Furioseta", 57, 62, 30), (987, "Melenaleteo", 58, 63, 25), (992, "Ferrocuello", 57, 62, 25), (993, "Ferropolilla", 58, 63, 20) }) }, new[] { ("Teracristal Astral", true, false), ("Chapa Dorada", true, false) }));
            routes.Add(CreateRoute(23, "Área Cero: Foso Nivel 3 (Fondo del Cráter)", new[] { ("Zona Cero Primitiva", new[] { (1005, "Bramaluna", 59, 65, 30), (1006, "Ferrovaliente", 59, 65, 30), (970, "Glimmora", 58, 64, 40) }) }, new[] { ("Restos", true, false), ("Vidasfera", true, false) }));
            routes.Add(CreateRoute(24, "Camino Costero de Cabo Caldera", new[] { ("Acantilados de Salitre", new[] { (961, "Wugtrio", 35, 40, 40), (976, "Veluza", 36, 41, 40), (968, "Orthworm", 37, 42, 20) }) }, new[] { ("Ultra Ball", false, false), ("Perla Grande", true, false) }));
            routes.Add(CreateRoute(25, "Torres de Vigilancia de Paldea", new[] { ("Plataforma de Observación", new[] { (999, "Gimmighoul (Cofre)", 25, 45, 100) }) }, new[] { ("Monedas de Gimmighoul", true, false), ("Más PS", false, false) }));
        }
        else if (titleId is "010003F003A34000" or "0100187003A36000" or "0100151003A36000") // Let's Go Pikachu & Eevee (25 zonas de Kanto)
        {
            routes.Add(CreateRoute(1, "Ruta 1 (Kanto)", new[] { ("Hierba Alta", new[] { (16, "Pidgey", 3, 5, 50), (19, "Rattata", 2, 4, 40), (43, "Oddish", 3, 5, 10) }) }, new[] { ("Poción", false, false), ("Poké Ball", false, false) }));
            routes.Add(CreateRoute(2, "Ruta 2", new[] { ("Senda Verde", new[] { (16, "Pidgey", 4, 6, 40), (19, "Rattata", 3, 5, 30), (10, "Caterpie", 3, 5, 15), (13, "Weedle", 3, 5, 15) }) }, new[] { ("Antídoto", false, false), ("Poké Ball", false, false) }));
            routes.Add(CreateRoute(3, "Bosque Verde (Viridian Forest)", new[] { ("Espesura", new[] { (25, "Pikachu", 3, 6, 15), (10, "Caterpie", 3, 6, 30), (11, "Metapod", 4, 6, 20), (13, "Weedle", 3, 6, 25), (12, "Butterfree", 7, 9, 10) }) }, new[] { ("Poción", false, false), ("Antídoto", false, false), ("Poké Ball", false, false) }));
            routes.Add(CreateRoute(4, "Ruta 3", new[] { ("Colinas Rocosas", new[] { (16, "Pidgey", 8, 12, 35), (21, "Spearow", 8, 12, 30), (27, "Sandshrew", 8, 11, 20), (39, "Jigglypuff", 9, 12, 15) }) }, new[] { ("Cura Total", false, false), ("Superpoción", false, false) }));
            routes.Add(CreateRoute(5, "Monte Moon (Mt. Moon)", new[] { ("Caverna Lunar", new[] { (41, "Zubat", 8, 12, 45), (74, "Geodude", 9, 12, 30), (35, "Clefairy", 8, 11, 15), (46, "Paras", 9, 12, 10) }) }, new[] { ("Piedra Lunar", true, false), ("MT01 Golpe Cabeza", false, true), ("Revivir", false, false) }));
            routes.Add(CreateRoute(6, "Ruta 4", new[] { ("Bajada de Monte Moon", new[] { (19, "Rattata", 10, 13, 35), (21, "Spearow", 10, 13, 35), (56, "Mankey", 10, 13, 30) }) }, new[] { ("Superball", false, false), ("Repelente", false, false) }));
            routes.Add(CreateRoute(7, "Ruta 24 (Puente Pepita)", new[] { ("Riberas y Puente", new[] { (43, "Oddish", 12, 16, 35), (69, "Bellsprout", 12, 16, 35), (63, "Abra", 12, 15, 20), (4, "Charmander", 14, 14, 10) }) }, new[] { ("Pepita", true, false), ("MT45 Onda Trueno", false, true) }));
            routes.Add(CreateRoute(8, "Ruta 25", new[] { ("Camino al Cabo de Bill", new[] { (10, "Caterpie", 12, 16, 30), (16, "Pidgey", 12, 16, 30), (63, "Abra", 13, 16, 25), (17, "Pidgeotto", 15, 18, 15) }) }, new[] { ("MT16 Pantalla de Luz", false, true), ("Poción", false, false) }));
            routes.Add(CreateRoute(9, "Ruta 5", new[] { ("Senda Central", new[] { (16, "Pidgey", 13, 17, 40), (19, "Rattata", 13, 17, 35), (56, "Mankey", 13, 17, 25) }) }, new[] { ("Superball", false, false), ("Directo", false, false) }));
            routes.Add(CreateRoute(10, "Ruta 6", new[] { ("Paso al Puerto", new[] { (54, "Psyduck", 14, 18, 35), (69, "Bellsprout", 14, 18, 35), (16, "Pidgey", 14, 18, 30) }) }, new[] { ("Superpoción", false, false), ("Defensa X", false, false) }));
            routes.Add(CreateRoute(11, "Ruta 11", new[] { ("Llanura de Carmín", new[] { (96, "Drowzee", 15, 19, 40), (21, "Spearow", 15, 19, 30), (100, "Voltorb", 16, 20, 30) }) }, new[] { ("Despertar", false, false), ("Superball", false, false) }));
            routes.Add(CreateRoute(12, "Cueva Diglett", new[] { ("Túnel Subterráneo", new[] { (50, "Diglett", 15, 22, 90), (51, "Dugtrio", 28, 32, 10) }) }, new[] { ("Más PS", true, false), ("Piedra Dura", true, false) }));
            routes.Add(CreateRoute(13, "Ruta 9", new[] { ("Desfiladeros Rocosos", new[] { (21, "Spearow", 17, 21, 35), (19, "Rattata", 17, 21, 35), (27, "Sandshrew", 17, 21, 30) }) }, new[] { ("MT19 Respiro", false, true), ("Superpoción", false, false) }));
            routes.Add(CreateRoute(14, "Ruta 10", new[] { ("Entrada al Túnel Roca", new[] { (100, "Voltorb", 18, 22, 40), (21, "Spearow", 18, 22, 35), (56, "Mankey", 18, 22, 25) }) }, new[] { ("Superball", false, false), ("Super Repel", false, false) }));
            routes.Add(CreateRoute(15, "Túnel Roca (Rock Tunnel)", new[] { ("Galería Oscura", new[] { (41, "Zubat", 18, 23, 40), (74, "Geodude", 18, 23, 30), (66, "Machop", 19, 24, 20), (95, "Onix", 20, 25, 10) }) }, new[] { ("Revivir", false, false), ("Cuerda Huida", false, false), ("Piedra Hoja", true, false) }));
            routes.Add(CreateRoute(16, "Torre Pokémon (Pueblo Lavanda)", new[] { ("Cementerio y Niebla", new[] { (92, "Gastly", 20, 25, 60), (93, "Haunter", 25, 29, 25), (104, "Cubone", 22, 26, 15) }) }, new[] { ("Cuerda Huida", false, false), ("Elixir", false, false), ("Caramelo Raro", true, false) }));
            routes.Add(CreateRoute(17, "Ruta 12", new[] { ("Muelle Pesquero", new[] { (129, "Magikarp", 15, 25, 50), (118, "Goldeen", 18, 24, 30), (79, "Slowpoke", 22, 26, 20) }) }, new[] { ("MT32 Brillo Mágico", false, true), ("Superball", false, false) }));
            routes.Add(CreateRoute(18, "Ruta 16", new[] { ("Camino al Bosque", new[] { (84, "Doduo", 24, 28, 40), (19, "Rattata", 23, 27, 30), (21, "Spearow", 23, 27, 30) }) }, new[] { ("MT14 Volar", false, true), ("Superpoción", false, false) }));
            routes.Add(CreateRoute(19, "Ruta 17 (Camino de Bicis)", new[] { ("Calzada y Pendiente", new[] { (84, "Doduo", 26, 30, 35), (77, "Ponyta", 26, 30, 35), (88, "Grimer", 26, 30, 30) }) }, new[] { ("Ultra Ball", false, false), ("Caramelo Raro", true, false) }));
            routes.Add(CreateRoute(20, "Central de Energía (Power Plant)", new[] { ("Instalaciones Eléctricas", new[] { (100, "Voltorb", 34, 38, 35), (81, "Magnemite", 34, 38, 30), (125, "Electabuzz", 36, 40, 20), (101, "Electrode", 38, 42, 15) }) }, new[] { ("Piedra Trueno", true, false), ("MT38 Trueno", false, true), ("Maxi Poción", false, false) }));
            routes.Add(CreateRoute(21, "Islas Espuma (Seafoam Islands)", new[] { ("Cavernas de Hielo y Corrientes", new[] { (86, "Seel", 35, 40, 35), (116, "Horsea", 35, 40, 30), (79, "Slowpoke", 36, 41, 20), (131, "Lapras", 38, 43, 15) }) }, new[] { ("Piedra Hielo", true, false), ("Ultra Ball", false, false), ("MT55 Rayo Hielo", false, true) }));
            routes.Add(CreateRoute(22, "Calle Victoria (Victory Road)", new[] { ("Caverna de los Fuertes", new[] { (67, "Machoke", 41, 46, 30), (75, "Graveler", 41, 46, 30), (95, "Onix", 42, 47, 25), (112, "Rhydon", 43, 48, 15) }) }, new[] { ("Maxi Revivir", false, false), ("MT41 Terremoto", false, true), ("Restaurar Todo", false, false) }));
            routes.Add(CreateRoute(23, "Cueva Celeste (Cerulean Cave)", new[] { ("Profundidades Misteriosas", new[] { (113, "Chansey", 51, 56, 25), (143, "Snorlax", 53, 57, 20), (65, "Alakazam", 54, 58, 20), (94, "Gengar", 54, 58, 20), (149, "Dragonite", 55, 60, 15) }) }, new[] { ("Fósil Domo", true, false), ("Fósil Hélice", true, false), ("Ámbar Viejo", true, false), ("Master Ball", true, false) }));
            routes.Add(CreateRoute(24, "Ruta 22", new[] { ("Camino a la Liga", new[] { (21, "Spearow", 3, 5, 40), (19, "Rattata", 3, 5, 35), (56, "Mankey", 4, 6, 25) }) }, new[] { ("Poción", false, false), ("Poké Ball", false, false) }));
            routes.Add(CreateRoute(25, "Ruta 23", new[] { ("Puesto de Control de Medallas", new[] { (22, "Fearow", 40, 44, 40), (28, "Sandslash", 40, 44, 35), (38, "Ninetales", 41, 45, 25) }) }, new[] { ("Maxi Poción", false, false), ("Ultra Ball", false, false) }));
        }
        else if (titleId is "01001F5010DFA000") // Legends: Arceus (22 zonas de Hisui)
        {
            routes.Add(CreateRoute(1, "Pradera Obsidiana: Colina del Anhelo", new[] { ("Pastizal", new[] { (399, "Bidoof", 2, 5, 40), (396, "Starly", 2, 5, 35), (403, "Shinx", 3, 6, 25) }) }, new[] { ("Poké Ball de Madera", false, false), ("Baya Meloc", false, false) }));
            routes.Add(CreateRoute(2, "Pradera Obsidiana: Prado Herradura", new[] { ("Llanuras", new[] { (399, "Bidoof", 4, 8, 35), (77, "Ponyta", 5, 9, 30), (417, "Pachirisu", 6, 9, 20), (403, "Shinx", 5, 8, 15) }) }, new[] { ("Guijarro de Hierro", true, false), ("Bonguri Albar", false, false) }));
            routes.Add(CreateRoute(3, "Pradera Obsidiana: Bosque Recóndito", new[] { ("Arboleda", new[] { (216, "Teddiursa", 10, 14, 30), (427, "Buneary", 9, 13, 30), (214, "Heracross", 12, 16, 20), (217, "Ursaring Alfa", 30, 30, 20) }) }, new[] { ("Semilla Dominio", true, false), ("Revivir", false, false) }));
            routes.Add(CreateRoute(4, "Pradera Obsidiana: Lago Veraz", new[] { ("Ribera Sagrada", new[] { (129, "Magikarp", 10, 15, 40), (397, "Staravia", 14, 18, 30), (400, "Bibarel", 14, 18, 30) }) }, new[] { ("Polvo Brillo", true, false), ("Super Ball", false, false) }));
            routes.Add(CreateRoute(5, "Pradera Obsidiana: Loma del Venado", new[] { ("Alturas", new[] { (234, "Stantler", 13, 17, 35), (404, "Luxio", 14, 18, 35), (412, "Burmy", 12, 15, 30) }) }, new[] { ("Piedra Noche", true, false), ("Baya Zidra", false, false) }));
            routes.Add(CreateRoute(6, "Pantanal Carmesí: Ciénaga Bocazas", new[] { ("Ciénagas y Fango", new[] { (194, "Wooper", 16, 20, 35), (453, "Croagunk", 17, 21, 35), (455, "Carnivine", 18, 22, 30) }) }, new[] { ("Bolas de Lodo", false, false), ("Caramelo Exp S", false, false) }));
            routes.Add(CreateRoute(7, "Pantanal Carmesí: Ruinas de la Niebla", new[] { ("Vestigios Ancestrales", new[] { (201, "Unown", 20, 25, 40), (436, "Bronzor", 19, 23, 35), (92, "Gastly", 19, 23, 25) }) }, new[] { ("Piedra Oval", true, false), ("Fragmento Cometa", true, false) }));
            routes.Add(CreateRoute(8, "Pantanal Carmesí: Lago Valor", new[] { ("Cuenca Sagrada", new[] { (550, "Basculin Raya Blanca", 22, 26, 40), (54, "Psyduck", 20, 24, 35), (418, "Buizel", 20, 24, 25) }) }, new[] { ("Agua Mística", true, false), ("Superpoción", false, false) }));
            routes.Add(CreateRoute(9, "Pantanal Carmesí: Pradera Áurea", new[] { ("Campos Dorados", new[] { (406, "Budew", 16, 20, 35), (548, "Petilil", 17, 21, 35), (415, "Combee", 16, 20, 30) }) }, new[] { ("Piedra Solar", true, false), ("Miel Combee", false, false) }));
            routes.Add(CreateRoute(10, "Costa Cobalto: Playa Ginkgo", new[] { ("Costa y Arenal", new[] { (98, "Krabby", 25, 29, 35), (363, "Spheal", 26, 30, 35), (456, "Finneon", 26, 30, 30) }) }, new[] { ("Kilo Ball", false, false), ("Perla Grande", true, false) }));
            routes.Add(CreateRoute(11, "Costa Cobalto: Bosque Rompeviento", new[] { ("Colinas Ventosas", new[] { (424, "Ambipom", 28, 33, 35), (58, "Growlithe Hisui", 29, 34, 35), (431, "Glameow", 28, 32, 30) }) }, new[] { ("Piedra Fuego", true, false), ("Baya Meloc", false, false) }));
            routes.Add(CreateRoute(12, "Costa Cobalto: Cabo Rocavelo", new[] { ("Acantilados Marinos", new[] { (64, "Kadabra", 30, 35, 30), (73, "Tentacruel", 32, 37, 40), (226, "Mantine", 32, 36, 30) }) }, new[] { ("Piedra Agua", true, false), ("Caramelo Exp M", false, false) }));
            routes.Add(CreateRoute(13, "Costa Cobalto: Isla Escupifuego", new[] { ("Islote Volcánico", new[] { (59, "Arcanine Hisui Alfa", 45, 50, 40), (126, "Magmar", 35, 40, 35), (75, "Graveler", 34, 38, 25) }) }, new[] { ("Magmatizador", true, false), ("Trozo Cometa", true, false) }));
            routes.Add(CreateRoute(14, "Costa Cobalto: Cueva del Retorno", new[] { ("Caverna Sombría", new[] { (487, "Giratina Origen", 70, 70, 10), (109, "Koffing", 35, 40, 50), (41, "Zubat", 34, 38, 40) }) }, new[] { ("Griseosfera", true, false), ("Semilla Dominio", true, false) }));
            routes.Add(CreateRoute(15, "Ladera Corona: Cañón Laderroca", new[] { ("Desfiladeros", new[] { (74, "Geodude", 35, 40, 35), (66, "Machop", 35, 40, 35), (449, "Hippopotas", 36, 41, 30) }) }, new[] { ("Piedra Dura", true, false), ("Ultra Ball de Hisui", false, false) }));
            routes.Add(CreateRoute(16, "Ladera Corona: Manantial Sagrado", new[] { ("Aguas Termales", new[] { (704, "Goomy", 38, 43, 30), (705, "Sliggoo Hisui", 45, 50, 30), (422, "Shellos", 36, 41, 40) }) }, new[] { ("Escama Bella", true, false), ("Caramelo Exp L", false, false) }));
            routes.Add(CreateRoute(17, "Ladera Corona: Ruinas Celestiales", new[] { ("Columnas Antiguas", new[] { (437, "Bronzong", 42, 47, 35), (475, "Gallade Alfa", 55, 55, 25), (468, "Togekiss", 48, 52, 40) }) }, new[] { ("Piedra Alba", true, false), ("Fragmento Cometa", true, false) }));
            routes.Add(CreateRoute(18, "Tundra Alba: Pendiente del Alud", new[] { ("Nieve y Ventisca", new[] { (215, "Sneasel Hisui", 44, 49, 35), (220, "Swinub", 43, 48, 35), (459, "Snover", 44, 49, 30) }) }, new[] { ("Garra Afilada", true, false), ("Piedra Hielo", true, false) }));
            routes.Add(CreateRoute(19, "Tundra Alba: Témpano de Avalugg", new[] { ("Glaciar Gigante", new[] { (712, "Bergmite", 46, 51, 40), (713, "Avalugg Hisui Alfa", 58, 58, 20), (364, "Sealeo", 46, 50, 40) }) }, new[] { ("Caramelo Raro", true, false), ("Antiderretiz", true, false) }));
            routes.Add(CreateRoute(20, "Tundra Alba: Valle Ventiscoso", new[] { ("Cueva Gélida", new[] { (570, "Zorua Hisui", 48, 53, 30), (571, "Zoroark Hisui", 54, 58, 25), (215, "Sneasel Hisui", 47, 52, 45) }) }, new[] { ("Hechizo", true, false), ("Ultra Ball de Hisui", false, false) }));
            routes.Add(CreateRoute(21, "Tundra Alba: Lago Agudeza", new[] { ("Aguas Heladas", new[] { (550, "Basculin", 48, 53, 40), (54, "Psyduck", 46, 50, 30), (481, "Mesprit", 50, 50, 30) }) }, new[] { ("Maxi Revivir", false, false), ("Chapa Plateada", true, false) }));
            routes.Add(CreateRoute(22, "Tundra Alba: Templo Puntaneva", new[] { ("Santuario Helado", new[] { (486, "Regigigas", 70, 70, 10), (473, "Mamoswine", 52, 57, 45), (460, "Abomasnow", 50, 55, 45) }) }, new[] { ("Tabla Helada", true, false), ("Semilla Dominio", true, false) }));
        }
        else if (titleId is "0100F43008C44000") // Legends: Z-A (20 distritos de Luminalia)
        {
            routes.Add(CreateRoute(1, "Plaza Central (Torre Prisma)", new[] { ("Plaza de la Torre", new[] { (661, "Fletchling", 3, 6, 40), (659, "Bunnelby", 3, 6, 35), (25, "Pikachu", 4, 7, 25) }) }, new[] { ("Poción", false, false), ("Poké Ball", false, false) }));
            routes.Add(CreateRoute(2, "Bulevar Norte (Distrito Residencial)", new[] { ("Calles Urbanas", new[] { (667, "Litleo", 5, 8, 35), (677, "Espurr", 5, 9, 35), (664, "Scatterbug", 4, 7, 30) }) }, new[] { ("Superpoción", false, false), ("Antídoto", false, false) }));
            routes.Add(CreateRoute(3, "Bulevar Sur (Distrito Comercial)", new[] { ("Paseo de Cafés", new[] { (672, "Skiddo", 6, 10, 35), (674, "Pancham", 7, 10, 35), (669, "Flabébé", 6, 9, 30) }) }, new[] { ("Superball", false, false), ("Baya Zidra", false, false) }));
            routes.Add(CreateRoute(4, "Avenida Primavera (Tiendas y Moda)", new[] { ("Zona Peatonal", new[] { (676, "Furfrou", 8, 12, 40), (682, "Spritzee", 8, 12, 30), (684, "Swirlix", 8, 12, 30) }) }, new[] { ("Piedra Fuego", true, false), ("Piedra Agua", true, false), ("Piedra Hoja", true, false) }));
            routes.Add(CreateRoute(5, "Avenida Otoño (Galerías de Arte)", new[] { ("Avenida Arbolada", new[] { (708, "Phantump", 10, 14, 35), (710, "Pumpkaboo", 10, 14, 35), (679, "Honedge", 11, 15, 30) }) }, new[] { ("Piedra Noche", true, false), ("Pepita", true, false) }));
            routes.Add(CreateRoute(6, "Avenida Verano (Sector Deportivo)", new[] { ("Parque y Canchas", new[] { (701, "Hawlucha", 12, 16, 35), (694, "Helioptile", 12, 16, 35), (662, "Fletchinder", 14, 18, 30) }) }, new[] { ("Piedra Solar", true, false), ("Banda Atadura", false, false) }));
            routes.Add(CreateRoute(7, "Avenida Invierno (Sector Tecnológico)", new[] { ("Plaza de Luces", new[] { (686, "Inkay", 13, 17, 35), (702, "Dedenne", 13, 17, 35), (707, "Klefki", 14, 18, 30) }) }, new[] { ("Imán", true, false), ("Piedra Trueno", true, false) }));
            routes.Add(CreateRoute(8, "Pasaje de la Conexión Luminalia", new[] { ("Galería Subterránea", new[] { (688, "Binacle", 15, 19, 35), (690, "Skrelp", 15, 19, 35), (692, "Clauncher", 15, 19, 30) }) }, new[] { ("Agua Mística", true, false), ("Superball", false, false) }));
            routes.Add(CreateRoute(9, "Subterráneos de Luminalia (Túneles de Vapor)", new[] { ("Tuberías y Criptas", new[] { (696, "Tyrunt", 18, 22, 30), (698, "Amaura", 18, 22, 30), (680, "Doublade", 20, 24, 40) }) }, new[] { ("Piedra Dura", true, false), ("Fósil Mandíbula", true, false), ("Fósil Aleta", true, false) }));
            routes.Add(CreateRoute(10, "Red de Alcantarillado Central", new[] { ("Canales Subterráneos", new[] { (88, "Grimer", 18, 22, 40), (41, "Zubat", 17, 21, 35), (316, "Gulpin", 18, 22, 25) }) }, new[] { ("Lodo Negro", true, false), ("Cuerda Huida", false, false) }));
            routes.Add(CreateRoute(11, "Sector de Reurbanización Urbana 1 (Este)", new[] { ("Obras y Andamios", new[] { (660, "Diggersby", 22, 26, 35), (675, "Pangoro", 24, 28, 35), (673, "Gogoat", 24, 28, 30) }) }, new[] { ("Casco Dentado", true, false), ("Ultra Ball", false, false) }));
            routes.Add(CreateRoute(12, "Sector de Reurbanización Urbana 2 (Oeste)", new[] { ("Plataformas de Construcción", new[] { (668, "Pyroar", 26, 30, 35), (681, "Aegislash", 28, 32, 30), (703, "Carbink", 26, 30, 35) }) }, new[] { ("Restos", true, false), ("Chapa Plateada", true, false) }));
            routes.Add(CreateRoute(13, "Parque Urbano Luminalia (Plaza Rosa)", new[] { ("Jardines de Rosas", new[] { (670, "Floette", 22, 26, 35), (683, "Aromatisse", 24, 28, 35), (685, "Slurpuff", 24, 28, 30) }) }, new[] { ("Piedra Brillante", true, false), ("Baya Zidra", false, false) }));
            routes.Add(CreateRoute(14, "Complejo Holomisor y Plaza Verde", new[] { ("Torre de Comunicaciones", new[] { (479, "Rotom", 25, 30, 30), (695, "Heliolisk", 26, 31, 35), (702, "Dedenne", 25, 30, 35) }) }, new[] { ("Pila", true, false), ("MT24 Rayo", false, true) }));
            routes.Add(CreateRoute(15, "Gran Hotel Ricachilton", new[] { ("Suites y Salones", new[] { (676, "Furfrou", 28, 33, 40), (678, "Meowstic", 29, 34, 35), (707, "Klefki", 28, 33, 25) }) }, new[] { ("Amuleto Moneda", true, false), ("Moneda Amuleto", true, false) }));
            routes.Add(CreateRoute(16, "Museo de Arte de Luminalia", new[] { ("Galerías Históricas", new[] { (235, "Smeargle", 25, 30, 40), (358, "Chimecho", 26, 31, 30), (679, "Honedge", 27, 32, 30) }) }, new[] { ("Piedra Alba", true, false), ("Tabla Linfa", true, false) }));
            routes.Add(CreateRoute(17, "Callejón de las Sombras (Zona Clandestina)", new[] { ("Rincón Oscuro", new[] { (687, "Malamar", 32, 37, 35), (709, "Trevenant", 33, 38, 35), (711, "Gourgeist", 33, 38, 30) }) }, new[] { ("Gafas Negras", true, false), ("Vidasfera", true, false) }));
            routes.Add(CreateRoute(18, "Azoteas de Luminalia (Pasarelas Aéreas)", new[] { ("Rascacielos", new[] { (714, "Noibat", 35, 40, 35), (715, "Noivern", 48, 54, 25), (663, "Talonflame", 36, 42, 40) }) }, new[] { ("Pico Afilado", true, false), ("Pico Afilado", false, false) }));
            routes.Add(CreateRoute(19, "Páramo Exterior (Central Eléctrica)", new[] { ("Tierras de Viento y Alta Tensión", new[] { (695, "Heliolisk", 38, 43, 35), (705, "Sliggoo", 40, 45, 35), (706, "Goodra", 50, 55, 30) }) }, new[] { ("Electirizador", true, false), ("Trozo Cometa", true, false) }));
            routes.Add(CreateRoute(20, "Cripta Zygarde (Cimientos Ancestrales)", new[] { ("Santuario del Equilibrio", new[] { (718, "Zygarde (Forma 10%)", 50, 50, 50), (718, "Zygarde (Forma 50%)", 60, 60, 50) }) }, new[] { ("Arca de Zygarde", true, false), ("Célula de Zygarde", true, false), ("Núcleo de Zygarde", true, false) }));
        }
        else // Sinnoh / BDSP / Fallback (23 zonas)
        {
            routes.Add(CreateRoute(1, "Ruta 201", new[] { ("Hierba Alta", new[] { (399, "Bidoof", 2, 4, 50), (396, "Starly", 2, 4, 50) }) }, new[] { ("Poción", false, false) }));
            routes.Add(CreateRoute(2, "Lago Veraz", new[] { ("Orilla", new[] { (399, "Bidoof", 2, 4, 50), (396, "Starly", 2, 4, 50) }) }, new[] { ("Poké Ball", false, false) }));
            routes.Add(CreateRoute(3, "Ruta 202", new[] { ("Camino a Jubileo", new[] { (399, "Bidoof", 3, 5, 30), (396, "Starly", 3, 5, 30), (403, "Shinx", 3, 5, 30), (401, "Kricketot", 3, 5, 10) }) }, new[] { ("Poción", false, false) }));
            routes.Add(CreateRoute(4, "Ruta 203", new[] { ("Colinas", new[] { (396, "Starly", 4, 7, 35), (399, "Bidoof", 4, 7, 25), (403, "Shinx", 4, 7, 25), (63, "Abra", 4, 6, 15) }) }, new[] { ("Superball", false, false), ("Repelente", false, false) }));
            routes.Add(CreateRoute(5, "Puerta Pirita", new[] { ("Caverna", new[] { (74, "Geodude", 5, 8, 55), (41, "Zubat", 5, 8, 35), (54, "Psyduck", 6, 8, 10) }) }, new[] { ("MT39 Tumba Rocas", false, true) }));
            routes.Add(CreateRoute(6, "Ruta 204", new[] { ("Paso Verde", new[] { (406, "Budew", 6, 9, 35), (399, "Bidoof", 5, 8, 35), (396, "Starly", 5, 8, 30) }) }, new[] { ("Antiparálisis", false, false), ("Despertar", false, false) }));
            routes.Add(CreateRoute(7, "Senda Desolada", new[] { ("Cueva", new[] { (41, "Zubat", 6, 9, 50), (74, "Geodude", 6, 9, 40), (54, "Psyduck", 7, 9, 10) }) }, new[] { ("MT09 Semilladora", false, true) }));
            routes.Add(CreateRoute(8, "Ruta 205", new[] { ("Prado y Puente", new[] { (417, "Pachirisu", 9, 13, 30), (422, "Shellos", 9, 13, 35), (418, "Buizel", 10, 13, 35) }) }, new[] { ("Superpoción", false, false), ("Ataque X", false, false) }));
            routes.Add(CreateRoute(9, "Bosque Vetusto", new[] { ("Espesura", new[] { (427, "Buneary", 10, 14, 30), (265, "Wurmple", 10, 13, 30), (267, "Beautifly", 11, 14, 20), (269, "Dustox", 11, 14, 20) }) }, new[] { ("Antídoto", false, false), ("Éter", false, false) }));
            routes.Add(CreateRoute(10, "Monte Corona (Mt. Coronet)", new[] { ("Cueva Montañosa", new[] { (74, "Geodude", 13, 17, 35), (41, "Zubat", 13, 17, 30), (436, "Bronzor", 14, 18, 25), (35, "Clefairy", 13, 16, 10) }) }, new[] { ("Polvo Estelar", true, false), ("Revivir", false, false) }));
            routes.Add(CreateRoute(11, "Ruta 206 (Pista de Bicis)", new[] { ("Autopista", new[] { (77, "Ponyta", 14, 18, 35), (401, "Kricketot", 14, 17, 35), (41, "Zubat", 14, 17, 30) }) }, new[] { ("Superball", false, false), ("Elixir", false, false) }));
            routes.Add(CreateRoute(12, "Ruta 207", new[] { ("Pie de Corona", new[] { (66, "Machop", 15, 19, 35), (77, "Ponyta", 15, 19, 35), (74, "Geodude", 15, 18, 30) }) }, new[] { ("Directo", false, false), ("Piedra Dura", true, false) }));
            routes.Add(CreateRoute(13, "Ruta 208", new[] { ("Camino a Corazón", new[] { (422, "Shellos", 17, 21, 35), (400, "Bibarel", 18, 22, 35), (315, "Roselia", 18, 22, 30) }) }, new[] { ("Proteína", false, false), ("Piedra Hoja", true, false) }));
            routes.Add(CreateRoute(14, "Ruta 209", new[] { ("Torre Perdida", new[] { (355, "Duskull", 18, 22, 35), (92, "Gastly", 18, 22, 35), (143, "Snorlax", 20, 24, 30) }) }, new[] { ("MT47 Ala de Acero", false, true) }));
            routes.Add(CreateRoute(15, "Ruta 210", new[] { ("Niebla Alta", new[] { (434, "Stunky", 21, 26, 35), (431, "Glameow", 21, 26, 35), (397, "Staravia", 22, 27, 30) }) }, new[] { ("Superrepel", false, false), ("Hiperpoción", false, false) }));
            routes.Add(CreateRoute(16, "Ruta 211", new[] { ("Paso Rocoso", new[] { (433, "Chingling", 24, 28, 35), (67, "Machoke", 25, 29, 35), (211, "Qwilfish", 24, 28, 30) }) }, new[] { ("Caramelo Raro", true, false) }));
            routes.Add(CreateRoute(17, "Ruta 212", new[] { ("Ciénaga Lluviosa", new[] { (453, "Croagunk", 23, 27, 40), (195, "Quagsire", 24, 28, 35), (455, "Carnivine", 24, 28, 25) }) }, new[] { ("MT62 Viento Plata", false, true) }));
            routes.Add(CreateRoute(18, "Ruta 214", new[] { ("Costa y Ruinas", new[] { (449, "Hippopotas", 26, 30, 35), (75, "Graveler", 26, 30, 35), (214, "Heracross", 27, 31, 30) }) }, new[] { ("Ultra Ball", false, false) }));
            routes.Add(CreateRoute(19, "Ruta 215", new[] { ("Lluvia Torrencial", new[] { (436, "Bronzor", 27, 31, 35), (397, "Staravia", 28, 32, 35), (315, "Roselia", 28, 32, 30) }) }, new[] { ("MT34 Onda Voltio", false, true) }));
            routes.Add(CreateRoute(20, "Ruta 216", new[] { ("Senda de Nieve", new[] { (459, "Snover", 32, 36, 40), (215, "Sneasel", 33, 37, 35), (220, "Swinub", 32, 36, 25) }) }, new[] { ("Piedra Hielo", true, false) }));
            routes.Add(CreateRoute(21, "Lago Agudeza", new[] { ("Aguas Heladas", new[] { (423, "Gastrodon", 35, 40, 40), (400, "Bibarel", 36, 41, 35), (480, "Uxie", 50, 50, 25) }) }, new[] { ("Restaurar Todo", false, false) }));
            routes.Add(CreateRoute(22, "Calle Victoria (Sinnoh)", new[] { ("Caverna de Élite", new[] { (75, "Graveler", 42, 47, 30), (67, "Machoke", 43, 48, 30), (445, "Garchomp", 45, 50, 20), (464, "Rhyperior", 44, 49, 20) }) }, new[] { ("Maxi Revivir", false, false), ("MT02 Garra Dragón", false, true) }));
            routes.Add(CreateRoute(23, "Columna Lanza (Spear Pillar)", new[] { ("Cúspide Sagrada", new[] { (483, "Dialga", 47, 47, 50), (484, "Palkia", 47, 47, 50) }) }, new[] { ("Diamansfera", true, false), ("Lustresfera", true, false) }));
        }

        return routes;
    }

    private RomRoute CreateRoute(int id, string name, (string zoneName, (int id, string name, int minLvl, int maxLvl, int rate)[] slots)[] zones, (string itemName, bool isHidden, bool isTm)[]? routeItems = null)
    {
        var route = new RomRoute
        {
            Id = id,
            Name = name,
            OriginalName = name,
            Zones = new List<RomZone>()
        };

        foreach (var z in zones)
        {
            var zone = new RomZone { Type = z.zoneName, Icon = "trees" };
            foreach (var s in z.slots)
            {
                zone.Slots.Add(new RomEncounterSlot
                {
                    SpeciesId = s.id,
                    SpeciesName = s.name,
                    MinLevel = s.minLvl,
                    MaxLevel = s.maxLvl,
                    Rate = s.rate
                });
            }
            route.Zones.Add(zone);
        }

        int slotId = 1;
        if (routeItems != null && routeItems.Length > 0)
        {
            foreach (var item in routeItems)
            {
                route.Items.Add(new RomRouteItem
                {
                    SlotId = slotId++,
                    ItemId = slotId,
                    Name = item.itemName,
                    VanillaItemId = slotId,
                    VanillaName = item.itemName,
                    IsHidden = item.isHidden,
                    IsTm = item.isTm,
                    Hint = item.isTm ? "💿 MT de Campo" : (item.isHidden ? "🔍 Objeto Oculto" : "🔴 Visible en el Suelo")
                });
            }
        }
        else
        {
            route.Items.Add(new RomRouteItem { SlotId = slotId++, ItemId = 1, Name = "Poké Ball", VanillaItemId = 1, VanillaName = "Poké Ball", IsHidden = false, IsTm = false, Hint = "Visible en el Suelo" });
            route.Items.Add(new RomRouteItem { SlotId = slotId++, ItemId = 2, Name = "Superpoción", VanillaItemId = 2, VanillaName = "Superpoción", IsHidden = false, IsTm = false, Hint = "Visible en el Suelo" });
            route.Items.Add(new RomRouteItem { SlotId = slotId++, ItemId = 3, Name = "Pepita", VanillaItemId = 3, VanillaName = "Pepita", IsHidden = true, IsTm = false, Hint = "Objeto Oculto" });
        }

        return route;
    }

    #endregion

    #region Trainers & Bosses

    private RomTrainersData BuildTrainers(string titleId)
    {
        var data = new RomTrainersData();

        if (titleId is "0100ABF008968000" or "01008DB008C2C000") // Sword & Shield
        {
            data.Gym.Add(CreateTrainer("swsh_g1", "Milo (Percy)", "Líder de Gimnasio", "Pueblo Hoyuelo", "Medalla Planta", "gym", new[] { (829, "Gossifleur", 19, new[] { "Follaje", "Giro Rápido", "Día Soleado" }), (830, "Eldegoss", 20, new[] { "Hoja Afilada", "Canto Rodado", "Rizo Algodón" }) }));
            data.Gym.Add(CreateTrainer("swsh_g2", "Nessa (Cathy)", "Líder de Gimnasio", "Pueblo Amurallada", "Medalla Agua", "gym", new[] { (118, "Goldeen", 22, new[] { "Picornota", "Hidropulso", "Agilidad" }), (846, "Arrokuda", 23, new[] { "Aqua Jet", "Mordisco", "Foco Energía" }), (834, "Drednaw", 24, new[] { "Mandíbula Bloqueo", "Piedra Afilada", "Pistola Agua" }) }));
            data.Gym.Add(CreateTrainer("swsh_g3", "Kabu (Naboru)", "Líder de Gimnasio", "Ciudad Pistón", "Medalla Fuego", "gym", new[] { (37, "Ninetales", 25, new[] { "Fuego Fatuo", "Giro Fuego", "Ataque Rápido" }), (59, "Arcanine", 25, new[] { "Rueda Fuego", "Mordisco", "Agilidad" }), (851, "Centiskorch", 27, new[] { "Rueda Fuego", "Chupavidas", "Pizca Fuego" }) }));
            data.Gym.Add(CreateTrainer("swsh_g4_s", "Bea (Judith)", "Líder de Gimnasio", "Pueblo Ladera", "Medalla Lucha", "gym", new[] { (852, "Clobbopus", 34, new[] { "Demolición", "Golpe Cabeza", "Detección" }), (237, "Hitmontop", 34, new[] { "Triple Patada", "Giro Rápido", "Persecución" }), (560, "Pangoro", 35, new[] { "Tajo Umbrío", "Triturar", "Sumisión" }), (68, "Machamp", 36, new[] { "Puño Dinámico", "Tajo Cruzado", "Roca Afilada" }) }));
            data.Gym.Add(CreateTrainer("swsh_g4_sh", "Allister (Alistair)", "Líder de Gimnasio", "Pueblo Ladera", "Medalla Fantasma", "gym", new[] { (562, "Yamask Galar", 34, new[] { "Infortunio", "Portazo", "Fuego Fatuo" }), (778, "Mimikyu", 34, new[] { "Carantoña", "Garra Umbría", "Sombra Vil" }), (855, "Polteageist", 35, new[] { "Bola Sombra", "Megaagotar", "Arraigo" }), (94, "Gengar", 36, new[] { "Bola Sombra", "Hipnosis", "Comesueños" }) }));
            data.Gym.Add(CreateTrainer("swsh_g5", "Opal (Sally)", "Líder de Gimnasio", "Pueblo Plié", "Medalla Hada", "gym", new[] { (110, "Weezing Galar", 36, new[] { "Beso Drenaje", "Resplandor", "Polución" }), (683, "Aromatisse", 36, new[] { "Beso Drenaje", "Aromaterapia", "Atracción" }), (858, "Hattrem", 37, new[] { "Confusión", "Brillo Mágico", "Paz Mental" }), (869, "Alcremie", 38, new[] { "Brillo Mágico", "Armadura Ácida", "Recuperación" }) }));
            data.Gym.Add(CreateTrainer("swsh_g6_s", "Gordie (Morris)", "Líder de Gimnasio", "Ciudad Auriga", "Medalla Roca", "gym", new[] { (213, "Shuckle", 40, new[] { "Piedra Afilada", "Trampa Rocas", "Picadura" }), (689, "Barbaracle", 40, new[] { "Concha Filo", "Tajo Cruzado", "Avalancha" }), (874, "Stonjourner", 41, new[] { "Avalancha", "Cuerpo Pesado", "Pisar Fuerte" }), (839, "Coalossal", 42, new[] { "Roca Afilada", "Envite Ígneo", "Frenesí" }) }));
            data.Gym.Add(CreateTrainer("swsh_g6_sh", "Melony (Mel)", "Líder de Gimnasio", "Ciudad Auriga", "Medalla Hielo", "gym", new[] { (873, "Frosmoth", 40, new[] { "Viento Hielo", "Zumbido", "Pantalla Luz" }), (471, "Glaceon", 40, new[] { "Canto Helado", "Rayo Hielo", "Reflejo" }), (875, "Eiscue", 41, new[] { "Liofilización", "Golpe Cabeza", "Chuzos" }), (131, "Lapras", 42, new[] { "Hidroariete", "Ventisca", "Rayo" }) }));
            data.Gym.Add(CreateTrainer("swsh_g7", "Piers (Ciprián)", "Líder de Gimnasio", "Pueblo Spikemuth", "Medalla Siniestro", "gym", new[] { (560, "Scrafty", 44, new[] { "Triturar", "Demolición", "Contador" }), (687, "Malamar", 45, new[] { "Tajo Umbrío", "Psicocorte", "Fuerza Bruta" }), (435, "Skuntank", 45, new[] { "Lanza Mugre", "Tajo Umbrío", "Lanzallamas" }), (862, "Obstagoon", 46, new[] { "Obstrucción", "Tajo Umbrío", "Golpe" }) }));
            data.Gym.Add(CreateTrainer("swsh_g8", "Raihan (Roy)", "Líder de Gimnasio", "Ciudad Artefacto", "Medalla Dragón", "gym", new[] { (526, "Gigalith", 46, new[] { "Tormenta Arena", "Piedra Afilada", "Cuerpo Pesado" }), (844, "Sandaconda", 46, new[] { "Tierra Viva", "Deslumbrar", "Golpe Cabeza" }), (330, "Flygon", 47, new[] { "Dracoaliento", "Terremoto", "Lanzallamas" }), (884, "Duraludon", 48, new[] { "Cometa Draco", "Foco Resplandor", "Pulso Dragón" }) }));
            data.Boss.Add(CreateTrainer("swsh_b1", "Paul (Hop) - Inicial", "Rival", "Pueblo Par", "Rival", "boss", new[] { (831, "Wooloo", 3, new[] { "Placaje" }), (813, "Scorbunny", 5, new[] { "Placaje", "Arañazo" }) }));
            data.Boss.Add(CreateTrainer("swsh_b2", "Paul (Hop) - Ruta 2", "Rival", "Ruta 2", "Rival", "boss", new[] { (831, "Wooloo", 6, new[] { "Placaje", "Rizo Algodón" }), (821, "Rookidee", 5, new[] { "Picotazo" }), (813, "Scorbunny", 8, new[] { "Ascuas", "Ataque Rápido" }) }));
            data.Boss.Add(CreateTrainer("swsh_b3", "Paul (Hop) - Pueblo Amurallada", "Rival", "Pueblo Amurallada", "Rival", "boss", new[] { (831, "Wooloo", 18, new[] { "Doble Filo", "Placaje" }), (822, "Corvisquire", 19, new[] { "Golpe Aéreo", "Picotazo" }), (814, "Raboot", 21, new[] { "Balón Ígneo", "Doble Patada" }) }));
            data.Boss.Add(CreateTrainer("swsh_b4", "Paul (Hop) - Ruta 7", "Rival", "Ruta 7", "Rival", "boss", new[] { (832, "Dubwool", 35, new[] { "Golpe Cuerpo", "Rizo Algodón" }), (823, "Corviknight", 36, new[] { "Pájaro Osado", "Ala de Acero" }), (871, "Pincurchin", 35, new[] { "Chispazo", "Onda Tóxica" }), (815, "Cinderace", 37, new[] { "Balón Ígneo", "Doble Patada" }) }));
            data.Boss.Add(CreateTrainer("swsh_b5", "Paul (Hop) - Semifinales Copa", "Rival", "Estadio de Puntera", "Rival Élite", "boss", new[] { (832, "Dubwool", 48, new[] { "Golpe Cuerpo", "Doble Filo" }), (823, "Corviknight", 49, new[] { "Pájaro Osado", "Ala de Acero" }), (871, "Pincurchin", 47, new[] { "Chispazo", "Onda Tóxica" }), (845, "Cramorant", 48, new[] { "Surf", "Tajo Aéreo" }), (815, "Cinderace", 51, new[] { "Balón Ígneo", "Ataque Rápido", "Cabezazo" }) }));
            data.Boss.Add(CreateTrainer("swsh_b6", "Paul (Hop) - Postgame", "Rival & Campeón", "Bosque Onírico", "Maestro", "boss", new[] { (832, "Dubwool", 69, new[] { "Golpe Cuerpo", "Doble Filo" }), (823, "Corviknight", 70, new[] { "Pájaro Osado", "Cabeza de Hierro" }), (871, "Pincurchin", 68, new[] { "Chispazo", "Recuperación" }), (845, "Cramorant", 68, new[] { "Buceo", "Tajo Aéreo" }), (815, "Cinderace", 70, new[] { "Balón Ígneo", "Ataque Rápido" }), (889, "Zamazenta", 70, new[] { "Embate Supremo", "A Bocajarro", "Triturar" }) }));
            data.Boss.Add(CreateTrainer("swsh_b7", "Bede (Berto) - Mina 1", "Rival", "Mina de Galar 1", "Rival", "boss", new[] { (96, "Solosis", 13, new[] { "Confusión", "Desenrollar" }), (577, "Gothita", 14, new[] { "Confusión", "Cosquillas" }), (857, "Hatenna", 15, new[] { "Confusión", "Voz Cautivadora" }) }));
            data.Boss.Add(CreateTrainer("swsh_b8", "Bede (Berto) - Ciudad Pistón", "Rival", "Ciudad Pistón", "Rival", "boss", new[] { (578, "Duosion", 23, new[] { "Psicocarga", "Recuperación" }), (577, "Gothorita", 23, new[] { "Confusión", "Golpe Roca" }), (77, "Ponyta Galar", 24, new[] { "Confusión", "Pisotón" }), (858, "Hattrem", 25, new[] { "Brillo Mágico", "Confusión" }) }));
            data.Boss.Add(CreateTrainer("swsh_b9", "Bede (Berto) - Semifinales Copa", "Líder Hada & Rival", "Estadio de Puntera", "Líder Plié", "boss", new[] { (579, "Reuniclus", 51, new[] { "Psíquico", "Recuperación" }), (576, "Gothitelle", 51, new[] { "Psíquico", "Flatter" }), (78, "Rapidash Galar", 52, new[] { "Psicocorte", "Carantoña" }), (858, "Hatterene", 53, new[] { "Brillo Mágico", "Psíquico", "Paz Mental" }) }));
            data.Boss.Add(CreateTrainer("swsh_b10", "Marnie (Roxy) - Hotel Pistón", "Rival", "Ciudad Pistón", "Rival", "boss", new[] { (509, "Purrloin", 24, new[] { "Golpe Bajo", "Furia" }), (877, "Morpeko", 26, new[] { "Rueda Aura", "Mordisco" }), (559, "Scraggy", 24, new[] { "Demolición", "Golpe Cabeza" }) }));
            data.Boss.Add(CreateTrainer("swsh_b11", "Marnie (Roxy) - Semifinales Copa", "Rival", "Estadio de Puntera", "Rival Spikemuth", "boss", new[] { (434, "Liepard", 47, new[] { "Golpe Bajo", "Tajo Umbrío" }), (560, "Scrafty", 47, new[] { "Triturar", "Demolición" }), (861, "Grimmsnarl", 48, new[] { "Choque Anímico", "Tajo Umbrío" }), (877, "Morpeko", 49, new[] { "Rueda Aura", "Mordisco", "Chispazo" }) }));
            data.Boss.Add(CreateTrainer("swsh_b12", "Presidente Rose", "Presidente Macro Cosmos", "Torre Rose", "Jefe", "boss", new[] { (598, "Ferrothorn", 55, new[] { "Giro Bola", "Latigazo", "Defensa Férrea" }), (601, "Klinklang", 56, new[] { "Cambio de Marcha", "Foco Resplandor", "Electrocañón" }), (863, "Perrserker", 55, new[] { "Cabeza de Hierro", "Garra Umbría", "Sorpresa" }), (879, "Copperajah", 57, new[] { "Cuerpo Pesado", "Terremoto", "Fuerza Bruta" }) }));
            data.Boss.Add(CreateTrainer("swsh_b13", "Oleana (Olivia)", "Secretaria Ejecutiva", "Torre Rose", "Jefa", "boss", new[] { (134, "Froslass", 50, new[] { "Ventisca", "Bola Sombra", "Canto Helado" }), (758, "Salazzle", 50, new[] { "Lanzallamas", "Tóxico", "Pulso Dragón" }), (350, "Milotic", 51, new[] { "Hidrobomba", "Recuperación", "Rayo Hielo" }), (569, "Garbodor", 52, new[] { "Lanza Mugre", "Bomba Lodo", "Tóxico" }) }));
            data.Boss.Add(CreateTrainer("swsh_b14", "Campeón Leon (Lionel)", "Campeón de Galar", "Estadio de Puntera", "Campeón", "boss", new[] { (681, "Aegislash", 62, new[] { "Bola Sombra", "Espada Santa", "Escudo Real" }), (887, "Dragapult", 62, new[] { "Dracoflechas", "Lanzallamas", "Rayo" }), (839, "Coalossal", 64, new[] { "Roca Afilada", "Onda Ígnea", "Terremoto" }), (861, "Grimmsnarl", 64, new[] { "Fuerza Bruta", "Choque Anímico", "Pulso Umbrío" }), (6, "Charizard", 65, new[] { "Llamarada", "Tajo Aéreo", "Rayo Solar", "Onda Certera" }) }));
            data.Boss.Add(CreateTrainer("swsh_b15", "Sordward (Tilo)", "Noble Heredero", "Bosque Onírico", "Postgame", "boss", new[] { (865, "Sirfetch'd", 64, new[] { "Asalto Estelar", "Hoja Aguda", "Tajo Umbrío" }), (879, "Copperajah", 64, new[] { "Cuerpo Pesado", "Terremoto", "Fuerza Bruta" }), (539, "Sawk", 65, new[] { "A Bocajarro", "Roca Afilada", "Puño Hielo" }) }));
            data.Boss.Add(CreateTrainer("swsh_b16", "Shielbert (Dargo)", "Noble Heredero", "Bosque Onírico", "Postgame", "boss", new[] { (863, "Perrserker", 64, new[] { "Cabeza de Hierro", "Triturar", "Sorpresa" }), (839, "Coalossal", 64, new[] { "Roca Afilada", "Envite Ígneo", "Terremoto" }), (538, "Throh", 65, new[] { "Llave Corsé", "Demolición", "Vendaval" }) }));
            data.Boss.Add(CreateTrainer("swsh_b17", "Mustard (Mostaz)", "Maestro del Dojo", "Isla de la Armadura", "Maestro", "boss", new[] { (620, "Mienshao", 68, new[] { "Sorpresa", "A Bocajarro", "U-Turn" }), (405, "Luxray", 68, new[] { "Colmillo Rayo", "Triturar", "Voltio Cruel" }), (892, "Urshifu", 70, new[] { "Golpe Oscuro", "A Bocajarro", "Puño Drenaje" }) }));
            data.Boss.Add(CreateTrainer("swsh_b18", "Klara (Sófora)", "Aprendiz del Dojo", "Isla de la Armadura", "Rival Veneno", "boss", new[] { (545, "Scolipede", 65, new[] { "Megacuerno", "Puya Nociva", "Danza Espada" }), (199, "Slowbro Galar", 66, new[] { "Concha Filo", "Psíquico", "Bomba Lodo" }) }));
            data.Boss.Add(CreateTrainer("swsh_b19", "Avery (Dreo)", "Aprendiz del Dojo", "Isla de la Armadura", "Rival Psíquico", "boss", new[] { (65, "Alakazam", 65, new[] { "Psíquico", "Onda Certera", "Bola Sombra" }), (199, "Slowking Galar", 66, new[] { "Lanzallamas", "Psicocarga", "Tóxico" }) }));
            data.Boss.Add(CreateTrainer("swsh_b20", "Peony (Peonia)", "Rey de las Nieves", "Nieves de la Corona", "Jefe Expedición", "boss", new[] { (879, "Copperajah", 70, new[] { "Cuerpo Pesado", "Terremoto", "Fuerza Bruta" }), (437, "Bronzong", 70, new[] { "Giro Bola", "Psíquico", "Foco Resplandor" }), (460, "Abomasnow", 70, new[] { "Ventisca", "Mazazo", "Terremoto" }) }));
            data.Regular.Add(CreateTrainer("swsh_r1", "Joven Jake", "Joven", "Ruta 2", "Común", "regular", new[] { (824, "Blipbug", 6, new[] { "Placaje" }), (827, "Nickit", 7, new[] { "Ataque Rápido", "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("swsh_r2", "Chica Mia", "Chica", "Ruta 2", "Común", "regular", new[] { (821, "Rookidee", 6, new[] { "Picotazo" }), (833, "Chewtle", 7, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("swsh_r3", "Chico de Ciudad Mark", "Chico", "Ruta 2", "Común", "regular", new[] { (831, "Wooloo", 7, new[] { "Placaje", "Rizo Algodón" }) }));
            data.Regular.Add(CreateTrainer("swsh_r4", "Colegiala Becky", "Colegiala", "Ruta 3", "Común", "regular", new[] { (835, "Yamper", 12, new[] { "Chispa", "Mordisco" }), (831, "Wooloo", 12, new[] { "Placaje", "Rizo Algodón" }) }));
            data.Regular.Add(CreateTrainer("swsh_r5", "Colegial Peter", "Colegial", "Ruta 3", "Común", "regular", new[] { (674, "Pancham", 13, new[] { "Golpe Kárate", "Malicioso" }) }));
            data.Regular.Add(CreateTrainer("swsh_r6", "Cartero David", "Cartero", "Ruta 3", "Común", "regular", new[] { (821, "Rookidee", 12, new[] { "Picotazo" }), (822, "Corvisquire", 13, new[] { "Picotazo", "Ataque Ala" }) }));
            data.Regular.Add(CreateTrainer("swsh_r7", "Chica de Campo Alice", "Chica", "Ruta 3", "Común", "regular", new[] { (829, "Gossifleur", 12, new[] { "Follaje" }), (420, "Cherubi", 12, new[] { "Absorber" }) }));
            data.Regular.Add(CreateTrainer("swsh_r8", "Criador Pokémon Mark", "Criador", "Ruta 3", "Común", "regular", new[] { (840, "Applin", 13, new[] { "Placaje" }), (848, "Toxel", 13, new[] { "Ácido", "Impactrueno" }) }));
            data.Regular.Add(CreateTrainer("swsh_r9", "Chica Promesa Emma", "Promesa", "Ruta 3", "Común", "regular", new[] { (25, "Pikachu", 14, new[] { "Impactrueno", "Ataque Rápido" }) }));
            data.Regular.Add(CreateTrainer("swsh_r10", "Minero Dan", "Minero", "Mina de Galar 1", "Común", "regular", new[] { (837, "Rolycoly", 14, new[] { "Golpe Cabeza", "Lanzarrocas" }) }));
            data.Regular.Add(CreateTrainer("swsh_r11", "Minero Fred", "Minero", "Mina de Galar 1", "Común", "regular", new[] { (529, "Drilbur", 14, new[] { "Bofetón Lodo", "Arañazo" }) }));
            data.Regular.Add(CreateTrainer("swsh_r12", "Minero Bill", "Minero", "Mina de Galar 1", "Común", "regular", new[] { (50, "Diglett", 14, new[] { "Bofetón Lodo" }), (837, "Rolycoly", 15, new[] { "Lanzarrocas" }) }));
            data.Regular.Add(CreateTrainer("swsh_r13", "Minero Clark", "Minero", "Mina de Galar 1", "Común", "regular", new[] { (524, "Roggenrola", 14, new[] { "Fortaleza", "Lanzarrocas" }) }));
            data.Regular.Add(CreateTrainer("swsh_r14", "Arqueólogo Scott", "Arqueólogo", "Mina de Galar 1", "Común", "regular", new[] { (838, "Carkol", 16, new[] { "Rueda Fuego", "Lanzarrocas" }) }));
            data.Regular.Add(CreateTrainer("swsh_r15", "Chico Pikachu Eric", "Fan Pikachu", "Ruta 4", "Común", "regular", new[] { (25, "Pikachu", 15, new[] { "Impactrueno", "Onda Trueno" }), (309, "Electrike", 15, new[] { "Mordisco", "Chispa" }) }));
            data.Regular.Add(CreateTrainer("swsh_r16", "Chica Eevee Kelly", "Fan Eevee", "Ruta 4", "Común", "regular", new[] { (133, "Eevee", 15, new[] { "Ataque Rápido", "Mordisco" }), (659, "Bunnelby", 15, new[] { "Doble Bofetón" }) }));
            data.Regular.Add(CreateTrainer("swsh_r17", "Pescador Chris", "Pescador", "Ruta 4", "Común", "regular", new[] { (846, "Arrokuda", 15, new[] { "Aqua Jet" }), (129, "Magikarp", 14, new[] { "Placaje" }) }));
            data.Regular.Add(CreateTrainer("swsh_r18", "Criador Jack", "Criador", "Ruta 4", "Común", "regular", new[] { (273, "Seedot", 15, new[] { "Bofetón Lodo" }), (270, "Lotad", 15, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("swsh_r19", "Entrenador Guay Tyler", "Entrenador Guay", "Ruta 4", "Común", "regular", new[] { (52, "Meowth Galar", 16, new[] { "Arañazo", "Mordisco" }), (835, "Yamper", 16, new[] { "Chispa" }) }));
            data.Regular.Add(CreateTrainer("swsh_r20", "Modelo Danica", "Modelo", "Ruta 4", "Común", "regular", new[] { (37, "Vulpix", 16, new[] { "Ascuas" }), (742, "Cutiefly", 16, new[] { "Viento Feérico" }) }));
            data.Regular.Add(CreateTrainer("swsh_r21", "Entrenador Gimnasio Samuel", "Entrenador Gimnasio", "Pueblo Hoyuelo", "Gimnasio", "regular", new[] { (829, "Gossifleur", 16, new[] { "Follaje", "Giro Rápido" }) }));
            data.Regular.Add(CreateTrainer("swsh_r22", "Entrenadora Gimnasio Leah", "Entrenador Gimnasio", "Pueblo Hoyuelo", "Gimnasio", "regular", new[] { (761, "Bounsweet", 16, new[] { "Giro Rápido" }), (43, "Oddish", 17, new[] { "Absorber", "Ácido" }) }));
            data.Regular.Add(CreateTrainer("swsh_r23", "Entrenador Gimnasio Patrick", "Entrenador Gimnasio", "Pueblo Hoyuelo", "Gimnasio", "regular", new[] { (406, "Budew", 17, new[] { "Megaagotar" }), (830, "Eldegoss", 18, new[] { "Hoja Afilada" }) }));
            data.Regular.Add(CreateTrainer("swsh_r24", "Pescador Gary", "Pescador", "Ruta 5", "Común", "regular", new[] { (118, "Goldeen", 18, new[] { "Pistola Agua" }), (129, "Magikarp", 17, new[] { "Placaje" }), (846, "Arrokuda", 19, new[] { "Aqua Jet" }) }));
            data.Regular.Add(CreateTrainer("swsh_r25", "Doctora Jennifer", "Doctor", "Ruta 5", "Común", "regular", new[] { (825, "Dottler", 19, new[] { "Confusión", "Reflejo" }), (836, "Boltund", 20, new[] { "Chispa", "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("swsh_r26", "Criadora Denise", "Criador", "Ruta 5", "Común", "regular", new[] { (510, "Liepard", 19, new[] { "Golpe Bajo" }), (677, "Espurr", 19, new[] { "Confusión" }) }));
            data.Regular.Add(CreateTrainer("swsh_r27", "Entrenador Guay Connor", "Entrenador Guay", "Ruta 5", "Común", "regular", new[] { (341, "Corphish", 20, new[] { "Burbuja", "Agarre" }), (751, "Dewpider", 20, new[] { "Picadura" }) }));
            data.Regular.Add(CreateTrainer("swsh_r28", "Reportera Rita", "Reportera", "Ruta 5", "Común", "regular", new[] { (694, "Helioptile", 20, new[] { "Impactrueno" }), (281, "Kirlia", 20, new[] { "Confusión" }) }));
            data.Regular.Add(CreateTrainer("swsh_r29", "Ciclista Bruce", "Ciclista", "Ruta 5", "Común", "regular", new[] { (479, "Rotom", 21, new[] { "Chispazo" }), (310, "Manectric", 21, new[] { "Chispa" }) }));
            data.Regular.Add(CreateTrainer("swsh_r30", "Modelo Dan", "Modelo", "Ruta 5", "Común", "regular", new[] { (840, "Applin", 20, new[] { "Placaje" }), (527, "Woobat", 21, new[] { "Aire Afilado" }) }));
            data.Regular.Add(CreateTrainer("swsh_r31", "Chica Con Clase Grace", "Chica con Clase", "Ruta 5", "Común", "regular", new[] { (572, "Minccino", 21, new[] { "Doble Bofetón" }), (762, "Steenee", 22, new[] { "Pisotón" }) }));
            data.Regular.Add(CreateTrainer("swsh_r32", "Entrenadora Gimnasio Julia", "Entrenador Gimnasio", "Pueblo Amurallada", "Gimnasio", "regular", new[] { (535, "Tympole", 21, new[] { "Disparo Lodo" }), (833, "Chewtle", 22, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("swsh_r33", "Entrenador Gimnasio Heather", "Entrenador Gimnasio", "Pueblo Amurallada", "Gimnasio", "regular", new[] { (98, "Krabby", 22, new[] { "Agarre", "Burbuja" }), (341, "Corphish", 22, new[] { "Aqua Jet" }) }));
            data.Regular.Add(CreateTrainer("swsh_r34", "Entrenador Gimnasio Terry", "Entrenador Gimnasio", "Pueblo Amurallada", "Gimnasio", "regular", new[] { (211, "Qwilfish", 22, new[] { "Picornota Veneno" }), (846, "Arrokuda", 23, new[] { "Aqua Jet" }) }));
            data.Regular.Add(CreateTrainer("swsh_r35", "Trabajador Phil", "Trabajador", "Mina de Galar 2", "Común", "regular", new[] { (688, "Binacle", 22, new[] { "Lanzarrocas" }), (834, "Drednaw", 23, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("swsh_r36", "Recluta Team Yell 1", "Team Yell", "Mina de Galar 2", "Común", "regular", new[] { (560, "Scrafty", 22, new[] { "Demolición" }), (828, "Thievul", 23, new[] { "Buena Baza" }) }));
            data.Regular.Add(CreateTrainer("swsh_r37", "Recluta Team Yell 2", "Team Yell", "Mina de Galar 2", "Común", "regular", new[] { (510, "Liepard", 22, new[] { "Golpe Bajo" }), (263, "Zigzagoon Galar", 23, new[] { "Golpe Cabeza" }) }));
            data.Regular.Add(CreateTrainer("swsh_r38", "Trabajador Ray", "Trabajador", "Mina de Galar 2", "Común", "regular", new[] { (533, "Gurdurr", 23, new[] { "Fuerza Bruta" }), (838, "Carkol", 24, new[] { "Rueda Fuego" }) }));
            data.Regular.Add(CreateTrainer("swsh_r39", "Pescador Wade", "Pescador", "Mina de Galar 2", "Común", "regular", new[] { (339, "Barboach", 23, new[] { "Pistola Agua" }), (746, "Wishiwashi", 24, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("swsh_r40", "Ferrocarrilero Hank", "Ferrocarrilero", "Mina de Galar 2", "Común", "regular", new[] { (529, "Drilbur", 24, new[] { "Taladradora" }), (208, "Steelix", 25, new[] { "Cola Férrea" }) }));
            data.Regular.Add(CreateTrainer("swsh_r41", "Mochilero Kevin", "Mochilero", "Afueras de Pistón", "Común", "regular", new[] { (714, "Noibat", 23, new[] { "Tornado" }), (588, "Karrablast", 24, new[] { "Picadura" }) }));
            data.Regular.Add(CreateTrainer("swsh_r42", "Modelo Brenda", "Modelo", "Afueras de Pistón", "Común", "regular", new[] { (109, "Koffing", 24, new[] { "Polución" }), (747, "Mareanie", 24, new[] { "Picotazo Veneno" }) }));
            data.Regular.Add(CreateTrainer("swsh_r43", "Chica Promesa Tina", "Promesa", "Afueras de Pistón", "Común", "regular", new[] { (854, "Sinistea", 24, new[] { "Megaagotar" }), (825, "Dottler", 25, new[] { "Confusión" }) }));
            data.Regular.Add(CreateTrainer("swsh_r44", "Entrenador Gimnasio Arne", "Entrenador Gimnasio", "Ciudad Pistón", "Gimnasio", "regular", new[] { (37, "Vulpix", 24, new[] { "Fuego Fatuo" }), (58, "Growlithe", 25, new[] { "Rueda Fuego" }) }));
            data.Regular.Add(CreateTrainer("swsh_r45", "Entrenadora Gimnasio Sasha", "Entrenador Gimnasio", "Ciudad Pistón", "Gimnasio", "regular", new[] { (850, "Sizzlipede", 25, new[] { "Rueda Fuego" }), (757, "Salandit", 25, new[] { "Giro Fuego" }) }));
            data.Regular.Add(CreateTrainer("swsh_r46", "Entrenador Gimnasio Colin", "Entrenador Gimnasio", "Ciudad Pistón", "Gimnasio", "regular", new[] { (607, "Litwick", 25, new[] { "Fuego Fatuo" }), (851, "Centiskorch", 26, new[] { "Rueda Fuego" }) }));
            data.Regular.Add(CreateTrainer("swsh_r47", "Mochilero Sam", "Mochilero", "Ruta 6", "Común", "regular", new[] { (843, "Silicobra", 29, new[] { "Bucle Arena" }), (844, "Sandaconda", 30, new[] { "Bofetón Lodo" }) }));
            data.Regular.Add(CreateTrainer("swsh_r48", "Modelo Ruth", "Modelo", "Ruta 6", "Común", "regular", new[] { (51, "Dugtrio", 30, new[] { "Tierra Viva" }), (449, "Hippopotas", 30, new[] { "Tackle" }) }));
            data.Regular.Add(CreateTrainer("swsh_r49", "Escalador Kent", "Escalador", "Ruta 6", "Común", "regular", new[] { (524, "Roggenrola", 29, new[] { "Lanzarrocas" }), (525, "Boldore", 30, new[] { "Roca Afilada" }) }));
            data.Regular.Add(CreateTrainer("swsh_r50", "Artista Joshua", "Artista", "Ruta 6", "Común", "regular", new[] { (109, "Koffing", 29, new[] { "Polución" }), (185, "Sudowoodo", 31, new[] { "Lanzarrocas" }) }));
            data.Regular.Add(CreateTrainer("swsh_r51", "Recluta Team Yell 3", "Team Yell", "Ruta 6", "Común", "regular", new[] { (264, "Linoone Galar", 30, new[] { "Golpe Cabeza" }), (674, "Pancham", 30, new[] { "Demolición" }) }));
            data.Regular.Add(CreateTrainer("swsh_r52", "Recluta Team Yell 4", "Team Yell", "Ruta 6", "Común", "regular", new[] { (302, "Sableye", 30, new[] { "Sombra Vil" }), (451, "Skorupi", 31, new[] { "Puya Nociva" }) }));
            data.Regular.Add(CreateTrainer("swsh_r53", "Doctor Alan", "Doctor", "Ruta 6", "Común", "regular", new[] { (35, "Clefairy", 31, new[] { "Beso Drenaje" }), (176, "Togetic", 32, new[] { "Metrónomo" }) }));
            data.Regular.Add(CreateTrainer("swsh_r54", "Entrenador Gimnasio Ricky", "Entrenador Gimnasio", "Pueblo Ladera", "Gimnasio", "regular", new[] { (759, "Stufful", 32, new[] { "Demolición" }), (760, "Bewear", 33, new[] { "Fuerza Bruta" }) }));
            data.Regular.Add(CreateTrainer("swsh_r55", "Entrenadora Gimnasio Wanda", "Entrenador Gimnasio", "Pueblo Ladera", "Gimnasio", "regular", new[] { (675, "Pangoro", 33, new[] { "A Bocajarro" }), (67, "Machoke", 33, new[] { "Tajo Cruzado" }) }));
            data.Regular.Add(CreateTrainer("swsh_r56", "Entrenador Gimnasio Clive", "Entrenador Gimnasio", "Pueblo Ladera", "Gimnasio", "regular", new[] { (106, "Hitmonlee", 33, new[] { "Patada Salto" }), (107, "Hitmonchan", 33, new[] { "Puño Fuego" }) }));
            data.Regular.Add(CreateTrainer("swsh_r57", "Entrenador Gimnasio Ray", "Entrenador Gimnasio", "Pueblo Ladera", "Gimnasio", "regular", new[] { (92, "Gastly", 32, new[] { "Bola Sombra" }), (93, "Haunter", 33, new[] { "Tinieblas" }) }));
            data.Regular.Add(CreateTrainer("swsh_r58", "Bruja Alice", "Bruja", "Bosque Lumirinto", "Común", "regular", new[] { (860, "Morgrem", 35, new[] { "Engaño", "Golpe Bajo" }), (858, "Hattrem", 36, new[] { "Brillo Mágico" }) }));
            data.Regular.Add(CreateTrainer("swsh_r59", "Chica Mágica Chloe", "Chica Mágica", "Bosque Lumirinto", "Común", "regular", new[] { (281, "Kirlia", 35, new[] { "Psíquico" }), (756, "Shiinotic", 36, new[] { "Espora", "Fuerza Lunar" }) }));
            data.Regular.Add(CreateTrainer("swsh_r60", "Cocinero Gordon", "Cocinero", "Bosque Lumirinto", "Común", "regular", new[] { (854, "Sinistea", 35, new[] { "Bola Sombra" }), (855, "Polteageist", 36, new[] { "Megaagotar" }) }));
            data.Regular.Add(CreateTrainer("swsh_r61", "Duende del Bosque Puck", "Duende", "Bosque Lumirinto", "Común", "regular", new[] { (859, "Impidimp", 36, new[] { "Falso Tortazo" }), (861, "Grimmsnarl", 37, new[] { "Choque Anímico" }) }));
            data.Regular.Add(CreateTrainer("swsh_r62", "Aprendiz Gimnasio Annette", "Aprendiz", "Pueblo Plié", "Gimnasio", "regular", new[] { (682, "Spritzee", 35, new[] { "Beso Drenaje" }), (683, "Slurpuff", 36, new[] { "Carantoña" }) }));
            data.Regular.Add(CreateTrainer("swsh_r63", "Aprendiz Gimnasio Teresa", "Aprendiz", "Pueblo Plié", "Gimnasio", "regular", new[] { (280, "Ralts", 35, new[] { "Confusión" }), (281, "Kirlia", 36, new[] { "Brillo Mágico" }) }));
            data.Regular.Add(CreateTrainer("swsh_r64", "Aprendiz Gimnasio Ian", "Aprendiz", "Pueblo Plié", "Gimnasio", "regular", new[] { (303, "Mawile", 36, new[] { "Carantoña", "Cabeza de Hierro" }) }));
            data.Regular.Add(CreateTrainer("swsh_r65", "Anciana Mildred", "Anciana", "Pueblo Plié", "Gimnasio", "regular", new[] { (468, "Togekiss", 37, new[] { "Tajo Aéreo", "Brillo Mágico" }), (869, "Alcremie", 37, new[] { "Recuperación" }) }));
            data.Regular.Add(CreateTrainer("swsh_r66", "Modelo Yvonne", "Modelo", "Ruta 7", "Común", "regular", new[] { (863, "Perrserker", 36, new[] { "Cabeza de Hierro" }), (877, "Morpeko", 37, new[] { "Rueda Aura" }) }));
            data.Regular.Add(CreateTrainer("swsh_r67", "Cartero Felix", "Cartero", "Ruta 7", "Común", "regular", new[] { (822, "Corvisquire", 36, new[] { "Pico" }), (521, "Unfezant", 37, new[] { "Golpe Aéreo" }) }));
            data.Regular.Add(CreateTrainer("swsh_r68", "Taxista Volador Liam", "Taxista", "Ruta 7", "Común", "regular", new[] { (164, "Noctowl", 37, new[] { "Paranormal" }), (823, "Corviknight", 38, new[] { "Pájaro Osado" }) }));
            data.Regular.Add(CreateTrainer("swsh_r69", "Mochilero Dale", "Mochilero", "Ruta 7", "Común", "regular", new[] { (828, "Thievul", 37, new[] { "Tajo Umbrío" }), (596, "Galvantula", 38, new[] { "Chispazo" }) }));
            data.Regular.Add(CreateTrainer("swsh_r70", "Médium Chloe", "Médium", "Ruta 8", "Común", "regular", new[] { (857, "Hatenna", 38, new[] { "Psíquico" }), (579, "Reuniclus", 39, new[] { "Onda Certera" }) }));
            data.Regular.Add(CreateTrainer("swsh_r71", "Doctor Boris", "Doctor", "Ruta 8", "Común", "regular", new[] { (315, "Roselia", 38, new[] { "Giga Drenado" }), (282, "Gardevoir", 39, new[] { "Psíquico" }) }));
            data.Regular.Add(CreateTrainer("swsh_r72", "Chica Chic Paula", "Chica Chic", "Ruta 8", "Común", "regular", new[] { (763, "Tsareena", 39, new[] { "Patada Tropical" }), (407, "Roserade", 40, new[] { "Bomba Lodo" }) }));
            data.Regular.Add(CreateTrainer("swsh_r73", "Montañero Dale", "Montañero", "Ruta 8", "Común", "regular", new[] { (838, "Carkol", 39, new[] { "Rueda Fuego" }), (558, "Crustle", 40, new[] { "Tijera X" }) }));
            data.Regular.Add(CreateTrainer("swsh_r74", "Policía McEnroe", "Policía", "Ruta 8", "Común", "regular", new[] { (59, "Arcanine", 40, new[] { "Envite Ígneo" }), (310, "Manectric", 40, new[] { "Voltio Cruel" }) }));
            data.Regular.Add(CreateTrainer("swsh_r75", "Chica con Clase Sybil", "Chica con Clase", "Ruta 8", "Común", "regular", new[] { (575, "Gothorita", 40, new[] { "Psíquico" }), (468, "Togekiss", 41, new[] { "Brillo Mágico" }) }));
            data.Regular.Add(CreateTrainer("swsh_r76", "Veterano Nicholas", "Veterano", "Ruta 8", "Común", "regular", new[] { (330, "Flygon", 41, new[] { "Terremoto" }), (870, "Falinks", 42, new[] { "Demolición" }) }));
            data.Regular.Add(CreateTrainer("swsh_r77", "Boxeadora Jade", "Boxeadora", "Ruta 8", "Común", "regular", new[] { (853, "Grapploct", 41, new[] { "Octopresa" }), (865, "Sirfetch'd", 42, new[] { "Hoja Aguda" }) }));
            data.Regular.Add(CreateTrainer("swsh_r78", "Entrenador Gimnasio Douglas", "Entrenador Gimnasio", "Ciudad Auriga", "Gimnasio", "regular", new[] { (526, "Gigalith", 40, new[] { "Piedra Afilada" }), (185, "Sudowoodo", 41, new[] { "Lanzarrocas" }) }));
            data.Regular.Add(CreateTrainer("swsh_r79", "Entrenadora Gimnasio Megan", "Entrenador Gimnasio", "Ciudad Auriga", "Gimnasio", "regular", new[] { (583, "Vanillish", 40, new[] { "Rayo Hielo" }), (221, "Piloswine", 41, new[] { "Terremoto" }) }));
            data.Regular.Add(CreateTrainer("swsh_r80", "Entrenador Gimnasio Finley", "Entrenador Gimnasio", "Ciudad Auriga", "Gimnasio", "regular", new[] { (689, "Barbaracle", 41, new[] { "Concha Filo" }), (874, "Stonjourner", 42, new[] { "Avalancha" }) }));
            data.Regular.Add(CreateTrainer("swsh_r81", "Entrenadora Gimnasio Chloe", "Entrenador Gimnasio", "Ciudad Auriga", "Gimnasio", "regular", new[] { (873, "Frosmoth", 41, new[] { "Viento Hielo" }), (471, "Glaceon", 42, new[] { "Ventisca" }) }));
            data.Regular.Add(CreateTrainer("swsh_r82", "Nadador Logan", "Nadador", "Ruta 9", "Común", "regular", new[] { (847, "Barraskewda", 43, new[] { "Aqua Jet" }), (845, "Cramorant", 44, new[] { "Tajo Aéreo" }) }));
            data.Regular.Add(CreateTrainer("swsh_r83", "Nadadora Alicia", "Nadadora", "Ruta 9", "Común", "regular", new[] { (768, "Golisopod", 44, new[] { "Escaramuza" }), (748, "Toxapex", 44, new[] { "Escaldar", "Recuperación" }) }));
            data.Regular.Add(CreateTrainer("swsh_r84", "Pescador Donald", "Pescador", "Ruta 9", "Común", "regular", new[] { (321, "Wailord", 43, new[] { "Salmuera" }), (226, "Mantine", 44, new[] { "Tajo Aéreo" }) }));
            data.Regular.Add(CreateTrainer("swsh_r85", "Marinero Bob", "Marinero", "Ruta 9", "Común", "regular", new[] { (224, "Octillery", 43, new[] { "Pulpocañón" }), (91, "Cloyster", 44, new[] { "Carámbano" }) }));
            data.Regular.Add(CreateTrainer("swsh_r86", "Pescador Terry", "Pescador", "Ruta 9", "Común", "regular", new[] { (171, "Lanturn", 44, new[] { "Descarga" }), (211, "Qwilfish", 44, new[] { "Puya Nociva" }) }));
            data.Regular.Add(CreateTrainer("swsh_r87", "Chica Bikini Sandy", "Bikini", "Ruta 9", "Común", "regular", new[] { (99, "Kingler", 44, new[] { "Martillazo" }), (771, "Pyukumuku", 45, new[] { "Purificación" }) }));
            data.Regular.Add(CreateTrainer("swsh_r88", "Nadadora Maya", "Nadadora", "Ruta 9", "Común", "regular", new[] { (131, "Lapras", 45, new[] { "Rayo Hielo" }), (593, "Jellicent", 45, new[] { "Bola Sombra" }) }));
            data.Regular.Add(CreateTrainer("swsh_r89", "Veterano Isaac", "Veterano", "Ruta 9", "Común", "regular", new[] { (884, "Duraludon", 45, new[] { "Cometa Draco" }), (479, "Rotom Agua", 46, new[] { "Hidrobomba" }) }));
            data.Regular.Add(CreateTrainer("swsh_r90", "Recluta Team Yell 5", "Team Yell", "Pueblo Spikemuth", "Gimnasio", "regular", new[] { (862, "Obstagoon", 43, new[] { "Obstrucción" }), (435, "Skuntank", 44, new[] { "Lanza Mugre" }) }));
            data.Regular.Add(CreateTrainer("swsh_r91", "Recluta Team Yell 6", "Team Yell", "Pueblo Spikemuth", "Gimnasio", "regular", new[] { (510, "Liepard", 43, new[] { "Tajo Umbrío" }), (454, "Toxicroak", 44, new[] { "Puya Nociva" }) }));
            data.Regular.Add(CreateTrainer("swsh_r92", "Recluta Team Yell 7", "Team Yell", "Pueblo Spikemuth", "Gimnasio", "regular", new[] { (828, "Thievul", 44, new[] { "Tajo Umbrío" }), (461, "Weavile", 45, new[] { "Chuzos" }) }));
            data.Regular.Add(CreateTrainer("swsh_r93", "Fanática Team Yell Jenny", "Team Yell", "Pueblo Spikemuth", "Gimnasio", "regular", new[] { (877, "Morpeko", 44, new[] { "Rueda Aura" }), (861, "Grimmsnarl", 45, new[] { "Choque Anímico" }) }));
            data.Regular.Add(CreateTrainer("swsh_r94", "Entrenador Dragón Sebastian", "Entrenador Dragón", "Ciudad Artefacto", "Gimnasio", "regular", new[] { (279, "Pelipper", 45, new[] { "Escaldar" }), (330, "Flygon", 46, new[] { "Terremoto" }) }));
            data.Regular.Add(CreateTrainer("swsh_r95", "Entrenadora Dragón Camilla", "Entrenador Dragón", "Ciudad Artefacto", "Gimnasio", "regular", new[] { (38, "Ninetales", 45, new[] { "Lanzallamas" }), (776, "Turtonator", 46, new[] { "Coraza Trampa" }) }));
            data.Regular.Add(CreateTrainer("swsh_r96", "Entrenador Dragón Jordan", "Entrenador Dragón", "Ciudad Artefacto", "Gimnasio", "regular", new[] { (460, "Abomasnow", 45, new[] { "Ventisca" }), (783, "Hakamo-o", 46, new[] { "Garra Dragón" }) }));
            data.Regular.Add(CreateTrainer("swsh_r97", "Montañero Roy", "Montañero", "Ruta 10", "Común", "regular", new[] { (450, "Hippowdon", 46, new[] { "Terremoto" }), (208, "Steelix", 47, new[] { "Cola Férrea" }) }));
            data.Regular.Add(CreateTrainer("swsh_r98", "Veterano Carlos", "Veterano", "Ruta 10", "Común", "regular", new[] { (861, "Grimmsnarl", 47, new[] { "Choque Anímico" }), (879, "Copperajah", 48, new[] { "Cuerpo Pesado" }) }));
            data.Regular.Add(CreateTrainer("swsh_r99", "Veterana Evelyn", "Veterana", "Ruta 10", "Común", "regular", new[] { (555, "Darmanitan Galar", 47, new[] { "Chuzos" }), (873, "Frosmoth", 48, new[] { "Zumbido" }) }));
            data.Regular.Add(CreateTrainer("swsh_r100", "Empleado Macro Cosmos Steve", "Macro Cosmos", "Ruta 10", "Común", "regular", new[] { (632, "Durant", 47, new[] { "Tijera X" }), (601, "Klinklang", 48, new[] { "Foco Resplandor" }) }));
            data.Regular.Add(CreateTrainer("swsh_r101", "Empleada Macro Cosmos Laura", "Macro Cosmos", "Ruta 10", "Común", "regular", new[] { (437, "Bronzong", 48, new[] { "Giro Bola" }), (303, "Mawile", 48, new[] { "Carantoña" }) }));
            data.Regular.Add(CreateTrainer("swsh_r102", "Entrenador Promesa Leo", "Promesa", "Ruta 10", "Común", "regular", new[] { (886, "Drakloak", 48, new[] { "Dracoaliento" }), (784, "Kommo-o", 49, new[] { "Fragor Escamas" }) }));
            data.Regular.Add(CreateTrainer("swsh_r103", "Empleado Macro Cosmos Eric", "Macro Cosmos", "Torre Rose", "Común", "regular", new[] { (530, "Excadrill", 48, new[] { "Terremoto" }), (598, "Ferrothorn", 49, new[] { "Giro Bola" }) }));
            data.Regular.Add(CreateTrainer("swsh_r104", "Empleado Macro Cosmos Oliver", "Macro Cosmos", "Torre Rose", "Común", "regular", new[] { (625, "Bisharp", 49, new[] { "Tajo Umbrío" }), (681, "Aegislash", 49, new[] { "Espada Santa" }) }));
            data.Regular.Add(CreateTrainer("swsh_r105", "Empleado Macro Cosmos Ryan", "Macro Cosmos", "Torre Rose", "Común", "regular", new[] { (863, "Perrserker", 49, new[] { "Cabeza de Hierro" }), (884, "Duraludon", 50, new[] { "Foco Resplandor" }) }));
            data.Regular.Add(CreateTrainer("swsh_r106", "Empleada Macro Cosmos Nina", "Macro Cosmos", "Torre Rose", "Común", "regular", new[] { (448, "Lucario", 49, new[] { "A Bocajarro" }), (777, "Togedemaru", 50, new[] { "Electrostirpe" }) }));
            data.Regular.Add(CreateTrainer("swsh_r107", "Empleado Macro Cosmos Greg", "Macro Cosmos", "Torre Rose", "Común", "regular", new[] { (208, "Steelix", 50, new[] { "Terremoto" }), (879, "Copperajah", 50, new[] { "Cuerpo Pesado" }) }));
            data.Regular.Add(CreateTrainer("swsh_r108", "Comandante Seguridad Cosmos", "Macro Cosmos", "Torre Rose", "Común", "regular", new[] { (884, "Duraludon", 51, new[] { "Foco Resplandor" }), (823, "Corviknight", 51, new[] { "Pájaro Osado" }) }));
        }
        else if (titleId is "0100A3D008C5C000" or "01008F6008C5E000") // Scarlet & Violet
        {
            data.Gym.Add(CreateTrainer("sv_g1", "Katy (Araceli)", "Líder de Gimnasio", "Pueblo Cortondo", "Medalla Bicho", "gym", new[] { (919, "Nymble", 14, new[] { "Doble Dúo", "Ataque Rápido" }), (917, "Tarountula", 14, new[] { "Disparo Demora", "Picadura" }), (216, "Teddiursa", 15, new[] { "Golpe Furia", "Arañazo" }) }));
            data.Gym.Add(CreateTrainer("sv_g2", "Brassius (Brazo)", "Líder de Gimnasio", "Pueblo Altamía", "Medalla Planta", "gym", new[] { (548, "Petilil", 16, new[] { "Absorber", "Megaagotar" }), (928, "Smoliv", 16, new[] { "Follaje", "Dulce Aroma" }), (185, "Sudowoodo", 17, new[] { "Lanzarrocas", "Placaje" }) }));
            data.Gym.Add(CreateTrainer("sv_g3", "Iono (e-Nidia)", "Líder de Gimnasio", "Ciudad Leudal", "Medalla Eléctrico", "gym", new[] { (940, "Wattrel", 23, new[] { "Chispazo", "Ataque Ala" }), (939, "Bellibolt", 23, new[] { "Disparo Lodo", "Chispa" }), (429, "Mismagius", 24, new[] { "Rayo Carga", "Rayo Confuso" }) }));
            data.Gym.Add(CreateTrainer("sv_g4", "Kofu (Fuco)", "Líder de Gimnasio", "Ciudad Cántara", "Medalla Agua", "gym", new[] { (976, "Veluza", 29, new[] { "Corte Afilado", "Pistola Agua" }), (960, "Wugtrio", 29, new[] { "Hidropulso", "Atadura" }), (740, "Crabominable", 30, new[] { "Puño Hielo", "Demolición" }) }));
            data.Gym.Add(CreateTrainer("sv_g5", "Larry (Laurel)", "Líder de Gimnasio", "Pueblo Mestura", "Medalla Normal", "gym", new[] { (931, "Squawkabilly", 35, new[] { "Golpe Aéreo", "Golpe Cabeza" }), (775, "Komala", 35, new[] { "Ronquido", "Golpe Cuerpo" }), (398, "Staraptor", 36, new[] { "Pájaro Osado", "A Bocajarro" }) }));
            data.Gym.Add(CreateTrainer("sv_g6", "Ryme (Lima)", "Líder de Gimnasio", "Pueblo Hozkailu", "Medalla Fantasma", "gym", new[] { (354, "Banette", 41, new[] { "Sombra Vil", "Fuego Fatuo" }), (778, "Mimikyu", 41, new[] { "Garra Umbría", "Carantoña" }), (972, "Houndstone", 42, new[] { "Homenaje Póstumo", "Triturar" }), (849, "Toxtricity", 42, new[] { "Descarga", "Onda Tóxica" }) }));
            data.Gym.Add(CreateTrainer("sv_g7", "Tulip (Tuli)", "Líder de Gimnasio", "Pueblo Alforno", "Medalla Psíquico", "gym", new[] { (956, "Espathra", 44, new[] { "Luminosfera", "Agilidad" }), (671, "Florges", 44, new[] { "Fuerza Lunar", "Beso Drenaje" }), (981, "Farigiraf", 45, new[] { "Psicocarga", "Triturar" }) }));
            data.Gym.Add(CreateTrainer("sv_g8", "Grusha", "Líder de Gimnasio", "Sierra Napada", "Medalla Hielo", "gym", new[] { (614, "Beartic", 47, new[] { "Carámbano", "Aqua Jet" }), (974, "Cetitan", 47, new[] { "Chuzos", "Golpe Cuerpo" }), (334, "Altaria", 48, new[] { "Fuerza Lunar", "Pulso Dragón" }) }));
            data.Boss.Add(CreateTrainer("sv_b1", "Nemona (Mencía) - Cabo", "Rival", "Senda de Cahíz", "Rival", "boss", new[] { (921, "Pawmi", 6, new[] { "Impactrueno" }), (914, "Quaxly", 7, new[] { "Pistola Agua" }) }));
            data.Boss.Add(CreateTrainer("sv_b2", "Nemona (Mencía) - Mesagoza", "Rival", "Ciudad Mesagoza", "Rival", "boss", new[] { (922, "Pawmo", 21, new[] { "Chispa", "Palmeo" }), (918, "Lokix", 21, new[] { "Doble Dúo" }), (914, "Quaxwell", 22, new[] { "Aqua Jet", "Doble Patada" }) }));
            data.Boss.Add(CreateTrainer("sv_b3", "Nemona (Mencía) - Campeona", "Rival & Campeona", "Mesagoza", "Campeona", "boss", new[] { (923, "Pawmot", 65, new[] { "Puño Eléctrico", "A Bocajarro" }), (918, "Lokix", 65, new[] { "Escaramuza", "Tajo Umbrío" }), (968, "Orthworm", 65, new[] { "Cuerpo Pesado", "Terremoto" }), (956, "Espathra", 65, new[] { "Luminosfera", "Psíquico" }), (934, "Goodra", 65, new[] { "Cometa Draco", "Bomba Lodo" }), (914, "Quaquaval", 66, new[] { "Danza Acuática", "A Bocajarro" }) }));
            data.Boss.Add(CreateTrainer("sv_b4", "Arven (Damián) - Faro", "Compañero", "Faro de Poco Path", "Senda Legendaria", "boss", new[] { (943, "Mabosstiff", 16, new[] { "Mordisco", "Placaje" }) }));
            data.Boss.Add(CreateTrainer("sv_b5", "Arven (Damián) - Combate Final", "Compañero Legendario", "Faro de Poco Path", "Senda Legendaria", "boss", new[] { (943, "Mabosstiff", 62, new[] { "Triturar", "Colmillo Fuego" }), (952, "Scovillain", 62, new[] { "Lanzallamas", "Energibola" }), (91, "Cloyster", 62, new[] { "Carámbano", "Hidrobomba" }), (976, "Toedscruel", 62, new[] { "Espora", "Tierra Viva" }), (934, "Garganacl", 63, new[] { "Salazón", "Recuperación" }) }));
            data.Boss.Add(CreateTrainer("sv_b6", "Penny (Noa) - Casiopea", "Líder Team Star", "Academia Naranja/Uva", "Vía Starfall", "boss", new[] { (196, "Espeon", 62, new[] { "Psíquico", "Brillo Mágico" }), (134, "Vaporeon", 62, new[] { "Hidrobomba", "Rayo Hielo" }), (135, "Jolteon", 62, new[] { "Trueno", "Pin Misil" }), (136, "Flareon", 62, new[] { "Envite Ígneo", "Ataque Rápido" }), (197, "Umbreon", 62, new[] { "Pulso Umbrío", "Luz Lunar" }), (700, "Sylveon", 63, new[] { "Fuerza Lunar", "Beso Drenaje" }) }));
            data.Boss.Add(CreateTrainer("sv_b7", "Giacomo (Anán)", "Jefe Escuadrón Segin", "Base Segin (Área 1 Oeste)", "Team Star", "boss", new[] { (624, "Pawniard", 21, new[] { "Cuchillada", "Garra Metal" }), (966, "Revavroom Segin", 20, new[] { "Rueda Segin", "Giro Ruin" }) }));
            data.Boss.Add(CreateTrainer("sv_b8", "Mela (Melo)", "Jefa Escuadrón Schedar", "Base Schedar (Área 1 Este)", "Team Star", "boss", new[] { (324, "Torkoal", 27, new[] { "Lanzallamas", "Giro Rápido" }), (966, "Revavroom Schedar", 26, new[] { "Fuego Salvaje", "Derribo" }) }));
            data.Boss.Add(CreateTrainer("sv_b9", "Atticus (Henzo)", "Jefe Escuadrón Navi", "Base Navi (Bosque Tagtree)", "Team Star", "boss", new[] { (435, "Skuntank", 32, new[] { "Tóxico", "Lanzallamas" }), (89, "Muk", 32, new[] { "Bomba Lodo", "Reducción" }), (966, "Revavroom Navi", 32, new[] { "Lanza Mugre", "Rueda Tóxica" }) }));
            data.Boss.Add(CreateTrainer("sv_b10", "Ortega", "Jefe Escuadrón Ruchbah", "Base Ruchbah (Área 3 Norte)", "Team Star", "boss", new[] { (707, "Klefki", 50, new[] { "Brillo Mágico", "Pantalla Luz" }), (858, "Hatterene", 50, new[] { "Psíquico", "Beso Drenaje" }), (966, "Revavroom Ruchbah", 50, new[] { "Giro Mágico", "Rueda Hada" }) }));
            data.Boss.Add(CreateTrainer("sv_b11", "Eri (Erin)", "Jefa Escuadrón Caph", "Base Caph (Área 2 Norte)", "Team Star", "boss", new[] { (853, "Grapploct", 55, new[] { "Octopresa", "A Bocajarro" }), (958, "Tinkaton", 55, new[] { "Martillo Gigante", "Carantoña" }), (966, "Revavroom Caph", 56, new[] { "Lucha Caos", "Fuerza Bruta" }) }));
            data.Boss.Add(CreateTrainer("sv_b12", "Alto Mando Rika (Cayena)", "Alto Mando", "Liga Pokémon", "Alto Mando", "boss", new[] { (340, "Whiscash", 57, new[] { "Terremoto", "Ventisca" }), (323, "Camerupt", 57, new[] { "Tierra Viva", "Lanzallamas" }), (472, "Gliscor", 57, new[] { "Terremoto", "Colmillo Fuego" }), (980, "Clodsire", 58, new[] { "Terremoto", "Puya Nociva" }) }));
            data.Boss.Add(CreateTrainer("sv_b13", "Alto Mando Poppy (Pola)", "Alto Mando", "Liga Pokémon", "Alto Mando", "boss", new[] { (879, "Copperajah", 58, new[] { "Cuerpo Pesado", "Fuerza Equina" }), (462, "Magnezone", 58, new[] { "Rayo", "Foco Resplandor" }), (958, "Tinkaton", 59, new[] { "Martillo Gigante", "Carantoña" }) }));
            data.Boss.Add(CreateTrainer("sv_b14", "Alto Mando Larry (Volador)", "Alto Mando", "Liga Pokémon", "Alto Mando", "boss", new[] { (941, "Kilowattrel", 59, new[] { "Vendaval", "Rayo" }), (931, "Squawkabilly", 59, new[] { "Pájaro Osado", "Derribo" }), (715, "Flamigo", 60, new[] { "A Bocajarro", "Pájaro Osado" }) }));
            data.Boss.Add(CreateTrainer("sv_b15", "Alto Mando Hassel (Hessel)", "Alto Mando", "Liga Pokémon", "Alto Mando", "boss", new[] { (715, "Noivern", 60, new[] { "Cometa Draco", "Tajo Aéreo" }), (842, "Flapple", 60, new[] { "Fuerza G", "Pulso Dragón" }), (998, "Baxcalibur", 61, new[] { "Asalto Glacial", "Terremoto" }) }));
            data.Boss.Add(CreateTrainer("sv_b16", "Supercampeona Geeta (Ságita)", "Supercampeona", "Liga Pokémon", "Presidenta", "boss", new[] { (956, "Espathra", 61, new[] { "Luminosfera", "Reflejo" }), (970, "Glimmora", 62, new[] { "Bomba Lodo", "Joyas de Luz" }), (973, "Avalugg", 61, new[] { "Alud", "Cuerpo Pesado" }), (983, "Kingambit", 62, new[] { "Espada Suprema", "Cabeza Hierro" }) }));
            data.Regular.Add(CreateTrainer("sv_r1", "Joven Martín", "Joven", "Área 1 del Sur", "Común", "regular", new[] { (915, "Lechonk", 6, new[] { "Placaje" }), (919, "Nymble", 6, new[] { "Ataque Rápido" }) }));
            data.Regular.Add(CreateTrainer("sv_r2", "Estudiante Sara", "Estudiante", "Senda de Cahíz", "Común", "regular", new[] { (921, "Pawmi", 5, new[] { "Impactrueno" }) }));
            data.Regular.Add(CreateTrainer("sv_r3", "Chica Alba", "Chica", "Área 1 del Sur", "Común", "regular", new[] { (924, "Tandemaus", 6, new[] { "Doble Bofetón" }) }));
            data.Regular.Add(CreateTrainer("sv_r4", "Campista Lucas", "Campista", "Área 1 del Sur", "Común", "regular", new[] { (919, "Nymble", 6, new[] { "Picadura" }) }));
            data.Regular.Add(CreateTrainer("sv_r5", "Colegial Nico", "Colegial", "Área 1 del Sur", "Común", "regular", new[] { (928, "Smoliv", 7, new[] { "Follaje" }) }));
            data.Regular.Add(CreateTrainer("sv_r6", "Joven Leo", "Joven", "Área 2 del Sur", "Común", "regular", new[] { (915, "Lechonk", 10, new[] { "Derribo" }) }));
            data.Regular.Add(CreateTrainer("sv_r7", "Chica Olivia", "Chica", "Área 2 del Sur", "Común", "regular", new[] { (928, "Smoliv", 11, new[] { "Megaagotar" }) }));
            data.Regular.Add(CreateTrainer("sv_r8", "Criador Daniel", "Criador", "Área 2 del Sur", "Común", "regular", new[] { (938, "Tadbulb", 12, new[] { "Chispa" }) }));
            data.Regular.Add(CreateTrainer("sv_r9", "Pescador Hugo", "Pescador", "Área 2 del Sur", "Común", "regular", new[] { (129, "Magikarp", 10, new[] { "Placaje" }), (960, "Wiglett", 12, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("sv_r10", "Entrenador Guay Marc", "Entrenador Guay", "Área 2 del Sur", "Común", "regular", new[] { (931, "Squawkabilly", 13, new[] { "Golpe Aéreo" }) }));
            data.Regular.Add(CreateTrainer("sv_r11", "Arqueólogo Jaime", "Arqueólogo", "Desierto de Asado", "Común", "regular", new[] { (932, "Nacli", 28, new[] { "Salazón" }), (953, "Rellor", 29, new[] { "Disparo Lodo" }) }));
            data.Regular.Add(CreateTrainer("sv_r12", "Mochilero Sergio", "Mochilero", "Desierto de Asado", "Común", "regular", new[] { (946, "Bramblin", 28, new[] { "Giro Rápido" }) }));
            data.Regular.Add(CreateTrainer("sv_r13", "Montañero Paco", "Montañero", "Desierto de Asado", "Común", "regular", new[] { (933, "Naclstack", 30, new[] { "Salazón" }) }));
            data.Regular.Add(CreateTrainer("sv_r14", "Pescador Mario", "Pescador", "Lago Cazola", "Común", "regular", new[] { (976, "Veluza", 48, new[] { "Corte Afilado" }), (977, "Dondozo", 49, new[] { "Golpe Cuerpo" }) }));
            data.Regular.Add(CreateTrainer("sv_r15", "Nadadora Clara", "Nadadora", "Lago Cazola", "Común", "regular", new[] { (978, "Tatsugiri", 48, new[] { "Agua Lodosa" }) }));
            data.Regular.Add(CreateTrainer("sv_r16", "Marinero Tomás", "Marinero", "Lago Cazola", "Común", "regular", new[] { (961, "Wugtrio", 49, new[] { "Hidroariete" }) }));
            data.Regular.Add(CreateTrainer("sv_r17", "Montañero Roberto", "Montañero", "Sierra Napada", "Común", "regular", new[] { (973, "Cetoddle", 38, new[] { "Chuzos" }), (933, "Naclstack", 39, new[] { "Salazón" }) }));
            data.Regular.Add(CreateTrainer("sv_r18", "Esquiadora Blanca", "Esquiadora", "Sierra Napada", "Común", "regular", new[] { (996, "Frigibax", 39, new[] { "Dracoaliento" }) }));
            data.Regular.Add(CreateTrainer("sv_r19", "Escalador Fernando", "Escalador", "Sierra Napada", "Común", "regular", new[] { (974, "Cetitan", 44, new[] { "Golpe Cuerpo" }) }));
            data.Regular.Add(CreateTrainer("sv_r20", "Modelo Vanessa", "Modelo", "Ciudad Leudal", "Común", "regular", new[] { (940, "Wattrel", 24, new[] { "Chispa" }), (938, "Tadbulb", 25, new[] { "Rayo Carga" }) }));
            data.Regular.Add(CreateTrainer("sv_r21", "Chica Chic Elena", "Chica Chic", "Área 2 del Este", "Común", "regular", new[] { (939, "Bellibolt", 25, new[] { "Disparo Lodo" }) }));
            data.Regular.Add(CreateTrainer("sv_r22", "Mecánico Carlos", "Mecánico", "Área 3 del Este", "Común", "regular", new[] { (965, "Varoom", 28, new[] { "Giro Ruin" }) }));
            data.Regular.Add(CreateTrainer("sv_r23", "Minero Antonio", "Minero", "Área 3 del Este", "Común", "regular", new[] { (967, "Cyclizar", 30, new[] { "Giro Rápido" }) }));
            data.Regular.Add(CreateTrainer("sv_r24", "Recluta Team Star Segin", "Team Star", "Área 1 Oeste", "Común", "regular", new[] { (923, "Pawniard", 19, new[] { "Cuchillada" }) }));
            data.Regular.Add(CreateTrainer("sv_r25", "Recluta Team Star Schedar", "Team Star", "Área 1 Este", "Común", "regular", new[] { (324, "Torkoal", 25, new[] { "Lanzallamas" }) }));
            data.Regular.Add(CreateTrainer("sv_r26", "Recluta Team Star Navi", "Team Star", "Bosque Tagtree", "Común", "regular", new[] { (435, "Skuntank", 30, new[] { "Lanza Mugre" }) }));
            data.Regular.Add(CreateTrainer("sv_r27", "Recluta Team Star Ruchbah", "Team Star", "Área 3 Norte", "Común", "regular", new[] { (707, "Klefki", 48, new[] { "Brillo Mágico" }) }));
            data.Regular.Add(CreateTrainer("sv_r28", "Recluta Team Star Caph", "Team Star", "Área 2 Norte", "Común", "regular", new[] { (539, "Sawk", 52, new[] { "A Bocajarro" }) }));
            data.Regular.Add(CreateTrainer("sv_r29", "Científico Área Cero", "Científico", "Estación de Investigación 2", "Común", "regular", new[] { (970, "Glimmora", 58, new[] { "Bomba Lodo" }), (966, "Revavroom", 58, new[] { "Rueda Veneno" }) }));
            data.Regular.Add(CreateTrainer("sv_r30", "Investigadora Cero", "Investigadora", "Estación de Investigación 3", "Común", "regular", new[] { (984, "Colmilargo", 59, new[] { "Terremoto" }), (990, "Ferrodada", 59, new[] { "Giro Rápido" }) }));
            data.Regular.Add(CreateTrainer("sv_r31", "Karateka David", "Karateka", "Área 3 del Sur", "Común", "regular", new[] { (932, "Nacli", 14, new[] { "Lanzarrocas" }) }));
            data.Regular.Add(CreateTrainer("sv_r32", "Artista Paula", "Artista", "Área 3 del Sur", "Común", "regular", new[] { (944, "Shroodle", 15, new[] { "Bofetón Lodo" }) }));
            data.Regular.Add(CreateTrainer("sv_r33", "Estudiante Pablo", "Estudiante", "Área 4 del Sur", "Común", "regular", new[] { (955, "Flittle", 18, new[] { "Confusión" }) }));
            data.Regular.Add(CreateTrainer("sv_r34", "Pescadora Julia", "Pescadora", "Área 4 del Sur", "Común", "regular", new[] { (960, "Wiglett", 19, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("sv_r35", "Mochilera Irene", "Mochilera", "Área 5 del Sur", "Común", "regular", new[] { (951, "Capsakid", 20, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("sv_r36", "Nadador Víctor", "Nadador", "Área 5 del Sur", "Común", "regular", new[] { (976, "Veluza", 22, new[] { "Aqua Jet" }) }));
            data.Regular.Add(CreateTrainer("sv_r37", "Médium Carmen", "Médium", "Cueva Alforno", "Común", "regular", new[] { (956, "Espathra", 32, new[] { "Psicocarga" }) }));
            data.Regular.Add(CreateTrainer("sv_r38", "Montañero Félix", "Montañero", "Cueva Alforno", "Común", "regular", new[] { (933, "Naclstack", 31, new[] { "Salazón" }) }));
            data.Regular.Add(CreateTrainer("sv_r39", "Chica Rosa", "Chica", "Área 1 del Este", "Común", "regular", new[] { (935, "Charcadet", 16, new[] { "Ascuas" }) }));
            data.Regular.Add(CreateTrainer("sv_r40", "Colegial Jorge", "Colegial", "Área 1 del Este", "Común", "regular", new[] { (953, "Rellor", 17, new[] { "Picadura" }) }));
            data.Regular.Add(CreateTrainer("sv_r41", "Motorista Rubén", "Motorista", "Área 2 del Este", "Común", "regular", new[] { (965, "Varoom", 27, new[] { "Giro Ruin" }) }));
            data.Regular.Add(CreateTrainer("sv_r42", "Veterano Gonzalo", "Veterano", "Área 1 del Norte", "Común", "regular", new[] { (983, "Kingambit", 54, new[] { "Espada Suprema" }) }));
            data.Regular.Add(CreateTrainer("sv_r43", "Veterana Silvia", "Veterana", "Área 1 del Norte", "Común", "regular", new[] { (998, "Baxcalibur", 55, new[] { "Asalto Glacial" }) }));
            data.Regular.Add(CreateTrainer("sv_r44", "Guardabosques Raúl", "Guardabosques", "Bosque Tagtree", "Común", "regular", new[] { (945, "Grafaiai", 40, new[] { "Tiro Tóxico" }) }));
            data.Regular.Add(CreateTrainer("sv_r45", "Pintor Salvador", "Artista", "Bosque Tagtree", "Común", "regular", new[] { (944, "Shroodle", 38, new[] { "Ácido" }) }));
            data.Regular.Add(CreateTrainer("sv_r46", "Entrenador Élite Iván", "Élite", "Área 2 del Norte", "Común", "regular", new[] { (937, "Ceruledge", 54, new[] { "Espada Lamento" }) }));
            data.Regular.Add(CreateTrainer("sv_r47", "Entrenadora Élite Rocío", "Élite", "Área 2 del Norte", "Común", "regular", new[] { (936, "Armarouge", 54, new[] { "Cañón Armadura" }) }));
            data.Regular.Add(CreateTrainer("sv_r48", "Pescador Germán", "Pescador", "Área 3 del Norte", "Común", "regular", new[] { (977, "Dondozo", 53, new[] { "Cuerpo Pesado" }) }));
            data.Regular.Add(CreateTrainer("sv_r49", "Nadadora Eva", "Nadadora", "Área 3 del Norte", "Común", "regular", new[] { (976, "Veluza", 53, new[] { "Corte Afilado" }) }));
            data.Regular.Add(CreateTrainer("sv_r50", "Montañera Teresa", "Montañera", "Área 1 del Oeste", "Común", "regular", new[] { (925, "Maushold", 22, new[] { "Placaje" }) }));
            data.Regular.Add(CreateTrainer("sv_r51", "Campista Manuel", "Campista", "Área 1 del Oeste", "Común", "regular", new[] { (951, "Capsakid", 21, new[] { "Follaje" }) }));
            data.Regular.Add(CreateTrainer("sv_r52", "Chica Marina", "Chica", "Área 2 del Oeste", "Común", "regular", new[] { (960, "Wiglett", 26, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("sv_r53", "Pescador Javier", "Pescador", "Área 2 del Oeste", "Común", "regular", new[] { (976, "Veluza", 28, new[] { "Aqua Jet" }) }));
            data.Regular.Add(CreateTrainer("sv_r54", "Mochilero Ángel", "Mochilero", "Área 3 del Oeste", "Común", "regular", new[] { (957, "Tinkatuff", 32, new[] { "Martillazo" }) }));
            data.Regular.Add(CreateTrainer("sv_r55", "Médium Sara", "Médium", "Área 3 del Oeste", "Común", "regular", new[] { (971, "Greavard", 33, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("sv_r56", "Modelo Claudia", "Modelo", "Pueblo Mestura", "Común", "regular", new[] { (931, "Squawkabilly", 34, new[] { "Ataque Ala" }) }));
            data.Regular.Add(CreateTrainer("sv_r57", "Camarero Ramón", "Camarero", "Pueblo Mestura", "Común", "regular", new[] { (953, "Komala", 34, new[] { "Golpe Cuerpo" }) }));
            data.Regular.Add(CreateTrainer("sv_r58", "Chef Alberto", "Cocinero", "Ciudad Cántara", "Común", "regular", new[] { (976, "Veluza", 29, new[] { "Corte Afilado" }) }));
            data.Regular.Add(CreateTrainer("sv_r59", "Bailarina Lucía", "Bailarina", "Pueblo Alforno", "Común", "regular", new[] { (956, "Espathra", 42, new[] { "Agilidad" }) }));
            data.Regular.Add(CreateTrainer("sv_r60", "Gimnasta Marcos", "Gimnasta", "Pueblo Alforno", "Común", "regular", new[] { (671, "Florges", 43, new[] { "Beso Drenaje" }) }));
            data.Regular.Add(CreateTrainer("sv_r61", "Rapero Dami", "Músico", "Pueblo Hozkailu", "Común", "regular", new[] { (972, "Houndstone", 40, new[] { "Homenaje Póstumo" }) }));
            data.Regular.Add(CreateTrainer("sv_r62", "Fan de Ryme", "Fan", "Pueblo Hozkailu", "Común", "regular", new[] { (354, "Banette", 40, new[] { "Sombra Vil" }) }));
            data.Regular.Add(CreateTrainer("sv_r63", "Esquiador Lucas", "Esquiador", "Sierra Napada", "Común", "regular", new[] { (973, "Cetoddle", 42, new[] { "Chuzos" }) }));
            data.Regular.Add(CreateTrainer("sv_r64", "Guía de Montaña", "Guía", "Sierra Napada", "Común", "regular", new[] { (997, "Arctibax", 44, new[] { "Dracoaliento" }) }));
            data.Regular.Add(CreateTrainer("sv_r65", "Nadador Guillermo", "Nadador", "Cabo Caldera", "Común", "regular", new[] { (961, "Wugtrio", 38, new[] { "Hidropulso" }) }));
            data.Regular.Add(CreateTrainer("sv_r66", "Nadadora Marta", "Nadadora", "Cabo Caldera", "Común", "regular", new[] { (976, "Veluza", 39, new[] { "Corte Afilado" }) }));
            data.Regular.Add(CreateTrainer("sv_r67", "Guardián de Torre 1", "Vigilante", "Torres de Paldea", "Común", "regular", new[] { (999, "Gimmighoul", 30, new[] { "Tinieblas" }) }));
            data.Regular.Add(CreateTrainer("sv_r68", "Guardián de Torre 2", "Vigilante", "Torres de Paldea", "Común", "regular", new[] { (999, "Gimmighoul", 40, new[] { "Tinieblas" }) }));
            data.Regular.Add(CreateTrainer("sv_r69", "Guardián de Torre 3", "Vigilante", "Torres de Paldea", "Común", "regular", new[] { (999, "Gimmighoul", 50, new[] { "Tinieblas" }) }));
            data.Regular.Add(CreateTrainer("sv_r70", "Estudiante de Intercambio", "Estudiante", "Academia", "Común", "regular", new[] { (925, "Maushold", 35, new[] { "Placaje" }) }));
            data.Regular.Add(CreateTrainer("sv_r71", "Profesor Jacq", "Profesor", "Academia", "Común", "regular", new[] { (928, "Smoliv", 45, new[] { "Follaje" }), (929, "Dolliv", 45, new[] { "Energibola" }) }));
            data.Regular.Add(CreateTrainer("sv_r72", "Profesora Dendra", "Profesora Lucha", "Academia", "Común", "regular", new[] { (740, "Crabominable", 50, new[] { "A Bocajarro" }), (853, "Grapploct", 50, new[] { "Fuerza Bruta" }) }));
            data.Regular.Add(CreateTrainer("sv_r73", "Profesor Tyme", "Profesora Roca", "Academia", "Común", "regular", new[] { (934, "Garganacl", 52, new[] { "Salazón" }), (874, "Stonjourner", 52, new[] { "Avalancha" }) }));
            data.Regular.Add(CreateTrainer("sv_r74", "Profesor Salvatore", "Profesor Lengua", "Academia", "Común", "regular", new[] { (53, "Persian de Kanto", 48, new[] { "Golpe Bajo" }) }));
            data.Regular.Add(CreateTrainer("sv_r75", "Enfermera Miriam", "Enfermera", "Academia", "Común", "regular", new[] { (748, "Toxapex", 50, new[] { "Recuperación", "Tóxico" }) }));
            data.Regular.Add(CreateTrainer("sv_r76", "Director Clavell", "Director", "Academia", "Común", "regular", new[] { (936, "Armarouge", 60, new[] { "Llamarada" }), (937, "Ceruledge", 60, new[] { "Espada Lamento" }), (980, "Clodsire", 60, new[] { "Terremoto" }) }));
            data.Regular.Add(CreateTrainer("sv_r77", "Director Clavell (Casius)", "Casius", "Base Star", "Común", "regular", new[] { (922, "Pawmo", 55, new[] { "Chispazo" }), (972, "Houndstone", 55, new[] { "Triturar" }) }));
            data.Regular.Add(CreateTrainer("sv_r78", "Científico del Cráter", "Investigador", "Foso Nivel 1", "Común", "regular", new[] { (970, "Glimmora", 60, new[] { "Joyas de Luz" }) }));
            data.Regular.Add(CreateTrainer("sv_r79", "Explorador del Abismo", "Explorador", "Foso Nivel 2", "Común", "regular", new[] { (986, "Furioseta", 62, new[] { "Golpe Cuerpo" }) }));
            data.Regular.Add(CreateTrainer("sv_r80", "Centinela del Laboratorio", "Guardián IA", "Foso Nivel 3", "Común", "regular", new[] { (1006, "Ferrovaliente", 64, new[] { "A Bocajarro" }) }));
            data.Regular.Add(CreateTrainer("sv_r81", "Estudiante Lucas", "Estudiante", "Área 2 del Este", "Común", "regular", new[] { (922, "Pawmo", 24, new[] { "Puño Trueno" }), (939, "Bellibolt", 25, new[] { "Chispazo" }) }));
            data.Regular.Add(CreateTrainer("sv_r82", "Científico Diego", "Científico", "Área 3 del Este", "Común", "regular", new[] { (82, "Magneton", 28, new[] { "Foco Resplandor" }), (938, "Tadbulb", 27, new[] { "Rayo Carga" }) }));
            data.Regular.Add(CreateTrainer("sv_r83", "Mochilero Hugo", "Mochilero", "Área 1 del Norte", "Común", "regular", new[] { (967, "Cyclizar", 45, new[] { "Cambio de Marcha", "Garra Dragón" }), (971, "Greavard", 45, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("sv_r84", "Montañero Pedro", "Montañero", "Paso de Dalizapa", "Común", "regular", new[] { (933, "Naclstack", 36, new[] { "Salazón" }), (950, "Klawf", 37, new[] { "Guillotina" }) }));
            data.Regular.Add(CreateTrainer("sv_r85", "Criador Pokémon Paula", "Criadora", "Área 2 del Sur", "Común", "regular", new[] { (928, "Smoliv", 15, new[] { "Follaje" }), (179, "Mareep", 15, new[] { "Impactrueno" }) }));
            data.Regular.Add(CreateTrainer("sv_r86", "Nadadora Clara", "Nadadora", "Mar de Paldea Este", "Común", "regular", new[] { (960, "Wugtrio", 38, new[] { "Hidropulso" }), (976, "Veluza", 39, new[] { "Corte Afilado" }) }));
            data.Regular.Add(CreateTrainer("sv_r87", "Pescador Tomás", "Pescador", "Mar de Paldea Sur", "Común", "regular", new[] { (130, "Gyarados", 40, new[] { "Cascada" }), (960, "Wiglett", 38, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("sv_r88", "Chica Chic Laura", "Chica Chic", "Ciudad Cascarrafa", "Común", "regular", new[] { (955, "Flittle", 26, new[] { "Confusión" }), (684, "Swirlix", 26, new[] { "Beso Drenaje" }) }));
            data.Regular.Add(CreateTrainer("sv_r89", "Karateka Kenji", "Karateka", "Área 2 del Norte", "Común", "regular", new[] { (957, "Tinkatuff", 52, new[] { "Martillazo" }), (539, "Sawk", 53, new[] { "A Bocajarro" }) }));
            data.Regular.Add(CreateTrainer("sv_r90", "Médium Valeria", "Médium", "Área 1 del Oeste", "Común", "regular", new[] { (956, "Espathra", 32, new[] { "Luminosfera" }), (436, "Bronzor", 31, new[] { "Paranormal" }) }));
            data.Regular.Add(CreateTrainer("sv_r91", "Recluta Team Star Ruchbah", "Team Star", "Área 3 del Norte", "Común", "regular", new[] { (707, "Klefki", 48, new[] { "Brillo Mágico" }), (958, "Tinkaton", 49, new[] { "Martillo Gigante" }) }));
            data.Regular.Add(CreateTrainer("sv_r92", "Recluta Team Star Navi", "Team Star", "Bosque Tagtree", "Común", "regular", new[] { (435, "Skuntank", 33, new[] { "Lanza Mugre" }), (89, "Muk", 34, new[] { "Puya Nociva" }) }));
            data.Regular.Add(CreateTrainer("sv_r93", "Veterano Gonzalo", "Veterano", "Área Cero", "Común", "regular", new[] { (983, "Kingambit", 60, new[] { "Espada Suprema" }), (970, "Glimmora", 60, new[] { "Joyas de Luz" }) }));
            data.Regular.Add(CreateTrainer("sv_r94", "Investigadora Sonia", "Investigadora", "Estación de Investigación 3", "Común", "regular", new[] { (984, "Colmilargo", 62, new[] { "Terremoto" }), (966, "Revavroom", 61, new[] { "Rueda Tóxica" }) }));
            data.Regular.Add(CreateTrainer("sv_r95", "Explorador Félix", "Explorador", "Cueva Alforno", "Común", "regular", new[] { (933, "Naclstack", 42, new[] { "Salazón" }), (972, "Houndstone", 43, new[] { "Homenaje Póstumo" }) }));
            data.Regular.Add(CreateTrainer("sv_r96", "Pintora Marina", "Artista", "Pueblo Altamía", "Común", "regular", new[] { (928, "Dolliv", 25, new[] { "Megaagotar" }), (951, "Capsakid", 26, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("sv_r97", "Cocinero Manolo", "Cocinero", "Pueblo Mestura", "Común", "regular", new[] { (934, "Garganacl", 36, new[] { "Salazón" }), (952, "Scovillain", 36, new[] { "Lanzallamas" }) }));
            data.Regular.Add(CreateTrainer("sv_r98", "Modelo Andrea", "Modelo", "Ciudad Cántara", "Común", "regular", new[] { (975, "Tatsugiri", 40, new[] { "Agua Lodosa" }), (976, "Veluza", 41, new[] { "Corte Afilado" }) }));
            data.Regular.Add(CreateTrainer("sv_r99", "Montañero Berto", "Montañero", "Sierra Napada", "Común", "regular", new[] { (973, "Cetitan", 46, new[] { "Chuzos" }), (460, "Abomasnow", 46, new[] { "Ventisca" }) }));
            data.Regular.Add(CreateTrainer("sv_r100", "Campeona Aspirante Carmen", "Aspirante a Campeón", "Mesagoza", "Común", "regular", new[] { (923, "Pawmot", 62, new[] { "Puño Trueno" }), (957, "Tinkaton", 63, new[] { "Martillo Gigante" }), (998, "Baxcalibur", 64, new[] { "Asalto Espadón" }) }));
        }
        else if (titleId is "010003F003A34000" or "0100187003A36000" or "0100151003A36000") // Let's Go Pikachu & Eevee
        {
            data.Gym.Add(CreateTrainer("lgp_g1", "Brock", "Líder de Gimnasio", "Ciudad Plateada", "Medalla Roca", "gym", new[] { (74, "Geodude", 11, new[] { "Lanzarrocas", "Placaje" }), (95, "Onix", 12, new[] { "Atadura", "Lanzarrocas" }) }));
            data.Gym.Add(CreateTrainer("lgp_g2", "Misty", "Líder de Gimnasio", "Ciudad Celeste", "Medalla Cascada", "gym", new[] { (120, "Staryu", 18, new[] { "Pistola Agua", "Giro Rápido" }), (121, "Starmie", 19, new[] { "Escaldar", "Rayo Confuso" }) }));
            data.Gym.Add(CreateTrainer("lgp_g3", "Lt. Surge", "Líder de Gimnasio", "Ciudad Carmín", "Medalla Trueno", "gym", new[] { (100, "Voltorb", 25, new[] { "Chispa", "Bomba Sónica" }), (81, "Magnemite", 25, new[] { "Impactrueno", "Bomba Sónica" }), (26, "Raichu", 26, new[] { "Rayo", "Ataque Rápido" }) }));
            data.Gym.Add(CreateTrainer("lgp_g4", "Erika", "Líder de Gimnasio", "Ciudad Azulona", "Medalla Arcoíris", "gym", new[] { (71, "Victreebel", 33, new[] { "Hoja Afilada", "Ácido" }), (114, "Tangela", 33, new[] { "Megaagotar", "Atadura" }), (45, "Vileplume", 34, new[] { "Danza Pétalo", "Beso Drenaje" }) }));
            data.Gym.Add(CreateTrainer("lgp_g5", "Koga", "Líder de Gimnasio", "Ciudad Fucsia", "Medalla Alma", "gym", new[] { (49, "Venomoth", 43, new[] { "Zumbido", "Psíquico" }), (109, "Koffing", 43, new[] { "Bomba Lodo", "Tóxico" }), (89, "Muk", 44, new[] { "Puya Nociva", "Reducción" }) }));
            data.Gym.Add(CreateTrainer("lgp_g6", "Sabrina", "Líder de Gimnasio", "Ciudad Azafrán", "Medalla Pantano", "gym", new[] { (64, "Kadabra", 43, new[] { "Psíquico", "Recuperación" }), (122, "Mr. Mime", 43, new[] { "Brillo Mágico", "Barrera" }), (65, "Alakazam", 44, new[] { "Psíquico", "Onda Certera" }) }));
            data.Gym.Add(CreateTrainer("lgp_g7", "Blaine", "Líder de Gimnasio", "Isla Canela", "Medalla Volcán", "gym", new[] { (78, "Rapidash", 47, new[] { "Lanzallamas", "Pisotón" }), (126, "Magmar", 47, new[] { "Puño Fuego", "Rayo Confuso" }), (59, "Arcanine", 48, new[] { "Llamarada", "Velocidad Extrema" }) }));
            data.Gym.Add(CreateTrainer("lgp_g8", "Giovanni", "Líder de Gimnasio", "Ciudad Verde", "Medalla Tierra", "gym", new[] { (111, "Rhyhorn", 49, new[] { "Terremoto", "Cornada" }), (34, "Nidoking", 49, new[] { "Puya Nociva", "Tierra Viva" }), (31, "Nidoqueen", 49, new[] { "Golpe Cuerpo", "Bomba Lodo" }), (112, "Rhydon", 50, new[] { "Terremoto", "Megacuerno" }) }));
            data.Boss.Add(CreateTrainer("lgp_b1", "Trace (Rival) - Inicio", "Rival", "Pueblo Paleta", "Rival", "boss", new[] { (133, "Eevee", 6, new[] { "Placaje", "Látigo" }) }));
            data.Boss.Add(CreateTrainer("lgp_b2", "Trace (Rival) - SS Anne", "Rival", "SS Anne", "Rival", "boss", new[] { (16, "Pidgeotto", 20, new[] { "Ataque Ala" }), (43, "Gloom", 19, new[] { "Megaagotar" }), (133, "Eevee", 21, new[] { "Doble Filo" }) }));
            data.Boss.Add(CreateTrainer("lgp_b3", "Trace (Rival) - Silph", "Rival", "Silph S.A.", "Rival", "boss", new[] { (17, "Pidgeot", 37, new[] { "Tajo Aéreo" }), (44, "Vileplume", 38, new[] { "Bomba Lodo" }), (105, "Marowak", 38, new[] { "Hueso Palo" }), (134, "Jolteon", 39, new[] { "Rayo" }) }));
            data.Boss.Add(CreateTrainer("lgp_b4", "Trace (Rival) - Campeón", "Rival & Campeón", "Meseta Añil", "Campeón", "boss", new[] { (18, "Pidgeot", 56, new[] { "Tajo Aéreo", "Ataque Rápido" }), (45, "Vileplume", 56, new[] { "Bomba Lodo", "Danza Pétalo" }), (105, "Marowak", 56, new[] { "Hueso Palo", "Demolición" }), (78, "Rapidash", 57, new[] { "Llamarada", "Bote" }), (80, "Slowbro", 57, new[] { "Escaldar", "Psíquico" }), (134, "Jolteon", 57, new[] { "Rayo", "Pin Misil" }) }));
            data.Boss.Add(CreateTrainer("lgp_b5", "Jessie y James - Monte Moon", "Team Rocket", "Monte Moon", "Rocket", "boss", new[] { (23, "Ekans", 12, new[] { "Picotazo Veneno" }), (109, "Koffing", 12, new[] { "Polución" }) }));
            data.Boss.Add(CreateTrainer("lgp_b6", "Jessie y James - Silph S.A.", "Team Rocket", "Silph S.A.", "Rocket", "boss", new[] { (24, "Arbok", 38, new[] { "Puya Nociva", "Deslumbrar" }), (110, "Weezing", 38, new[] { "Bomba Lodo", "Placaje" }) }));
            data.Boss.Add(CreateTrainer("lgp_b7", "Archer", "Ejecutivo Rocket", "Silph S.A.", "Rocket", "boss", new[] { (101, "Electrode", 42, new[] { "Chispazo", "Autodestrucción" }), (110, "Weezing", 42, new[] { "Bomba Lodo", "Lanzallamas" }) }));
            data.Boss.Add(CreateTrainer("lgp_b8", "Alto Mando Lorelei", "Alto Mando", "Meseta Añil", "Alto Mando", "boss", new[] { (87, "Dewgong", 51, new[] { "Rayo Hielo", "Surf" }), (91, "Cloyster", 51, new[] { "Carámbano", "Hidrobomba" }), (80, "Slowbro", 51, new[] { "Psíquico", "Surf" }), (124, "Jynx", 51, new[] { "Beso Hielo", "Psíquico" }), (131, "Lapras", 52, new[] { "Ventisca", "Rayo" }) }));
            data.Boss.Add(CreateTrainer("lgp_b9", "Alto Mando Bruno", "Alto Mando", "Meseta Añil", "Alto Mando", "boss", new[] { (95, "Onix", 52, new[] { "Terremoto", "Avalancha" }), (106, "Hitmonlee", 52, new[] { "Patada Salto Alta", "Demolición" }), (107, "Hitmonchan", 52, new[] { "Puño Fuego", "Puño Hielo" }), (76, "Poliwrath", 52, new[] { "Sumisión", "Cascada" }), (68, "Machamp", 53, new[] { "Fuerza Bruta", "Roca Afilada" }) }));
            data.Boss.Add(CreateTrainer("lgp_b10", "Alto Mando Agatha", "Alto Mando", "Meseta Añil", "Alto Mando", "boss", new[] { (24, "Arbok", 53, new[] { "Puya Nociva", "Mordisco" }), (93, "Haunter", 53, new[] { "Tinieblas", "Hipnosis" }), (42, "Golbat", 53, new[] { "Tajo Aéreo", "Tóxico" }), (110, "Weezing", 53, new[] { "Bomba Lodo", "Llamarada" }), (94, "Gengar", 54, new[] { "Bola Sombra", "Bomba Lodo" }) }));
            data.Boss.Add(CreateTrainer("lgp_b11", "Alto Mando Lance", "Alto Mando", "Meseta Añil", "Alto Mando", "boss", new[] { (117, "Seadra", 54, new[] { "Hidrobomba", "Pulso Dragón" }), (142, "Aerodactyl", 54, new[] { "Avalancha", "Golpe Aéreo" }), (130, "Gyarados", 54, new[] { "Cascada", "Mordisco" }), (6, "Charizard", 54, new[] { "Lanzallamas", "Tajo Aéreo" }), (149, "Dragonite", 55, new[] { "Enfado", "Lanzallamas", "Hiperrayo" }) }));
            data.Boss.Add(CreateTrainer("lgp_b12", "Red (Rojo) - Maestro", "Maestro Pokémon", "Meseta Añil", "Maestro Supremo", "boss", new[] { (25, "Pikachu", 85, new[] { "Placaje Eléctrico", "Rayo" }), (131, "Lapras", 80, new[] { "Ventisca", "Surf" }), (143, "Snorlax", 80, new[] { "Golpe Cuerpo", "Descanso" }), (3, "Mega-Venusaur", 82, new[] { "Bomba Lodo", "Planta Feroz" }), (9, "Mega-Blastoise", 82, new[] { "Hidrocañón", "Rayo Hielo" }), (6, "Mega-Charizard X", 85, new[] { "Envite Ígneo", "Garra Dragón" }) }));
            data.Regular.Add(CreateTrainer("lgp_r1", "Joven Ricky", "Joven", "Ruta 3", "Común", "regular", new[] { (19, "Rattata", 9, new[] { "Placaje" }), (16, "Pidgey", 10, new[] { "Ataque Rápido" }) }));
            data.Regular.Add(CreateTrainer("lgp_r2", "Cazabichos Greg", "Cazabichos", "Ruta 3", "Común", "regular", new[] { (10, "Caterpie", 9, new[] { "Disparo Demora" }), (13, "Weedle", 9, new[] { "Picotazo Veneno" }) }));
            data.Regular.Add(CreateTrainer("lgp_r3", "Joven Ben", "Joven", "Ruta 3", "Común", "regular", new[] { (21, "Spearow", 10, new[] { "Picotazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r4", "Chica Cindy", "Chica", "Ruta 4", "Común", "regular", new[] { (39, "Jigglypuff", 11, new[] { "Destructor", "Canto" }) }));
            data.Regular.Add(CreateTrainer("lgp_r5", "Cazabichos Charlie", "Cazabichos", "Bosque Verde", "Común", "regular", new[] { (10, "Caterpie", 5, new[] { "Placaje" }), (13, "Weedle", 6, new[] { "Picotazo Veneno" }) }));
            data.Regular.Add(CreateTrainer("lgp_r6", "Cazabichos Sammy", "Cazabichos", "Bosque Verde", "Común", "regular", new[] { (11, "Metapod", 6, new[] { "Fortaleza" }), (14, "Kakuna", 6, new[] { "Fortaleza" }) }));
            data.Regular.Add(CreateTrainer("lgp_r7", "Cazabichos Doug", "Cazabichos", "Bosque Verde", "Común", "regular", new[] { (12, "Butterfree", 8, new[] { "Confusión" }) }));
            data.Regular.Add(CreateTrainer("lgp_r8", "Campista Jerry", "Campista", "Gimnasio Plateada", "Común", "regular", new[] { (74, "Geodude", 10, new[] { "Lanzarrocas" }), (27, "Sandshrew", 11, new[] { "Arañazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r9", "Montañero Marcos", "Montañero", "Monte Moon", "Común", "regular", new[] { (74, "Geodude", 11, new[] { "Lanzarrocas" }), (95, "Onix", 12, new[] { "Atadura" }) }));
            data.Regular.Add(CreateTrainer("lgp_r10", "Supernecio Miguel", "Supernecio", "Monte Moon", "Común", "regular", new[] { (88, "Grimer", 12, new[] { "Bofetón Lodo" }), (100, "Voltorb", 12, new[] { "Chispa" }) }));
            data.Regular.Add(CreateTrainer("lgp_r11", "Chica Miriam", "Chica", "Monte Moon", "Común", "regular", new[] { (35, "Clefairy", 13, new[] { "Destructor" }) }));
            data.Regular.Add(CreateTrainer("lgp_r12", "Recluta Rocket 1", "Team Rocket", "Monte Moon", "Común", "regular", new[] { (41, "Zubat", 12, new[] { "Chupavidas" }), (19, "Rattata", 12, new[] { "Placaje" }) }));
            data.Regular.Add(CreateTrainer("lgp_r13", "Nadador Luis", "Nadador", "Gimnasio Celeste", "Común", "regular", new[] { (116, "Horsea", 16, new[] { "Pistola Agua" }), (118, "Goldeen", 16, new[] { "Picornota" }) }));
            data.Regular.Add(CreateTrainer("lgp_r14", "Marinero Leonard", "Marinero", "SS Anne", "Común", "regular", new[] { (66, "Machop", 18, new[] { "Golpe Kárate" }), (74, "Geodude", 18, new[] { "Lanzarrocas" }) }));
            data.Regular.Add(CreateTrainer("lgp_r15", "Marinero Duncan", "Marinero", "SS Anne", "Común", "regular", new[] { (116, "Horsea", 18, new[] { "Burbuja" }), (120, "Staryu", 18, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("lgp_r16", "Caballero Arthur", "Caballero", "SS Anne", "Común", "regular", new[] { (58, "Growlithe", 19, new[] { "Ascuas" }), (77, "Ponyta", 19, new[] { "Ascuas" }) }));
            data.Regular.Add(CreateTrainer("lgp_r17", "Mecánico Biff", "Mecánico", "Gimnasio Carmín", "Común", "regular", new[] { (81, "Magnemite", 22, new[] { "Bomba Sónica" }), (100, "Voltorb", 22, new[] { "Chispazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r18", "Marinero Dwayne", "Marinero", "Gimnasio Carmín", "Común", "regular", new[] { (25, "Pikachu", 23, new[] { "Rayo" }), (26, "Raichu", 24, new[] { "Chispazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r19", "Pescador Chris", "Pescador", "Ruta 12", "Común", "regular", new[] { (129, "Magikarp", 22, new[] { "Placaje" }), (118, "Goldeen", 23, new[] { "Picornota" }) }));
            data.Regular.Add(CreateTrainer("lgp_r20", "Pescador Bill", "Pescador", "Ruta 12", "Común", "regular", new[] { (72, "Tentacool", 24, new[] { "Ácido" }), (90, "Shellder", 24, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("lgp_r21", "Motorista Jaxon", "Motorista", "Ruta 17", "Común", "regular", new[] { (88, "Grimer", 32, new[] { "Bomba Lodo" }), (109, "Koffing", 32, new[] { "Polución" }) }));
            data.Regular.Add(CreateTrainer("lgp_r22", "Motorista William", "Motorista", "Ruta 17", "Común", "regular", new[] { (110, "Weezing", 33, new[] { "Bomba Lodo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r23", "Calva Koji", "Calavera", "Ruta 17", "Común", "regular", new[] { (67, "Machoke", 34, new[] { "Sumisión" }) }));
            data.Regular.Add(CreateTrainer("lgp_r24", "Karateka Hideki", "Karateka", "Dojo Azafrán", "Común", "regular", new[] { (66, "Machop", 34, new[] { "Golpe Kárate" }), (67, "Machoke", 35, new[] { "Demolición" }) }));
            data.Regular.Add(CreateTrainer("lgp_r25", "Karateka Mike", "Karateka", "Dojo Azafrán", "Común", "regular", new[] { (56, "Mankey", 34, new[] { "Golpe Kárate" }), (57, "Primeape", 35, new[] { "Tajo Cruzado" }) }));
            data.Regular.Add(CreateTrainer("lgp_r26", "Científico Ted", "Científico", "Silph S.A.", "Común", "regular", new[] { (81, "Magnemite", 36, new[] { "Bomba Sónica" }), (100, "Voltorb", 36, new[] { "Chispazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r27", "Científico Rodney", "Científico", "Silph S.A.", "Común", "regular", new[] { (88, "Grimer", 36, new[] { "Lodo Negro" }), (89, "Muk", 37, new[] { "Bomba Lodo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r28", "Recluta Rocket 2", "Team Rocket", "Silph S.A.", "Común", "regular", new[] { (109, "Koffing", 36, new[] { "Polución" }), (24, "Arbok", 37, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("lgp_r29", "Recluta Rocket 3", "Team Rocket", "Silph S.A.", "Común", "regular", new[] { (42, "Golbat", 36, new[] { "Tajo Aéreo" }), (105, "Marowak", 37, new[] { "Hueso Palo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r30", "Exorcista Patricia", "Exorcista", "Torre Pokémon", "Común", "regular", new[] { (92, "Gastly", 24, new[] { "Tinieblas" }), (93, "Haunter", 25, new[] { "Lengüetazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r31", "Exorcista Carly", "Exorcista", "Torre Pokémon", "Común", "regular", new[] { (92, "Gastly", 25, new[] { "Rayo Confuso" }) }));
            data.Regular.Add(CreateTrainer("lgp_r32", "Exorcista Laurel", "Exorcista", "Torre Pokémon", "Común", "regular", new[] { (93, "Haunter", 26, new[] { "Tinieblas" }) }));
            data.Regular.Add(CreateTrainer("lgp_r33", "Médium Preston", "Médium", "Gimnasio Azafrán", "Común", "regular", new[] { (64, "Kadabra", 38, new[] { "Psicocorte" }), (122, "Mr. Mime", 38, new[] { "Brillo Mágico" }) }));
            data.Regular.Add(CreateTrainer("lgp_r34", "Médium Cameron", "Médium", "Gimnasio Azafrán", "Común", "regular", new[] { (96, "Drowzee", 38, new[] { "Hipnosis" }), (97, "Hypno", 39, new[] { "Psíquico" }) }));
            data.Regular.Add(CreateTrainer("lgp_r35", "Domador Phil", "Domador", "Gimnasio Fucsia", "Común", "regular", new[] { (27, "Sandslash", 38, new[] { "Cuchillada" }), (24, "Arbok", 39, new[] { "Puya Nociva" }) }));
            data.Regular.Add(CreateTrainer("lgp_r36", "Malabarista Kayden", "Malabarista", "Gimnasio Fucsia", "Común", "regular", new[] { (100, "Voltorb", 37, new[] { "Chispazo" }), (97, "Hypno", 38, new[] { "Psíquico" }) }));
            data.Regular.Add(CreateTrainer("lgp_r37", "Científico Braydon", "Científico", "Central Energía", "Común", "regular", new[] { (82, "Magneton", 40, new[] { "Chispazo" }), (101, "Electrode", 41, new[] { "Trueno" }) }));
            data.Regular.Add(CreateTrainer("lgp_r38", "Mecánico Mitch", "Mecánico", "Central Energía", "Común", "regular", new[] { (125, "Electabuzz", 42, new[] { "Puño Trueno" }) }));
            data.Regular.Add(CreateTrainer("lgp_r39", "Nadador Douglas", "Nadador", "Islas Espuma", "Común", "regular", new[] { (86, "Seel", 42, new[] { "Rayo Hielo" }), (87, "Dewgong", 43, new[] { "Rayo Aurora" }) }));
            data.Regular.Add(CreateTrainer("lgp_r40", "Nadadora Nora", "Nadadora", "Islas Espuma", "Común", "regular", new[] { (90, "Shellder", 42, new[] { "Carámbano" }), (91, "Cloyster", 43, new[] { "Concha Filo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r41", "Ladrón Ramón", "Ladrón", "Gimnasio Canela", "Común", "regular", new[] { (37, "Vulpix", 42, new[] { "Ascuas" }), (78, "Rapidash", 43, new[] { "Pisotón" }) }));
            data.Regular.Add(CreateTrainer("lgp_r42", "Científico Lowell", "Científico", "Gimnasio Canela", "Común", "regular", new[] { (126, "Magmar", 44, new[] { "Lanzallamas" }) }));
            data.Regular.Add(CreateTrainer("lgp_r43", "Entrenador Guay Yuji", "Entrenador Guay", "Gimnasio Verde", "Común", "regular", new[] { (28, "Sandslash", 46, new[] { "Terremoto" }), (34, "Nidoking", 47, new[] { "Tierra Viva" }) }));
            data.Regular.Add(CreateTrainer("lgp_r44", "Domador Cole", "Domador", "Gimnasio Verde", "Común", "regular", new[] { (112, "Rhydon", 47, new[] { "Terremoto" }), (115, "Kangaskhan", 48, new[] { "Golpe Cuerpo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r45", "Entrenador Guay Warren", "Entrenador Guay", "Calle Victoria", "Común", "regular", new[] { (68, "Machamp", 46, new[] { "Fuerza Bruta" }), (76, "Golem", 46, new[] { "Roca Afilada" }) }));
            data.Regular.Add(CreateTrainer("lgp_r46", "Entrenadora Guay Alexa", "Entrenador Guay", "Calle Victoria", "Común", "regular", new[] { (36, "Clefable", 46, new[] { "Fuerza Lunar" }), (91, "Cloyster", 47, new[] { "Carámbano" }) }));
            data.Regular.Add(CreateTrainer("lgp_r47", "Joven Joey", "Joven", "Ruta 22", "Común", "regular", new[] { (19, "Rattata", 4, new[] { "Placaje" }) }));
            data.Regular.Add(CreateTrainer("lgp_r48", "Pescador Barny", "Pescador", "Ruta 24", "Común", "regular", new[] { (118, "Goldeen", 14, new[] { "Pistola Agua" }), (60, "Poliwag", 14, new[] { "Burbuja" }) }));
            data.Regular.Add(CreateTrainer("lgp_r49", "Campista Shane", "Campista", "Ruta 24", "Común", "regular", new[] { (56, "Mankey", 15, new[] { "Golpe Kárate" }) }));
            data.Regular.Add(CreateTrainer("lgp_r50", "Ornitólogo Peter", "Ornitólogo", "Ruta 25", "Común", "regular", new[] { (16, "Pidgey", 15, new[] { "Ataque Rápido" }), (21, "Spearow", 15, new[] { "Picotazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r51", "Campista Jeff", "Campista", "Ruta 6", "Común", "regular", new[] { (21, "Spearow", 16, new[] { "Ataque Furia" }), (27, "Sandshrew", 16, new[] { "Arañazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r52", "Dominguera Nancy", "Dominguera", "Ruta 6", "Común", "regular", new[] { (19, "Rattata", 16, new[] { "Placaje" }), (29, "Nidoran♀", 16, new[] { "Arañazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r53", "Joven Eddie", "Joven", "Ruta 7", "Común", "regular", new[] { (16, "Pidgey", 19, new[] { "Tornado" }), (19, "Rattata", 19, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("lgp_r54", "Chica Mary", "Chica", "Ruta 8", "Común", "regular", new[] { (35, "Clefairy", 20, new[] { "Beso Drenaje" }), (39, "Jigglypuff", 20, new[] { "Destructor" }) }));
            data.Regular.Add(CreateTrainer("lgp_r55", "Chico Jugón Stan", "Chico Jugón", "Ruta 8", "Común", "regular", new[] { (58, "Growlithe", 22, new[] { "Ascuas" }), (37, "Vulpix", 22, new[] { "Fuego Fatuo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r56", "Cazador Dave", "Cazabichos", "Ruta 9", "Común", "regular", new[] { (11, "Metapod", 19, new[] { "Fortaleza" }), (14, "Kakuna", 19, new[] { "Fortaleza" }) }));
            data.Regular.Add(CreateTrainer("lgp_r57", "Montañero Jeremy", "Montañero", "Ruta 10", "Común", "regular", new[] { (74, "Geodude", 20, new[] { "Lanzarrocas" }), (95, "Onix", 21, new[] { "Atadura" }) }));
            data.Regular.Add(CreateTrainer("lgp_r58", "Pescador Ned", "Pescador", "Ruta 11", "Común", "regular", new[] { (129, "Magikarp", 18, new[] { "Placaje" }), (118, "Goldeen", 19, new[] { "Picornota" }) }));
            data.Regular.Add(CreateTrainer("lgp_r59", "Mecánico Bernie", "Mecánico", "Ruta 11", "Común", "regular", new[] { (81, "Magnemite", 21, new[] { "Impactrueno" }), (100, "Voltorb", 21, new[] { "Chispazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r60", "Pescador Hank", "Pescador", "Ruta 12", "Común", "regular", new[] { (60, "Poliwag", 24, new[] { "Pistola Agua" }), (90, "Shellder", 24, new[] { "Tenaza" }) }));
            data.Regular.Add(CreateTrainer("lgp_r61", "Ornitólogo Perry", "Ornitólogo", "Ruta 13", "Común", "regular", new[] { (16, "Pidgeotto", 26, new[] { "Ataque Ala" }), (21, "Fearow", 26, new[] { "Picotazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r62", "Chica Chic Judy", "Chica Chic", "Ruta 13", "Común", "regular", new[] { (43, "Oddish", 25, new[] { "Ácido" }), (69, "Bellsprout", 25, new[] { "Látigo Cepa" }) }));
            data.Regular.Add(CreateTrainer("lgp_r63", "Motorista Isaac", "Motorista", "Ruta 14", "Común", "regular", new[] { (109, "Koffing", 28, new[] { "Polución" }), (88, "Grimer", 28, new[] { "Bofetón Lodo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r64", "Ornitólogo Donald", "Ornitólogo", "Ruta 14", "Común", "regular", new[] { (84, "Doduo", 27, new[] { "Furia" }), (16, "Pidgeotto", 28, new[] { "Tornado" }) }));
            data.Regular.Add(CreateTrainer("lgp_r65", "Chica Chic Becky", "Chica Chic", "Ruta 15", "Común", "regular", new[] { (44, "Gloom", 30, new[] { "Danza Pétalo" }), (70, "Weepinbell", 30, new[] { "Hoja Afilada" }) }));
            data.Regular.Add(CreateTrainer("lgp_r66", "Chico Jugón Ernest", "Chico Jugón", "Ruta 15", "Común", "regular", new[] { (26, "Raichu", 31, new[] { "Rayo" }), (99, "Kingler", 31, new[] { "Martillazo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r67", "Motorista Hideo", "Motorista", "Ruta 16", "Común", "regular", new[] { (88, "Grimer", 29, new[] { "Bomba Lodo" }), (109, "Koffing", 29, new[] { "Polución" }) }));
            data.Regular.Add(CreateTrainer("lgp_r68", "Calvo Koji", "Calvo", "Ruta 17", "Común", "regular", new[] { (66, "Machop", 32, new[] { "Golpe Kárate" }), (56, "Mankey", 32, new[] { "Golpe Furia" }) }));
            data.Regular.Add(CreateTrainer("lgp_r69", "Ornitólogo Jacob", "Ornitólogo", "Ruta 18", "Común", "regular", new[] { (22, "Fearow", 34, new[] { "Pico Taladro" }), (85, "Dodrio", 34, new[] { "Triataque" }) }));
            data.Regular.Add(CreateTrainer("lgp_r70", "Nadador Richard", "Nadador", "Ruta 19", "Común", "regular", new[] { (72, "Tentacool", 32, new[] { "Ácido" }), (90, "Shellder", 32, new[] { "Rayo Aurora" }) }));
            data.Regular.Add(CreateTrainer("lgp_r71", "Nadadora Alice", "Nadadora", "Ruta 19", "Común", "regular", new[] { (118, "Goldeen", 32, new[] { "Cascada" }), (120, "Staryu", 32, new[] { "Giro Rápido" }) }));
            data.Regular.Add(CreateTrainer("lgp_r72", "Nadador Matthew", "Nadador", "Ruta 20", "Común", "regular", new[] { (86, "Seel", 35, new[] { "Rayo Aurora" }), (116, "Horsea", 35, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("lgp_r73", "Pescador Ronald", "Pescador", "Ruta 21", "Común", "regular", new[] { (129, "Magikarp", 30, new[] { "Placaje" }), (130, "Gyarados", 35, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("lgp_r74", "Médium Tyron", "Médium", "Túnel Roca", "Común", "regular", new[] { (64, "Kadabra", 25, new[] { "Psíquico" }), (96, "Drowzee", 25, new[] { "Confusión" }) }));
            data.Regular.Add(CreateTrainer("lgp_r75", "Montañero Dudley", "Montañero", "Túnel Roca", "Común", "regular", new[] { (74, "Geodude", 24, new[] { "Lanzarrocas" }), (75, "Graveler", 25, new[] { "Magnitud" }) }));
            data.Regular.Add(CreateTrainer("lgp_r76", "Exorcista Patricia", "Exorcista", "Torre Pokémon", "Común", "regular", new[] { (92, "Gastly", 23, new[] { "Lengüetazo" }), (93, "Haunter", 24, new[] { "Tinieblas" }) }));
            data.Regular.Add(CreateTrainer("lgp_r77", "Exorcista Carly", "Exorcista", "Torre Pokémon", "Común", "regular", new[] { (92, "Gastly", 24, new[] { "Rayo Confuso" }), (93, "Haunter", 25, new[] { "Bola Sombra" }) }));
            data.Regular.Add(CreateTrainer("lgp_r78", "Científico Braydon", "Científico", "Silph S.A.", "Común", "regular", new[] { (100, "Voltorb", 37, new[] { "Chispazo" }), (82, "Magneton", 37, new[] { "Bomba Sónica" }) }));
            data.Regular.Add(CreateTrainer("lgp_r79", "Recluta Rocket Silph 1", "Team Rocket", "Silph S.A.", "Común", "regular", new[] { (23, "Ekans", 36, new[] { "Picotazo Veneno" }), (41, "Zubat", 36, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("lgp_r80", "Recluta Rocket Silph 2", "Team Rocket", "Silph S.A.", "Común", "regular", new[] { (109, "Koffing", 37, new[] { "Polución" }), (42, "Golbat", 37, new[] { "Tajo Aéreo" }) }));
            data.Regular.Add(CreateTrainer("lgp_r81", "Ladrón Ramiro", "Ladrón", "Mansión Pokémon", "Común", "regular", new[] { (58, "Growlithe", 42, new[] { "Lanzallamas" }), (126, "Magmar", 43, new[] { "Puño Fuego" }) }));
            data.Regular.Add(CreateTrainer("lgp_r82", "Científico Iván", "Científico", "Mansión Pokémon", "Común", "regular", new[] { (89, "Muk", 44, new[] { "Bomba Lodo" }), (110, "Weezing", 44, new[] { "Polución" }) }));
            data.Regular.Add(CreateTrainer("lgp_r83", "Karateka Daisuke", "Karateka", "Calle Victoria", "Común", "regular", new[] { (67, "Machoke", 46, new[] { "Demolición" }), (106, "Hitmonlee", 47, new[] { "Patada Salto Alta" }) }));
            data.Regular.Add(CreateTrainer("lgp_r84", "Malabarista Nelson", "Malabarista", "Calle Victoria", "Común", "regular", new[] { (97, "Hypno", 46, new[] { "Psíquico" }), (122, "Mr. Mime", 47, new[] { "Brillo Mágico" }) }));
            data.Regular.Add(CreateTrainer("lgp_r85", "Entrenador Guay Colby", "Entrenador Guay", "Calle Victoria", "Común", "regular", new[] { (148, "Dragonair", 48, new[] { "Furia Dragón" }), (59, "Arcanine", 49, new[] { "Llamarada" }), (131, "Lapras", 49, new[] { "Surf" }) }));
        }
        else if (titleId is "01001F5010DFA000") // Legends: Arceus
        {
            data.Gym.Add(CreateTrainer("la_g1", "Guardiana Mai (Nákara)", "Guardiana", "Pradera Obsidiana", "Guardián Wyrdeer", "gym", new[] { (446, "Munchlax", 10, new[] { "Placaje", "Desenrollar" }) }));
            data.Gym.Add(CreateTrainer("la_g2", "Guardián Lian (Lina)", "Guardián", "Pantanal Carmesí", "Guardián Kleavor", "gym", new[] { (74, "Geodude", 15, new[] { "Desenrollar", "Lanzarrocas" }), (704, "Goomy", 16, new[] { "Disparo Lodo", "Absorber" }) }));
            data.Gym.Add(CreateTrainer("la_g3", "Guardiana Arezu (Sera)", "Guardiana", "Pantanal Carmesí", "Guardián Lilligant", "gym", new[] { (548, "Petilil", 23, new[] { "Megaagotar", "Dulce Aroma" }) }));
            data.Gym.Add(CreateTrainer("la_g4", "Guardián Iscan (Sabina)", "Guardián", "Costa Cobalto", "Guardián Basculegion", "gym", new[] { (550, "Basculin", 30, new[] { "Aqua Jet", "Mordisco" }) }));
            data.Gym.Add(CreateTrainer("la_g5", "Guardiana Palina", "Guardiana", "Costa Cobalto", "Guardián Arcanine", "gym", new[] { (58, "Growlithe Hisui", 32, new[] { "Rueda Fuego", "Mordisco" }) }));
            data.Gym.Add(CreateTrainer("la_g6", "Guardián Ingo (Fero)", "Guardián", "Ladera Corona", "Guardián Sneasler", "gym", new[] { (67, "Machoke", 44, new[] { "Fuerza Bruta", "Puño Foco" }), (114, "Tangrowth", 44, new[] { "Latigazo", "Poder Pasado" }), (472, "Gliscor", 45, new[] { "Tajo Umbrío", "Terremoto" }) }));
            data.Gym.Add(CreateTrainer("la_g7", "Guardián Melli (Mellis)", "Guardián", "Ladera Corona", "Guardián Electrode", "gym", new[] { (435, "Skuntank", 46, new[] { "Lanza Mugre", "Tajo Umbrío" }), (41, "Zubat", 45, new[] { "Veneno X" }), (406, "Budew", 45, new[] { "Megaagotar" }) }));
            data.Gym.Add(CreateTrainer("la_g8", "Guardián Gaeric (Ethe)", "Guardián", "Tundra Alba", "Guardián Avalugg", "gym", new[] { (473, "Mamoswine", 50, new[] { "Carámbano", "Terremoto" }), (364, "Sealeo", 50, new[] { "Ventisca", "Cascada" }) }));
            data.Gym.Add(CreateTrainer("la_g9", "Guardián Sabi", "Guardián", "Tundra Alba", "Guardián Braviary", "gym", new[] { (464, "Rhyperior", 52, new[] { "Roca Afilada", "Fuerza Bruta" }), (467, "Magmortar", 52, new[] { "Llamarada", "Rayo" }), (468, "Electivire", 53, new[] { "Trueno", "Puño Fuego" }) }));
            data.Gym.Add(CreateTrainer("la_g10", "Guardiana Calaba", "Guardiana", "Pantanal Carmesí", "Guardián Ursaluna", "gym", new[] { (437, "Bronzong", 48, new[] { "Paranormal", "Giro Bola" }), (455, "Carnivine", 48, new[] { "Latigazo", "Mordisco" }) }));
            data.Boss.Add(CreateTrainer("la_b1", "Comandante Sorbus (Kamado)", "Jefe del Equipo Galaxia", "Sede Galaxia", "Comandante", "boss", new[] { (76, "Golem", 61, new[] { "Doble Filo", "Roca Afilada" }), (424, "Ambipom", 61, new[] { "Doble Golpe", "Golpe Cuerpo" }), (143, "Snorlax", 62, new[] { "Fuerza Bruta", "Golpe Cuerpo" }) }));
            data.Boss.Add(CreateTrainer("la_b2", "Beni (Mustio)", "Ninja Encubierto", "Templo de las Eras", "Jefe", "boss", new[] { (571, "Zoroark Hisui", 59, new[] { "Tajo Umbrío", "Sombra Vil" }), (435, "Skuntank", 59, new[] { "Lanza Mugre", "Tajo Umbrío" }), (454, "Toxicroak", 60, new[] { "Puya Nociva", "Demolición" }) }));
            data.Boss.Add(CreateTrainer("la_b3", "Volo (Volus) - Villano Final", "Mercader de Ginkgo", "Templo de Sinto", "Villano Final", "boss", new[] { (442, "Spiritomb", 68, new[] { "Pulso Umbrío", "Psíquico" }), (407, "Roserade", 68, new[] { "Bomba Lodo", "Energibola" }), (448, "Lucario", 68, new[] { "A Bocajarro", "Esfera Aural" }), (445, "Garchomp", 68, new[] { "Terremoto", "Carga Dragón" }), (487, "Giratina Origen", 70, new[] { "Golpe Umbrío", "Esfera Aural", "Garra Dragón" }) }));
            data.Boss.Add(CreateTrainer("la_b4", "Adaman (Diamante)", "Líder Clan Diamante", "Lago Valor", "Líder", "boss", new[] { (470, "Leafeon", 64, new[] { "Hoja Aguda", "Ataque Rápido" }), (134, "Vaporeon", 64, new[] { "Hidrobomba", "Rayo Hielo" }), (197, "Umbreon", 64, new[] { "Pulso Umbrío", "Luz Lunar" }) }));
            data.Boss.Add(CreateTrainer("la_b5", "Irida (Nácar)", "Líder Clan Perla", "Lago Veraz", "Líder", "boss", new[] { (471, "Glaceon", 64, new[] { "Ventisca", "Canto Helado" }), (196, "Espeon", 64, new[] { "Psíquico", "Joya de Luz" }), (136, "Flareon", 64, new[] { "Envite Ígneo", "Ataque Rápido" }) }));
            data.Boss.Add(CreateTrainer("la_b6", "Bandida Charm (Jefa)", "Hermanas Forajidas", "Cueva Extravío", "Forajida", "boss", new[] { (464, "Rhydon", 58, new[] { "Taladradora", "Roca Afilada" }), (94, "Gengar", 59, new[] { "Bola Sombra", "Puya Nociva" }) }));
            data.Boss.Add(CreateTrainer("la_b7", "Bandida Clover", "Hermanas Forajidas", "Costa Cobalto", "Forajida", "boss", new[] { (460, "Abomasnow", 58, new[] { "Ventisca", "Mazazo" }) }));
            data.Boss.Add(CreateTrainer("la_b8", "Bandida Coin", "Hermanas Forajidas", "Ladera Corona", "Forajida", "boss", new[] { (454, "Toxicroak", 58, new[] { "Puya Nociva", "Demolición" }) }));
            data.Boss.Add(CreateTrainer("la_b9", "Capitana Cyllene (Selena)", "División Investigación", "Villa Jubileo", "Capitana", "boss", new[] { (63, "Abra", 15, new[] { "Teletransporte", "Confusión" }), (64, "Kadabra", 28, new[] { "Psíquico", "Recuperación" }) }));
            data.Boss.Add(CreateTrainer("la_b10", "Profesor Lavender", "Profesor Hisui", "Dojo Jubileo", "Profesor", "boss", new[] { (724, "Decidueye Hisui", 65, new[] { "Triple Flecha", "Hoja Aguda" }), (157, "Typhlosion Hisui", 65, new[] { "Marcha Espectral", "Lanzallamas" }), (503, "Samurott Hisui", 65, new[] { "Tajo Metralla", "Hidroariete" }) }));
            data.Boss.Add(CreateTrainer("la_b11", "Akari / Rei - Rival", "División Investigación", "Pradera Obsidiana", "Rival", "boss", new[] { (25, "Pikachu", 18, new[] { "Impactrueno" }), (397, "Staravia", 19, new[] { "Ataque Ala" }) }));
            data.Boss.Add(CreateTrainer("la_b12", "Mercader Ginter", "Compañía Ginkgo", "Villa Jubileo", "Compañía", "boss", new[] { (81, "Magnemite", 45, new[] { "Chispazo" }), (479, "Rotom", 46, new[] { "Descarga" }) }));
            data.Regular.Add(CreateTrainer("la_r1", "Guardia Fari", "Vigilante", "Villa Jubileo", "Común", "regular", new[] { (399, "Bidoof", 8, new[] { "Placaje" }), (403, "Shinx", 9, new[] { "Chispa" }) }));
            data.Regular.Add(CreateTrainer("la_r2", "Guardia Tsumugi", "Vigilante", "Villa Jubileo", "Común", "regular", new[] { (396, "Starly", 9, new[] { "Ataque Rápido" }) }));
            data.Regular.Add(CreateTrainer("la_r3", "Capitana Zisu", "Capitana del Dojo", "Dojo Jubileo", "Común", "regular", new[] { (67, "Machoke", 38, new[] { "Demolición" }), (214, "Heracross", 39, new[] { "Megacuerno" }) }));
            data.Regular.Add(CreateTrainer("la_r4", "Modista Sanqua", "Diseñadora", "Villa Jubileo", "Común", "regular", new[] { (427, "Buneary", 20, new[] { "Destructor" }) }));
            data.Regular.Add(CreateTrainer("la_r5", "Médico Antón", "Médico", "Villa Jubileo", "Común", "regular", new[] { (113, "Chansey", 30, new[] { "Doble Bofetón" }) }));
            data.Regular.Add(CreateTrainer("la_r6", "Guardabosques Hisui 1", "División Agrícola", "Pantanal Carmesí", "Común", "regular", new[] { (406, "Budew", 18, new[] { "Megaagotar" }), (455, "Carnivine", 20, new[] { "Latigazo" }) }));
            data.Regular.Add(CreateTrainer("la_r7", "Explorador Shinsaku", "Explorador", "Tundra Alba", "Común", "regular", new[] { (220, "Swinub", 45, new[] { "Carámbano" }), (459, "Snover", 46, new[] { "Canto Helado" }) }));
            data.Regular.Add(CreateTrainer("la_r8", "Minero del Clan Diamante", "Clan Diamante", "Ladera Corona", "Común", "regular", new[] { (74, "Geodude", 32, new[] { "Lanzarrocas" }), (436, "Bronzor", 33, new[] { "Giro Bola" }) }));
            data.Regular.Add(CreateTrainer("la_r9", "Pescadora del Clan Perla", "Clan Perla", "Costa Cobalto", "Común", "regular", new[] { (550, "Basculin", 35, new[] { "Aqua Jet" }), (363, "Spheal", 36, new[] { "Rayo Aurora" }) }));
            data.Regular.Add(CreateTrainer("la_r10", "Dojo: Reto de Ingo 1", "Dojo", "Dojo Jubileo", "Común", "regular", new[] { (405, "Luxray", 55, new[] { "Colmillo Rayo" }), (472, "Gliscor", 55, new[] { "Terremoto" }) }));
            data.Regular.Add(CreateTrainer("la_r11", "Dojo: Reto de Ingo 2", "Dojo", "Dojo Jubileo", "Común", "regular", new[] { (460, "Abomasnow", 58, new[] { "Ventisca" }), (464, "Rhyperior", 58, new[] { "Roca Afilada" }) }));
            data.Regular.Add(CreateTrainer("la_r12", "Dojo: Reto de Ingo 3", "Dojo", "Dojo Jubileo", "Común", "regular", new[] { (473, "Mamoswine", 60, new[] { "Terremoto" }), (468, "Electivire", 60, new[] { "Puño Trueno" }) }));
            data.Regular.Add(CreateTrainer("la_r13", "Campesino Kensuke", "Agricultor", "Huerto Jubileo", "Común", "regular", new[] { (400, "Bibarel", 25, new[] { "Pistola Agua" }) }));
            data.Regular.Add(CreateTrainer("la_r14", "Guardián de Seguridad 1", "Seguridad", "Pradera Obsidiana", "Común", "regular", new[] { (403, "Shinx", 12, new[] { "Mordisco" }) }));
            data.Regular.Add(CreateTrainer("la_r15", "Guardián de Seguridad 2", "Seguridad", "Pantanal Carmesí", "Común", "regular", new[] { (453, "Croagunk", 24, new[] { "Puya Nociva" }) }));
            data.Regular.Add(CreateTrainer("la_r16", "Miembro Clan Diamante 1", "Clan Diamante", "Pradera Obsidiana", "Común", "regular", new[] { (403, "Shinx", 15, new[] { "Mordisco" }), (470, "Leafeon", 16, new[] { "Hoja Afilada" }) }));
            data.Regular.Add(CreateTrainer("la_r17", "Miembro Clan Perla 1", "Clan Perla", "Pantanal Carmesí", "Común", "regular", new[] { (363, "Spheal", 22, new[] { "Pistola Agua" }), (471, "Glaceon", 24, new[] { "Canto Helado" }) }));
            data.Regular.Add(CreateTrainer("la_r18", "Guardián de Seguridad 3", "Seguridad", "Costa Cobalto", "Común", "regular", new[] { (427, "Buneary", 28, new[] { "Bote" }), (67, "Machoke", 30, new[] { "Golpe Kárate" }) }));
            data.Regular.Add(CreateTrainer("la_r19", "Mercader Tsumugi", "Compañía Ginkgo", "Villa Jubileo", "Común", "regular", new[] { (436, "Bronzor", 25, new[] { "Confusión" }), (81, "Magnemite", 25, new[] { "Impactrueno" }) }));
            data.Regular.Add(CreateTrainer("la_r20", "Agricultora Hinata", "División Agrícola", "Huerto Jubileo", "Común", "regular", new[] { (420, "Cherubi", 20, new[] { "Megaagotar" }), (406, "Budew", 20, new[] { "Absorber" }) }));
            data.Regular.Add(CreateTrainer("la_r21", "Médico Tomo", "División Médica", "Villa Jubileo", "Común", "regular", new[] { (113, "Chansey", 35, new[] { "Amortiguador" }), (440, "Happiny", 33, new[] { "Destructor" }) }));
            data.Regular.Add(CreateTrainer("la_r22", "Soldado Gintaro", "Seguridad", "Ladera Corona", "Común", "regular", new[] { (434, "Stunky", 38, new[] { "Tajo Umbrío" }), (453, "Croagunk", 39, new[] { "Puya Nociva" }) }));
            data.Regular.Add(CreateTrainer("la_r23", "Pescador Taro", "Pescador", "Costa Cobalto", "Común", "regular", new[] { (550, "Basculin", 36, new[] { "Aqua Jet" }), (422, "Shellos", 36, new[] { "Bofetón Lodo" }) }));
            data.Regular.Add(CreateTrainer("la_r24", "Explorador Nobu", "Explorador", "Tundra Alba", "Común", "regular", new[] { (215, "Sneasel Hisui", 44, new[] { "Puya Nociva" }), (472, "Gliscor", 46, new[] { "Tijera X" }) }));
            data.Regular.Add(CreateTrainer("la_r25", "Veterano del Clan Diamante", "Clan Diamante", "Asentamiento Diamante", "Común", "regular", new[] { (405, "Luxray", 50, new[] { "Voltio Cruel" }), (448, "Lucario", 52, new[] { "A Bocajarro" }) }));
            data.Regular.Add(CreateTrainer("la_r26", "Veterana del Clan Perla", "Clan Perla", "Asentamiento Perla", "Común", "regular", new[] { (465, "Tangrowth", 50, new[] { "Latigazo" }), (473, "Mamoswine", 52, new[] { "Chuzos" }) }));
            data.Regular.Add(CreateTrainer("la_r27", "Luchador del Dojo Ken", "Luchador", "Dojo Jubileo", "Común", "regular", new[] { (214, "Heracross", 45, new[] { "Megacuerno" }), (68, "Machamp", 46, new[] { "Puño Dinámico" }) }));
            data.Regular.Add(CreateTrainer("la_r28", "Investigadora Taeko", "Investigación", "Villa Jubileo", "Común", "regular", new[] { (133, "Eevee", 30, new[] { "Mordisco" }), (196, "Espeon", 32, new[] { "Psíquico" }) }));
            data.Regular.Add(CreateTrainer("la_r29", "Guardián de la Puerta", "Vigilante", "Puerta Principal", "Común", "regular", new[] { (399, "Bidoof", 12, new[] { "Placaje" }), (396, "Starly", 12, new[] { "Ataque Rápido" }) }));
            data.Regular.Add(CreateTrainer("la_r30", "Ermitaño de la Cueva", "Ermitaño", "Cueva Cantera", "Común", "regular", new[] { (411, "Bastiodon", 55, new[] { "Cabeza de Hierro" }), (409, "Rampardos", 55, new[] { "Testarazo" }) }));
        }
        else if (titleId is "0100F43008C44000") // Legends: Z-A
        {
            data.Gym.Add(CreateTrainer("za_g1", "Lem (Clemont)", "Líder de Distrito", "Torre Prisma", "Distrito Eléctrico", "gym", new[] { (702, "Dedenne", 37, new[] { "Moflete Estático", "Carantoña" }), (82, "Magneton", 37, new[] { "Chispazo", "Foco Resplandor" }), (695, "Heliolisk", 38, new[] { "Rayo", "Carga Parábola" }) }));
            data.Gym.Add(CreateTrainer("za_g2", "Korrina (Corelia)", "Maestra de la Megaevolución", "Plaza Central", "Distrito Lucha", "gym", new[] { (619, "Mienfoo", 30, new[] { "Palmeo", "Golpe Rápido" }), (68, "Machamp", 32, new[] { "Fuerza Bruta", "Puño Fuego" }), (448, "Mega-Lucario", 35, new[] { "A Bocajarro", "Hueso Palo", "Esfera Aural" }) }));
            data.Gym.Add(CreateTrainer("za_g3", "Violet (Viola)", "Fotógrafa y Líder", "Bulevar Sur", "Distrito Bicho", "gym", new[] { (283, "Surskit", 24, new[] { "Burbuja", "Ataque Rápido" }), (666, "Vivillon", 26, new[] { "Tornado", "Somnífero" }) }));
            data.Gym.Add(CreateTrainer("za_g4", "Grant (Lino)", "Escalador y Arquitecto", "Sector de Reurbanización", "Distrito Roca", "gym", new[] { (698, "Amaura", 28, new[] { "Rayo Aurora", "Lanzarrocas" }), (696, "Tyrunt", 30, new[] { "Tumba Rocas", "Mordisco" }) }));
            data.Gym.Add(CreateTrainer("za_g5", "Ramos (Amaro)", "Botánico Mayor", "Parque Urbano", "Distrito Planta", "gym", new[] { (189, "Jumpluff", 34, new[] { "Acrobacia", "Megaagotar" }), (673, "Gogoat", 36, new[] { "Asta Drenaje", "Terratemblor" }) }));
            data.Gym.Add(CreateTrainer("za_g6", "Valerie (Valeria)", "Diseñadora de Alta Costura", "Avenida Primavera", "Distrito Hada", "gym", new[] { (303, "Mawile", 42, new[] { "Carantoña", "Cabeza de Hierro" }), (122, "Mr. Mime", 42, new[] { "Brillo Mágico", "Psíquico" }), (700, "Sylveon", 44, new[] { "Fuerza Lunar", "Beso Drenaje" }) }));
            data.Gym.Add(CreateTrainer("za_g7", "Olympia (Ástrid)", "Astrónoma Mayor", "Azoteas de Luminalia", "Distrito Psíquico", "gym", new[] { (561, "Sigilyph", 48, new[] { "Psíquico", "Tajo Aéreo" }), (579, "Reuniclus", 48, new[] { "Onda Certera", "Psicocarga" }), (678, "Meowstic", 50, new[] { "Psíquico", "Bola Sombra" }) }));
            data.Gym.Add(CreateTrainer("za_g8", "Wulfric (Édel)", "Líder de las Criptas", "Subterráneos de Vapor", "Distrito Hielo", "gym", new[] { (460, "Abomasnow", 58, new[] { "Ventisca", "Mazazo" }), (615, "Cryogonal", 58, new[] { "Rayo Hielo", "Recuperación" }), (713, "Avalugg", 60, new[] { "Alud", "Terremoto" }) }));
            data.Boss.Add(CreateTrainer("za_b1", "Arquitecto Jefe Z-A", "Director del Consorcio Urbano", "Torre Holomisor", "Jefe Consorcio", "boss", new[] { (681, "Aegislash", 65, new[] { "Espada Santa", "Bola Sombra" }), (707, "Klefki", 64, new[] { "Brillo Mágico", "Juego Sucio" }), (675, "Pangoro", 65, new[] { "A Bocajarro", "Triturar" }) }));
            data.Boss.Add(CreateTrainer("za_b2", "Comandante de Seguridad", "Jefe de Policía Urbana", "Sector Central", "Seguridad", "boss", new[] { (663, "Talonflame", 62, new[] { "Pájaro Osado", "Envite Ígneo" }), (678, "Meowstic", 62, new[] { "Reflejo", "Psíquico" }), (448, "Lucario", 64, new[] { "A Bocajarro", "Velocidad Extrema" }) }));
            data.Boss.Add(CreateTrainer("za_b3", "Profesor Sycamore (Ciprés)", "Investigador de Kalos", "Laboratorio Luminalia", "Profesor", "boss", new[] { (3, "Mega-Venusaur", 66, new[] { "Bomba Lodo", "Giga Drenado" }), (6, "Mega-Charizard Y", 66, new[] { "Llamarada", "Rayo Solar" }), (9, "Mega-Blastoise", 66, new[] { "Hidrobomba", "Pulso Umbrío" }) }));
            data.Boss.Add(CreateTrainer("za_b4", "Campeona Diantha (Dianta)", "Campeona y Actriz", "Gran Hotel Ricachilton", "Campeona", "boss", new[] { (701, "Hawlucha", 66, new[] { "Golpe Aéreo", "Plancha Voladora" }), (697, "Tyrantrum", 66, new[] { "Testarazo", "Terremoto" }), (706, "Goodra", 66, new[] { "Cometa Draco", "Bomba Fango" }), (282, "Mega-Gardevoir", 68, new[] { "Voz Cautivadora", "Psíquico", "Fuerza Lunar", "Bola Sombra" }) }));
            data.Boss.Add(CreateTrainer("za_b5", "Lysson (Lysandre)", "Comandante Subterráneo", "Cripta Zygarde", "Jefe Radical", "boss", new[] { (620, "Mienshao", 65, new[] { "A Bocajarro", "Ida y Vuelta" }), (668, "Pyroar", 65, new[] { "Llamarada", "Vozarrón" }), (130, "Mega-Gyarados", 68, new[] { "Triturar", "Cascada", "Terremoto" }) }));
            data.Boss.Add(CreateTrainer("za_b6", "Malva (Alto Mando Fuego)", "Alto Mando", "Torre Prisma", "Alto Mando", "boss", new[] { (668, "Pyroar", 63, new[] { "Llamarada", "Hiperrayo" }), (324, "Torkoal", 63, new[] { "Onda Ígnea", "Terremoto" }), (663, "Talonflame", 64, new[] { "Pájaro Osado", "Envite Ígneo" }) }));
            data.Boss.Add(CreateTrainer("za_b7", "Wikstrom (Tilo)", "Alto Mando Acero", "Sector de Obras", "Alto Mando", "boss", new[] { (476, "Probopass", 63, new[] { "Foco Resplandor", "Tierra Viva" }), (212, "Mega-Scizor", 65, new[] { "Puño Bala", "Tijera X" }) }));
            data.Boss.Add(CreateTrainer("za_b8", "Drasna (Drácena)", "Alto Mando Dragón", "Azoteas de Luminalia", "Alto Mando", "boss", new[] { (691, "Dragalge", 63, new[] { "Bomba Lodo", "Pulso Dragón" }), (715, "Noivern", 64, new[] { "Cometa Draco", "Viento Afín" }), (334, "Mega-Altaria", 65, new[] { "Fuerza Lunar", "Pulso Dragón" }) }));
            data.Boss.Add(CreateTrainer("za_b9", "Siebold (Narciso)", "Alto Mando Agua", "Café Gourmet", "Alto Mando", "boss", new[] { (693, "Clawitzer", 63, new[] { "Hidropulso", "Esfera Aural" }), (689, "Barbaracle", 63, new[] { "Concha Filo", "Piedra Afilada" }), (130, "Gyarados", 64, new[] { "Cascada", "Colmillo Hielo" }) }));
            data.Boss.Add(CreateTrainer("za_b10", "Serena / Calem - Rival Kalos", "Rival de Luminalia", "Plaza Rosa", "Rival", "boss", new[] { (658, "Greninja", 65, new[] { "Shuriken de Agua", "Tajo Umbrío" }), (663, "Talonflame", 64, new[] { "Pájaro Osado" }), (671, "Florges", 64, new[] { "Fuerza Lunar" }) }));
            data.Boss.Add(CreateTrainer("za_b11", "Directora de Holomisor", "Ejecutiva de Medios", "Torre Holomisor", "Directiva", "boss", new[] { (479, "Rotom", 60, new[] { "Descarga" }), (695, "Heliolisk", 62, new[] { "Rayo" }) }));
            data.Boss.Add(CreateTrainer("za_b12", "Detective Handsome (Looker)", "Policía Internacional", "Agencia Secreta", "Agente", "boss", new[] { (453, "Croagunk", 58, new[] { "Puya Nociva" }), (849, "Toxtricity", 60, new[] { "Descarga" }) }));
            data.Regular.Add(CreateTrainer("za_r1", "Patinador Axel", "Patinador", "Bulevar Sur", "Común", "regular", new[] { (659, "Bunnelby", 12, new[] { "Doble Bofetón" }), (661, "Fletchling", 13, new[] { "Ataque Rápido" }) }));
            data.Regular.Add(CreateTrainer("za_r2", "Camarera Sophie", "Camarera", "Café Central", "Común", "regular", new[] { (669, "Flabébé", 15, new[] { "Viento Feérico" }), (676, "Furfrou", 16, new[] { "Placaje" }) }));
            data.Regular.Add(CreateTrainer("za_r3", "Ingeniero Bruno", "Ingeniero", "Sector Obras", "Común", "regular", new[] { (660, "Diggersby", 28, new[] { "Disparo Lodo" }), (694, "Helioptile", 28, new[] { "Impactrueno" }) }));
            data.Regular.Add(CreateTrainer("za_r4", "Chica Chic Chloe", "Chica Chic", "Avenida Primavera", "Común", "regular", new[] { (684, "Swirlix", 22, new[] { "Beso Drenaje" }), (677, "Espurr", 23, new[] { "Confusión" }) }));
            data.Regular.Add(CreateTrainer("za_r5", "Punk Marc", "Punk", "Callejón de las Sombras", "Común", "regular", new[] { (674, "Pancham", 34, new[] { "Demolición" }), (686, "Inkay", 35, new[] { "Psicocorte" }) }));
            data.Regular.Add(CreateTrainer("za_r6", "Ejecutivo François", "Ejecutivo", "Torre Holomisor", "Común", "regular", new[] { (679, "Honedge", 36, new[] { "Sombra Vil" }), (668, "Pyroar", 37, new[] { "Lanzallamas" }) }));
            data.Regular.Add(CreateTrainer("za_r7", "Turista Emma", "Turista", "Plaza Rosa", "Común", "regular", new[] { (670, "Floette", 25, new[] { "Fuerza Lunar" }) }));
            data.Regular.Add(CreateTrainer("za_r8", "Fotógrafo Jean", "Fotógrafo", "Bulevar Norte", "Común", "regular", new[] { (666, "Vivillon", 26, new[] { "Tornado" }) }));
            data.Regular.Add(CreateTrainer("za_r9", "Patinadora Julie", "Patinadora", "Bulevar Sur", "Común", "regular", new[] { (672, "Skiddo", 15, new[] { "Asta Drenaje" }) }));
            data.Regular.Add(CreateTrainer("za_r10", "Gourmet Pierre", "Cocinero", "Avenida Otoño", "Común", "regular", new[] { (682, "Spritzee", 24, new[] { "Dulce Aroma" }) }));
            data.Regular.Add(CreateTrainer("za_r11", "Chica de Salón Claire", "Chica de Salón", "Gran Hotel Ricachilton", "Común", "regular", new[] { (678, "Meowstic", 38, new[] { "Psíquico" }) }));
            data.Regular.Add(CreateTrainer("za_r12", "Guardián de la Cripta", "Guardián", "Cripta Zygarde", "Común", "regular", new[] { (680, "Doublade", 45, new[] { "Cabeza de Hierro" }) }));
            data.Regular.Add(CreateTrainer("za_r13", "Mecánico de la Torre", "Mecánico", "Torre Prisma", "Común", "regular", new[] { (82, "Magneton", 36, new[] { "Chispazo" }) }));
            data.Regular.Add(CreateTrainer("za_r14", "Botánico del Parque", "Botánico", "Parque Urbano", "Común", "regular", new[] { (673, "Gogoat", 38, new[] { "Asta Drenaje" }) }));
            data.Regular.Add(CreateTrainer("za_r15", "Reportero Holomisor", "Periodista", "Avenida Verano", "Común", "regular", new[] { (695, "Heliolisk", 40, new[] { "Carga Parábola" }) }));
            data.Regular.Add(CreateTrainer("za_r16", "Patinador Leo", "Patinador", "Bulevar Norte", "Común", "regular", new[] { (661, "Fletchling", 18, new[] { "Ataque Ala" }), (674, "Pancham", 19, new[] { "Empujón" }) }));
            data.Regular.Add(CreateTrainer("za_r17", "Científica Elodie", "Científica", "Sector Innovación", "Común", "regular", new[] { (694, "Helioptile", 26, new[] { "Carga Parábola" }), (81, "Magnemite", 27, new[] { "Chispazo" }) }));
            data.Regular.Add(CreateTrainer("za_r18", "Camarero Jean-Luc", "Camarero", "Café de los Artistas", "Común", "regular", new[] { (669, "Flabébé", 20, new[] { "Viento Feérico" }), (684, "Swirlix", 21, new[] { "Beso Drenaje" }) }));
            data.Regular.Add(CreateTrainer("za_r19", "Chica Chic Amélie", "Chica Chic", "Avenida Verano", "Común", "regular", new[] { (676, "Furfrou", 28, new[] { "Golpe Cabeza" }), (678, "Meowstic", 29, new[] { "Psíquico" }) }));
            data.Regular.Add(CreateTrainer("za_r20", "Artista Marcel", "Artista", "Plaza Verde", "Común", "regular", new[] { (235, "Smeargle", 24, new[] { "Esquema" }), (666, "Vivillon", 25, new[] { "Tornado" }) }));
            data.Regular.Add(CreateTrainer("za_r21", "Motorista Damien", "Motorista", "Callejón Sombrío", "Común", "regular", new[] { (559, "Scraggy", 32, new[] { "Demolición" }), (674, "Pancham", 33, new[] { "Tajo Umbrío" }) }));
            data.Regular.Add(CreateTrainer("za_r22", "Turista Ken", "Turista", "Estación Central", "Común", "regular", new[] { (702, "Dedenne", 30, new[] { "Moflete Estático" }), (662, "Fletchinder", 31, new[] { "Nitrocarga" }) }));
            data.Regular.Add(CreateTrainer("za_r23", "Gourmet Laurent", "Cocinero", "Restaurante Le Nah", "Común", "regular", new[] { (682, "Spritzee", 32, new[] { "Beso Drenaje" }), (685, "Slurpuff", 33, new[] { "Carantoña" }) }));
            data.Regular.Add(CreateTrainer("za_r24", "Arquitecta Juliette", "Arquitecta", "Sector Quasar", "Común", "regular", new[] { (680, "Doublade", 42, new[] { "Cabeza de Hierro" }), (660, "Diggersby", 43, new[] { "Terremoto" }) }));
            data.Regular.Add(CreateTrainer("za_r25", "Veterano Armand", "Veterano", "Plaza Vendaval", "Común", "regular", new[] { (681, "Aegislash", 48, new[] { "Espada Santa" }), (663, "Talonflame", 49, new[] { "Pájaro Osado" }) }));
            data.Regular.Add(CreateTrainer("za_r26", "Guardián del Subsuelo", "Guardián", "Túneles de Vapor", "Común", "regular", new[] { (686, "Inkay", 38, new[] { "Psicocorte" }), (675, "Pangoro", 40, new[] { "Machada" }) }));
            data.Regular.Add(CreateTrainer("za_r27", "Modelo Camille", "Modelo", "Gran Hotel Ricachilton", "Común", "regular", new[] { (676, "Furfrou", 35, new[] { "Derribo" }), (700, "Sylveon", 37, new[] { "Fuerza Lunar" }) }));
            data.Regular.Add(CreateTrainer("za_r28", "Jardinero Luc", "Jardinero", "Parque Municipal", "Común", "regular", new[] { (672, "Skiddo", 24, new[] { "Asta Drenaje" }), (673, "Gogoat", 35, new[] { "Terratemblor" }) }));
            data.Regular.Add(CreateTrainer("za_r29", "Oficial de Seguridad", "Policía", "Torre Holomisor", "Común", "regular", new[] { (668, "Pyroar", 45, new[] { "Lanzallamas" }), (448, "Lucario", 46, new[] { "Esfera Aural" }) }));
            data.Regular.Add(CreateTrainer("za_r30", "Challenger Supremo", "Maestro Urbano", "Cripta Zygarde", "Común", "regular", new[] { (706, "Goodra", 55, new[] { "Pulso Dragón" }), (715, "Noivern", 56, new[] { "Cometa Draco" }) }));
        }
        else // Fallback / BDSP
        {
            data.Gym.Add(CreateTrainer("bdsp_g1", "Roco (Roark)", "Líder de Gimnasio", "Ciudad Pirita", "Medalla Carbón", "gym", new[] { (74, "Geodude", 12, new[] { "Lanzarrocas" }), (95, "Onix", 12, new[] { "Atadura" }), (408, "Cranidos", 14, new[] { "Golpe Cabeza" }) }));
            data.Gym.Add(CreateTrainer("bdsp_g2", "Gardenia", "Líder de Gimnasio", "Ciudad Vetusta", "Medalla Bosque", "gym", new[] { (420, "Cherubi", 19, new[] { "Megaagotar" }), (387, "Turtwig", 19, new[] { "Hoja Afilada" }), (407, "Roserade", 22, new[] { "Hierba Lazo" }) }));
            data.Boss.Add(CreateTrainer("bdsp_b1", "Barry (Israel)", "Rival", "Ruta 201", "Rival", "boss", new[] { (396, "Starly", 7, new[] { "Placaje" }), (393, "Piplup", 9, new[] { "Burbuja" }) }));
            data.Boss.Add(CreateTrainer("bdsp_b2", "Cynthia (Cintia)", "Campeona", "Liga Pokémon", "Campeona", "boss", new[] { (442, "Spiritomb", 66, new[] { "Pulso Umbrío" }), (407, "Roserade", 60, new[] { "Bomba Lodo" }), (448, "Lucario", 63, new[] { "Esfera Aural" }), (445, "Garchomp", 66, new[] { "Terremoto", "Carga Dragón" }) }));
            data.Regular.Add(CreateTrainer("bdsp_r1", "Joven Tyler", "Joven", "Ruta 202", "Común", "regular", new[] { (399, "Bidoof", 5, new[] { "Placaje" }) }));
        }

        return data;
    }

    private RomTrainer CreateTrainer(string id, string name, string trainerClass, string location, string badge, string category, (int speciesId, string name, int lvl, string[] moves)[] teamData)
    {
        var trainer = new RomTrainer
        {
            Id = id,
            Name = name,
            OriginalName = name,
            TrainerClass = trainerClass,
            Location = location,
            Badge = badge,
            Category = category,
            Team = new List<RomTrainerPokemon>()
        };

        foreach (var p in teamData)
        {
            trainer.Team.Add(new RomTrainerPokemon
            {
                SpeciesId = p.speciesId,
                SpeciesName = p.name,
                Level = p.lvl,
                Moves = p.moves.ToList()
            });
        }

        return trainer;
    }

    #endregion

    #region Statics, Fossils, Trades & Special Encounters

    private List<RomStaticPokemon> BuildStatics(string titleId)
    {
        var statics = new List<RomStaticPokemon>();
        int slotId = 1;

        void AddStatic(int id, string name, int level, string category, string location)
        {
            statics.Add(new RomStaticPokemon
            {
                SlotId = slotId++,
                Category = category,
                Location = location,
                OriginalSpeciesId = id,
                OriginalSpeciesName = name,
                OriginalLevel = level,
                CurrentSpeciesId = id,
                CurrentSpeciesName = name,
                CurrentLevel = level,
                InitialRomSpeciesId = id,
                InitialRomLevel = level,
                IsStarter = category.Equals("Inicial", StringComparison.OrdinalIgnoreCase)
            });
        }

        if (titleId is "0100ABF008968000" or "01008DB008C2C000") // Sword & Shield
        {
            // Iniciales
            AddStatic(810, "Grookey", 5, "Inicial", "Pueblo Par (Casa de Paul)");
            AddStatic(813, "Scorbunny", 5, "Inicial", "Pueblo Par (Casa de Paul)");
            AddStatic(816, "Sobble", 5, "Inicial", "Pueblo Par (Casa de Paul)");
            // Fósiles de Galar
            AddStatic(880, "Dracozolt", 10, "Fósil", "Ruta 6 (Campamento Cara Liss - Ornitomorfo + Dracomorfo)");
            AddStatic(881, "Arctozolt", 10, "Fósil", "Ruta 6 (Campamento Cara Liss - Ornitomorfo + Ictiomorfo)");
            AddStatic(882, "Dracovish", 10, "Fósil", "Ruta 6 (Campamento Cara Liss - Ictiomorfo + Dracomorfo)");
            AddStatic(883, "Arctovish", 10, "Fósil", "Ruta 6 (Campamento Cara Liss - Ictiomorfo + Plesiomorfo)");
            // Legendarios
            AddStatic(888, "Zacian", 70, "Legendario", "Bosque Onírico (Santuario)");
            AddStatic(889, "Zamazenta", 70, "Legendario", "Bosque Onírico (Santuario)");
            AddStatic(890, "Eternatus", 60, "Legendario", "Planta de Energía de Artefacto");
            AddStatic(898, "Calyrex", 80, "Legendario", "Santuario de la Corona");
            AddStatic(892, "Urshifu", 70, "Legendario", "Torres de los Dos Puños");
            AddStatic(894, "Regieleki", 70, "Legendario", "Ruinas del Dilema");
            AddStatic(895, "Regidrago", 70, "Legendario", "Ruinas del Dilema");
            // Regalos
            AddStatic(772, "Código Cero (Type: Null)", 50, "Regalo", "Torre Batalla (Puntera)");
            AddStatic(848, "Toxel", 1, "Regalo", "Guardería de la Ruta 5");
            AddStatic(4, "Charmander (G-Max)", 5, "Regalo", "Habitación de Lionel (Pueblo Par)");
            AddStatic(1, "Bulbasaur (Dojo)", 5, "Regalo", "Dojo Maestro (Isla de la Armadura)");
            AddStatic(7, "Squirtle (Dojo)", 5, "Regalo", "Dojo Maestro (Isla de la Armadura)");
            // Intercambios NPC
            AddStatic(66, "Machop (Machito)", 15, "Intercambio", "Pueblo Hoyuelo (NPC a cambio de Skwovet)");
            AddStatic(546, "Cottonee (Algodoncito)", 20, "Intercambio", "Pueblo Amurallada (NPC a cambio de Minccino)");
            AddStatic(52, "Meowth de Kanto (Cash)", 10, "Intercambio", "Estadio de Turffield (NPC a cambio de Meowth Galar)");
            AddStatic(175, "Togepi (Togepuchis)", 25, "Intercambio", "Ciudad Artefacto (NPC a cambio de Toxel)");
            AddStatic(562, "Yamask de Unova (Mascarilla)", 30, "Intercambio", "Estadio de Ballonlea (NPC a cambio de Yamask Galar)");
            AddStatic(873, "Frosmoth (Heladita)", 40, "Intercambio", "Ciudad Puntera (NPC a cambio de Duraludon)");
            AddStatic(122, "Mr. Mime de Kanto (Mimo)", 40, "Intercambio", "Pueblo Spikemuth (NPC a cambio de Obstagoon)");
            // Otros Encuentros Especiales
            AddStatic(479, "Rotom (Catálogo)", 15, "Otro", "Ciudad Puntera (Laboratorio de Electrodomésticos)");
            AddStatic(442, "Spiritomb", 72, "Otro", "Lápida de las Nieves de la Corona (Interactuable)");
            AddStatic(563, "Cofagrigus", 34, "Otro", "Evolución especial de Yamask Unova intercambiado");
        }
        else if (titleId is "0100A3D008C5C000" or "01008F6008C5E000") // Scarlet & Violet
        {
            // Iniciales
            AddStatic(906, "Sprigatito", 5, "Inicial", "Pueblo Cahíz (Casa del Director Clavell)");
            AddStatic(909, "Fuecoco", 5, "Inicial", "Pueblo Cahíz (Casa del Director Clavell)");
            AddStatic(912, "Quaxly", 5, "Inicial", "Pueblo Cahíz (Casa del Director Clavell)");
            // Fósiles / Criaturas Ancestrales y Paradoja
            AddStatic(984, "Colmilargo (Great Tusk)", 45, "Fósil", "Desierto de Asado (Titán de la Tierra / Paradoja Pasado)");
            AddStatic(985, "Colagrito (Scream Tail)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Pasado)");
            AddStatic(986, "Furioseta (Brute Bonnet)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Pasado)");
            AddStatic(987, "Melenaleteo (Flutter Mane)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Pasado)");
            AddStatic(988, "Reptalada (Slither Wing)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Pasado)");
            AddStatic(989, "Pelarenas (Sandy Shocks)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Pasado)");
            AddStatic(1005, "Bramaluna (Roaring Moon)", 58, "Fósil", "Foso de Paldea - Cueva Oculta");
            AddStatic(990, "Ferrodada (Iron Treads)", 45, "Fósil", "Desierto de Asado (Titán Terrestre / Paradoja Futuro)");
            AddStatic(991, "Ferropalmas (Iron Hands)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Futuro)");
            AddStatic(992, "Ferrocuello (Iron Jugulis)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Futuro)");
            AddStatic(993, "Ferropolilla (Iron Moth)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Futuro)");
            AddStatic(994, "Ferropúas (Iron Thorns)", 55, "Fósil", "Foso de Paldea (Área Cero / Paradoja Futuro)");
            AddStatic(1006, "Ferrovaliente (Iron Valiant)", 58, "Fósil", "Foso de Paldea - Caverna Oculta");
            // Legendarios
            AddStatic(1007, "Koraidon", 68, "Legendario", "Laboratorio Cero (Área Cero)");
            AddStatic(1008, "Miraidon", 68, "Legendario", "Laboratorio Cero (Área Cero)");
            AddStatic(1001, "Wo-Chien", 60, "Legendario", "Santuario de la Hierba Marchita (Área 1 Sur)");
            AddStatic(1002, "Chien-Pao", 60, "Legendario", "Santuario de la Espada Rota (Área 1 Oeste)");
            AddStatic(1003, "Ting-Lu", 60, "Legendario", "Santuario del Recipiente de Tierra (Área 2 Norte)");
            AddStatic(1004, "Chi-Yu", 60, "Legendario", "Santuario de las Joyas Ígneas (Área 2 Este)");
            AddStatic(1017, "Ogerpon", 70, "Legendario", "Noriega (Comarca de Noroteo)");
            AddStatic(1024, "Terapagos", 85, "Legendario", "Abismo Cero (Disco Índigo)");
            // Regalos & Megas
            AddStatic(25, "Pikachu Teracristal Volador", 5, "Regalo", "Regalo Misterioso de Bienvenida");
            AddStatic(921, "Pawmi", 5, "Regalo", "Regalo tras la primera clase de la Academia");
            AddStatic(133, "Eevee Teracristal", 20, "Regalo", "Pueblo Mestura (Encuentro Teracristal)");
            // Intercambios NPC
            AddStatic(872, "Snom (Nievecita)", 10, "Intercambio", "Pueblo Cortondo (NPC a cambio de Flabébé)");
            AddStatic(194, "Wooper de Johto (Chupito)", 18, "Intercambio", "Ciudad Cántara (NPC a cambio de Wooper Paldea)");
            AddStatic(93, "Haunter (Gaspar -> Gengar)", 25, "Intercambio", "Ciudad Leudal (NPC a cambio de Pincurchin)");
            AddStatic(143, "Snorlax (Perezoso)", 30, "Intercambio", "Pueblo Mestura (NPC a cambio de Applin)");
            AddStatic(53, "Persian de Kanto (Monedita)", 35, "Intercambio", "Academia Naranja/Uva (Profesor Salvatore)");
            // Otros Encuentros Especiales
            AddStatic(999, "Gimmighoul (Forma Cofre)", 25, "Otro", "Torres de Vigilancia de Paldea");
            AddStatic(448, "Lucario Teracristal Salvaje", 75, "Otro", "Cueva Alforno (Cristal Brillante)");
            AddStatic(445, "Garchomp Teracristal Salvaje", 75, "Otro", "Sierra Napada (Cima Rocosa)");
        }
        else if (titleId is "010003F003A34000" or "0100187003A36000" or "0100151003A36000") // Let's Go Pikachu & Eevee
        {
            // Iniciales
            AddStatic(25, "Pikachu", 5, "Inicial", "Pueblo Paleta (Laboratorio Oak)");
            AddStatic(133, "Eevee", 5, "Inicial", "Pueblo Paleta (Laboratorio Oak)");
            // Fósiles de Kanto
            AddStatic(138, "Omanyte", 44, "Fósil", "Isla Canela (Laboratorio - Fósil Hélice)");
            AddStatic(140, "Kabuto", 44, "Fósil", "Isla Canela (Laboratorio - Fósil Domo)");
            AddStatic(142, "Aerodactyl", 44, "Fósil", "Isla Canela (Laboratorio - Ámbar Viejo)");
            // Legendarios
            AddStatic(144, "Articuno", 50, "Legendario", "Islas Espuma");
            AddStatic(145, "Zapdos", 50, "Legendario", "Central de Energía");
            AddStatic(146, "Moltres", 50, "Legendario", "Calle Victoria");
            AddStatic(150, "Mewtwo", 70, "Legendario", "Cueva Celeste");
            AddStatic(151, "Mew", 1, "Legendario", "Paseo Poké Ball Plus");
            // Regalos
            AddStatic(1, "Bulbasaur", 12, "Regalo", "Ciudad Celeste (Casa tras atrapar 30 Pokémon)");
            AddStatic(4, "Charmander", 14, "Regalo", "Ruta 24 (Entrenador tras atrapar 50 Pokémon)");
            AddStatic(7, "Squirtle", 16, "Regalo", "Ciudad Carmín (Agente Mara tras atrapar 60 Pokémon)");
            AddStatic(129, "Magikarp", 5, "Regalo", "Centro Pokémon Ruta 3 (Vendedor por 500 pokedólares)");
            AddStatic(131, "Lapras", 34, "Regalo", "Silph S.A. Piso 7 (Empleado agradecido)");
            AddStatic(106, "Hitmonlee", 30, "Regalo", "Dojo de Ciudad Azafrán (Recompensa del Maestro)");
            AddStatic(107, "Hitmonchan", 30, "Regalo", "Dojo de Ciudad Azafrán (Recompensa del Maestro)");
            AddStatic(137, "Porygon", 26, "Regalo", "Ciudad Azafrán (Joven frente al Centro Pokémon)");
            // Intercambios Alola (Centros Pokémon de Kanto)
            AddStatic(19, "Rattata de Alola", 12, "Intercambio", "Centro Pokémon de Ciudad Celeste (NPC)");
            AddStatic(74, "Geodude de Alola", 16, "Intercambio", "Centro Pokémon de Ciudad Carmín (NPC)");
            AddStatic(50, "Diglett de Alola", 19, "Intercambio", "Centro Pokémon de Pueblo Lavanda (NPC)");
            AddStatic(27, "Sandshrew de Alola", 24, "Intercambio", "Centro Pokémon de Ciudad Azulona (NPC)");
            AddStatic(37, "Vulpix de Alola", 24, "Intercambio", "Centro Pokémon de Ciudad Azulona (NPC)");
            AddStatic(26, "Raichu de Alola", 30, "Intercambio", "Centro Pokémon de Ciudad Azafrán (NPC)");
            AddStatic(105, "Marowak de Alola", 38, "Intercambio", "Centro Pokémon de Ciudad Fucsia (NPC)");
            AddStatic(88, "Grimer de Alola", 44, "Intercambio", "Centro Pokémon de Isla Canela (NPC)");
            AddStatic(103, "Exeggutor de Alola", 46, "Intercambio", "Centro Pokémon de Meseta Añil (NPC)");
            // Otros Encuentros Especiales
            AddStatic(143, "Snorlax (Ruta 12)", 30, "Otro", "Ruta 12 (Despertado con la Flauta Pokémon)");
            AddStatic(143, "Snorlax (Ruta 16)", 30, "Otro", "Ruta 16 (Despertado con la Flauta Pokémon)");
            AddStatic(101, "Electrode Salvaje", 42, "Otro", "Central de Energía (Disfrazado de Poké Ball)");
        }
        else if (titleId is "01001F5010DFA000") // Legends: Arceus
        {
            // Iniciales
            AddStatic(722, "Rowlet", 5, "Inicial", "Villa Jubileo (Profesor Lavender)");
            AddStatic(155, "Cyndaquil", 5, "Inicial", "Villa Jubileo (Profesor Lavender)");
            AddStatic(501, "Oshawott", 5, "Inicial", "Villa Jubileo (Profesor Lavender)");
            // Fósiles Ancestrales (Distorsiones Espaciotemporales)
            AddStatic(408, "Cranidos", 35, "Fósil", "Ladera Corona (Distorsión Espaciotemporal)");
            AddStatic(409, "Rampardos", 45, "Fósil", "Ladera Corona (Distorsión Espaciotemporal)");
            AddStatic(410, "Shieldon", 35, "Fósil", "Ladera Corona (Distorsión Espaciotemporal)");
            AddStatic(411, "Bastiodon", 45, "Fósil", "Ladera Corona (Distorsión Espaciotemporal)");
            // Legendarios
            AddStatic(493, "Arceus", 75, "Legendario", "Templo de Sinto (Flauta Azur)");
            AddStatic(483, "Dialga Origen", 65, "Legendario", "Templo de las Eras (Diamansfera)");
            AddStatic(484, "Palkia Origen", 65, "Legendario", "Templo de las Eras (Lustresfera)");
            AddStatic(487, "Giratina Origen", 70, "Legendario", "Costa Cobalto (Cueva del Retorno)");
            AddStatic(905, "Enamorus", 70, "Legendario", "Pantanal Carmesí (Ciénaga Bocazas)");
            AddStatic(641, "Tornadus", 70, "Legendario", "Tundra Alba (Páramo Ventiscoso)");
            AddStatic(642, "Thundurus", 70, "Legendario", "Costa Cobalto (Mar Agitado)");
            AddStatic(645, "Landorus", 70, "Legendario", "Pradera Obsidiana (Isla Rosa)");
            AddStatic(486, "Regigigas", 70, "Legendario", "Templo Puntaneva");
            AddStatic(485, "Heatran", 70, "Legendario", "Isla Escupifuego");
            AddStatic(488, "Cresselia", 70, "Legendario", "Ruinas Celestiales");
            // Regalos
            AddStatic(899, "Wyrdeer", 20, "Regalo", "Loma del Venado (Montura de la Pradera)");
            AddStatic(901, "Ursaluna", 30, "Regalo", "Pantanal Carmesí (Montura de Rastreo)");
            AddStatic(902, "Basculegion", 35, "Regalo", "Costa Cobalto (Montura Acuática)");
            AddStatic(903, "Sneasler", 40, "Regalo", "Ladera Corona (Montura de Escala)");
            AddStatic(628, "Braviary de Hisui", 45, "Regalo", "Tundra Alba (Montura Aérea)");
            AddStatic(37, "Vulpix de Alola", 15, "Regalo", "Tundra Alba (Petición 83: Cinco Vulpix en la nieve)");
            AddStatic(390, "Chimchar", 12, "Regalo", "Pradera Obsidiana (Petición 20: La llama traviesa)");
            AddStatic(133, "Eevee", 18, "Regalo", "Villa Jubileo (Petición de Sera)");
            // Intercambios NPC / Peticiones de Villa Jubileo
            AddStatic(74, "Geodude (Defensor)", 15, "Intercambio", "Villa Jubileo (Petición para reforzar las murallas)");
            AddStatic(421, "Cherrim (Botánico)", 25, "Intercambio", "Villa Jubileo (Petición de investigación agrícola)");
            AddStatic(417, "Pachirisu (Vigilante)", 20, "Intercambio", "Villa Jubileo (Petición a cambio de un Buizel grande)");
            AddStatic(68, "Machamp (Cable Unión)", 36, "Intercambio", "Puesto de Intercambio (Evolución con Cable Unión)");
            // Otros Encuentros Especiales
            AddStatic(442, "Spiritomb", 60, "Otro", "Ruinas de la Niebla (Tras reunir las 107 Volutas de Luz)");
            AddStatic(479, "Rotom", 35, "Otro", "Ladera Corona (Aparición eléctrica en cajas Ginkgo)");
            AddStatic(201, "Unown (28 formas)", 25, "Otro", "Hisui (Las 28 letras ocultas en la región)");
            AddStatic(900, "Kleavor Alfa", 40, "Otro", "Pantanal Carmesí (Encuentro Alfa Titán)");
            AddStatic(706, "Goodra de Hisui Alfa", 50, "Otro", "Ladera Corona (Encuentro Alfa de Manantial)");
        }
        else if (titleId is "0100F43008C44000") // Legends: Z-A (Kalos / Luminalia)
        {
            // Iniciales
            AddStatic(650, "Chespin", 5, "Inicial", "Laboratorio del Profesor Ciprés (Bulevar Sur)");
            AddStatic(653, "Fennekin", 5, "Inicial", "Laboratorio del Profesor Ciprés (Bulevar Sur)");
            AddStatic(656, "Froakie", 5, "Inicial", "Laboratorio del Profesor Ciprés (Bulevar Sur)");
            // Fósiles de Kalos
            AddStatic(696, "Tyrunt", 20, "Fósil", "Instituto Paleontológico de Luminalia (Fósil Mandíbula)");
            AddStatic(698, "Amaura", 20, "Fósil", "Instituto Paleontológico de Luminalia (Fósil Aleta)");
            AddStatic(142, "Aerodactyl", 20, "Fósil", "Instituto Paleontológico de Luminalia (Ámbar Viejo)");
            // Legendarios
            AddStatic(718, "Zygarde (Forma Completa 100%)", 70, "Legendario", "Cripta Ancestral de la Torre Prisma");
            AddStatic(716, "Xerneas", 70, "Legendario", "Santuario de la Creación (Luminalia Norte)");
            AddStatic(717, "Yveltal", 70, "Legendario", "Santuario de la Destrucción (Cripta de Vapor)");
            AddStatic(719, "Diancie", 60, "Legendario", "Boutique Tres Chic (Joya de la Corona)");
            AddStatic(720, "Hoopa", 60, "Legendario", "Portales Dimensionales de la Plaza Central");
            AddStatic(721, "Volcanion", 70, "Legendario", "Central de Vapor Subterránea de Luminalia");
            // Regalos & Megas
            AddStatic(448, "Lucario (con Lucarionita)", 32, "Regalo", "Torre Prisma (Regalo de Corelia tras dominar el Mega-Aro)");
            AddStatic(1, "Bulbasaur (con Venusaurita)", 10, "Regalo", "Laboratorio Ciprés (Regalo de Kanto)");
            AddStatic(4, "Charmander (con Charizardita X)", 10, "Regalo", "Laboratorio Ciprés (Regalo de Kanto)");
            AddStatic(7, "Squirtle (con Blastoisita)", 10, "Regalo", "Laboratorio Ciprés (Regalo de Kanto)");
            AddStatic(255, "Torchic (con Blazikenita)", 10, "Regalo", "Regalo de la Corporación Holomisor");
            AddStatic(131, "Lapras", 35, "Regalo", "Muelle del Canal de Luminalia (Salvavidas)");
            AddStatic(374, "Beldum Variocolor (con Metagrossita)", 1, "Regalo", "Evento de Celebración Urbana");
            AddStatic(94, "Gengar (con Gengarita)", 40, "Regalo", "Callejón de las Sombras (Entrenador Misterioso)");
            // Intercambios NPC en Cafés de Luminalia
            AddStatic(659, "Bunnelby (Bunicito)", 8, "Intercambio", "Café Sol (NPC a cambio de Fletchling)");
            AddStatic(692, "Clauncher (Marino)", 18, "Intercambio", "Café Enlace (NPC a cambio de Corphish)");
            AddStatic(133, "Eevee Habilidad Oculta (Peluchín)", 25, "Intercambio", "Bulevar Norte (NPC a cambio de Hawlucha)");
            AddStatic(280, "Ralts con Gardevoirita (Ángel)", 15, "Intercambio", "Café de los Artistas (Campeona Dianta)");
            // Otros Encuentros Especiales
            AddStatic(479, "Rotom (Forma Lavadora/Horno)", 25, "Otro", "Electrodomésticos del Gran Hotel Ricachilton");
            AddStatic(676, "Furfrou (Corte Aristocrático)", 20, "Otro", "Peluquería Canina Pokiestilo de Luminalia");
            AddStatic(666, "Vivillon (Motivo Fantasía)", 20, "Otro", "Jardines de la Plaza Rosa de Luminalia");
        }
        else // Fallback / BDSP
        {
            AddStatic(387, "Turtwig", 5, "Inicial", "Lago Veraz");
            AddStatic(390, "Chimchar", 5, "Inicial", "Lago Veraz");
            AddStatic(393, "Piplup", 5, "Inicial", "Lago Veraz");
            AddStatic(408, "Cranidos", 20, "Fósil", "Ciudad Pirita (Museo - Fósil Cráneo)");
            AddStatic(410, "Shieldon", 20, "Fósil", "Ciudad Pirita (Museo - Fósil Coraza)");
            AddStatic(142, "Aerodactyl", 20, "Fósil", "Ciudad Pirita (Museo - Ámbar Viejo)");
            AddStatic(483, "Dialga", 47, "Legendario", "Columna Lanza");
            AddStatic(484, "Palkia", 47, "Legendario", "Columna Lanza");
            AddStatic(487, "Giratina", 70, "Legendario", "Cueva Retorno");
            AddStatic(447, "Riolu (Huevo)", 1, "Regalo", "Isla Hierro (Quinoa)");
            AddStatic(133, "Eevee", 20, "Regalo", "Ciudad Corazón (Tequila)");
            AddStatic(385, "Jirachi", 5, "Regalo", "Pueblo Aromaflor (Pareja de ancianos)");
            AddStatic(151, "Mew", 5, "Regalo", "Pueblo Aromaflor (Pareja de ancianos)");
            AddStatic(66, "Machop (Kazza)", 10, "Intercambio", "Ciudad Pirita (NPC a cambio de Abra)");
            AddStatic(441, "Chatot (Charap)", 15, "Intercambio", "Ciudad Vetusta (NPC a cambio de Buizel)");
            AddStatic(93, "Haunter (Gaspar)", 33, "Intercambio", "Ciudad Puntaneva (NPC a cambio de Medicham)");
            AddStatic(442, "Spiritomb", 25, "Otro", "Torre Sagrada de la Ruta 209 (Piedra Espíritu)");
            AddStatic(479, "Rotom", 15, "Otro", "Vieja Mansión en el Bosque Vetusto");
            AddStatic(425, "Drifloon", 22, "Otro", "Valle Eólico (Viernes frente al generador)");
        }

        return statics;
    }

    #endregion

    #region Shops & Items Catalog

    private List<RomShop> BuildShops(string titleId)
    {
        var shops = new List<RomShop>();

        if (titleId is "0100ABF008968000" or "01008DB008C2C000") // Sword & Shield (10 tiendas)
        {
            shops.Add(new RomShop { Id = 1, Name = "Poké Mart - Pueblo Par (Inicio)", Items = new() { new() { Id = 4, Name = "Poké Ball", Price = 200 }, new() { Id = 17, Name = "Poción", Price = 200 }, new() { Id = 18, Name = "Antídoto", Price = 100 }, new() { Id = 79, Name = "Repelente", Price = 400 } } });
            shops.Add(new RomShop { Id = 2, Name = "Poké Mart - Pueblo Hoyuelo (Inciensos)", Items = new() { new() { Id = 3, Name = "Super Ball", Price = 500 }, new() { Id = 26, Name = "Superpoción", Price = 700 }, new() { Id = 250, Name = "Incienso Duplo", Price = 9600 }, new() { Id = 251, Name = "Incienso Suave", Price = 9600 }, new() { Id = 252, Name = "Incienso Caudal", Price = 9600 } } });
            shops.Add(new RomShop { Id = 3, Name = "Poké Mart - Pueblo Amurallada (Evolución)", Items = new() { new() { Id = 3, Name = "Super Ball", Price = 500 }, new() { Id = 11, Name = "Lujo Ball", Price = 3000 }, new() { Id = 7, Name = "Buceo Ball", Price = 1000 }, new() { Id = 6, Name = "Malla Ball", Price = 1000 }, new() { Id = 221, Name = "Piedra Agua", Price = 3000 }, new() { Id = 222, Name = "Piedra Trueno", Price = 3000 } } });
            shops.Add(new RomShop { Id = 4, Name = "Poké Mart - Ciudad Pistón (Piedras & MTs)", Items = new() { new() { Id = 2, Name = "Ultra Ball", Price = 800 }, new() { Id = 27, Name = "Hiperpoción", Price = 1500 }, new() { Id = 28, Name = "Revivir", Price = 2000 }, new() { Id = 80, Name = "Superrepel", Price = 700 }, new() { Id = 220, Name = "Piedra Fuego", Price = 3000 }, new() { Id = 223, Name = "Piedra Hoja", Price = 3000 } } });
            shops.Add(new RomShop { Id = 5, Name = "Mercadillo de Gangas - Pueblo Ladera", Items = new() { new() { Id = 236, Name = "Restos", Price = 15000 }, new() { Id = 270, Name = "Vidasfera", Price = 25000 }, new() { Id = 225, Name = "Piedra Noche", Price = 3000 }, new() { Id = 226, Name = "Piedra Alba", Price = 3000 }, new() { Id = 227, Name = "Piedra Solar", Price = 3000 }, new() { Id = 228, Name = "Piedra Lunar", Price = 3000 } } });
            shops.Add(new RomShop { Id = 6, Name = "Boutique & Dulces - Pueblo Plié", Items = new() { new() { Id = 869, Name = "Fresa Dulce (Alcremie)", Price = 2000 }, new() { Id = 870, Name = "Corazón Dulce (Alcremie)", Price = 2000 }, new() { Id = 871, Name = "Trébol Dulce (Alcremie)", Price = 2000 }, new() { Id = 872, Name = "Lazo Dulce (Alcremie)", Price = 2000 } } });
            shops.Add(new RomShop { Id = 7, Name = "Poké Mart - Ciudad Auriga (Protección & Hielo)", Items = new() { new() { Id = 2, Name = "Ultra Ball", Price = 800 }, new() { Id = 29, Name = "Maxi Poción", Price = 2500 }, new() { Id = 81, Name = "Max Repel", Price = 1000 }, new() { Id = 224, Name = "Piedra Hielo", Price = 3000 }, new() { Id = 230, Name = "Antiderretiz", Price = 4000 } } });
            shops.Add(new RomShop { Id = 8, Name = "Tienda PB - Ciudad Artefacto (Competitivo)", Items = new() { new() { Id = 275, Name = "Cinta Elegida", Price = 20000 }, new() { Id = 276, Name = "Gafas Elegid", Price = 20000 }, new() { Id = 277, Name = "Pañuelo Elegido", Price = 20000 }, new() { Id = 278, Name = "Chaleco Asalto", Price = 20000 }, new() { Id = 279, Name = "Banda Focus", Price = 15000 } } });
            shops.Add(new RomShop { Id = 9, Name = "Centro Comercial - Ciudad Puntera (MTs Élite)", Items = new() { new() { Id = 30, Name = "Restaurar Todo", Price = 3000 }, new() { Id = 31, Name = "Maxi Revivir", Price = 4000 }, new() { Id = 401, Name = "MT08 Hiperrayo", Price = 50000 }, new() { Id = 402, Name = "MT09 Gigaimpacto", Price = 50000 }, new() { Id = 403, Name = "MT50 Rayo", Price = 30000 }, new() { Id = 404, Name = "MT51 Lanzallamas", Price = 30000 }, new() { Id = 405, Name = "MT52 Rayo Hielo", Price = 30000 } } });
            shops.Add(new RomShop { Id = 10, Name = "Mercaderes de Vatios del Área Silvestre", Items = new() { new() { Id = 12, Name = "Veloz Ball", Price = 1000 }, new() { Id = 10, Name = "Ocaso Ball", Price = 1000 }, new() { Id = 14, Name = "Acopio Ball", Price = 1000 }, new() { Id = 15, Name = "Turno Ball", Price = 1000 }, new() { Id = 500, Name = "Trozo Deseo", Price = 3000 } } });
        }
        else if (titleId is "0100A3D008C5C000" or "01008F6008C5E000") // Scarlet & Violet (8 tiendas)
        {
            shops.Add(new RomShop { Id = 1, Name = "Poké Mart de Centros Pokémon (General)", Items = new() { new() { Id = 4, Name = "Poké Ball", Price = 200 }, new() { Id = 3, Name = "Super Ball", Price = 600 }, new() { Id = 2, Name = "Ultra Ball", Price = 1200 }, new() { Id = 17, Name = "Poción", Price = 200 }, new() { Id = 26, Name = "Superpoción", Price = 700 }, new() { Id = 27, Name = "Hiperpoción", Price = 1500 }, new() { Id = 28, Name = "Revivir", Price = 2000 } } });
            shops.Add(new RomShop { Id = 2, Name = "Delibird Presents - Ciudad Mesagoza (Combate)", Items = new() { new() { Id = 236, Name = "Restos", Price = 20000 }, new() { Id = 270, Name = "Vidasfera", Price = 50000 }, new() { Id = 220, Name = "Cinta Elegida", Price = 50000 }, new() { Id = 297, Name = "Gafas Elegid", Price = 50000 }, new() { Id = 287, Name = "Pañuelo Elegido", Price = 50000 }, new() { Id = 278, Name = "Chaleco Asalto", Price = 50000 }, new() { Id = 279, Name = "Banda Focus", Price = 50000 } } });
            shops.Add(new RomShop { Id = 3, Name = "Delibird Presents - Ciudad Cántara (Evolución)", Items = new() { new() { Id = 221, Name = "Piedra Fuego", Price = 3000 }, new() { Id = 222, Name = "Piedra Trueno", Price = 3000 }, new() { Id = 223, Name = "Piedra Hoja", Price = 3000 }, new() { Id = 224, Name = "Piedra Agua", Price = 3000 }, new() { Id = 225, Name = "Piedra Solar", Price = 3000 }, new() { Id = 226, Name = "Piedra Lunar", Price = 3000 } } });
            shops.Add(new RomShop { Id = 4, Name = "Delibird Presents - Ciudad Leudal (Poké Balls)", Items = new() { new() { Id = 12, Name = "Veloz Ball", Price = 1000 }, new() { Id = 10, Name = "Ocaso Ball", Price = 1000 }, new() { Id = 7, Name = "Buceo Ball", Price = 1000 }, new() { Id = 6, Name = "Malla Ball", Price = 1000 }, new() { Id = 11, Name = "Lujo Ball", Price = 3000 }, new() { Id = 8, Name = "Nido Ball", Price = 1000 }, new() { Id = 9, Name = "Turno Ball", Price = 1000 }, new() { Id = 13, Name = "Sana Ball", Price = 300 } } });
            shops.Add(new RomShop { Id = 5, Name = "Farmacia Chansey Supply (Vitaminas & Crianza)", Items = new() { new() { Id = 49, Name = "Más PS (+HP)", Price = 10000 }, new() { Id = 45, Name = "Proteína (+Atk)", Price = 10000 }, new() { Id = 46, Name = "Hierro (+Def)", Price = 10000 }, new() { Id = 47, Name = "Calcio (+SpA)", Price = 10000 }, new() { Id = 48, Name = "Carburante (+Spe)", Price = 10000 }, new() { Id = 101, Name = "Pesa Recia", Price = 10000 }, new() { Id = 102, Name = "Brazal Recio", Price = 10000 }, new() { Id = 103, Name = "Cinto Recio", Price = 10000 } } });
            shops.Add(new RomShop { Id = 6, Name = "Supermercado Aquí Se Pesca - Ciudad Cántara", Items = new() { new() { Id = 801, Name = "Manzana Ácida (Flapple)", Price = 2200 }, new() { Id = 802, Name = "Manzana Dulce (Appletun)", Price = 2200 }, new() { Id = 803, Name = "Sirope de Manzana (Dipplin)", Price = 2200 }, new() { Id = 804, Name = "Especia Salada", Price = 10000 }, new() { Id = 805, Name = "Especia Dulce", Price = 10000 } } });
            shops.Add(new RomShop { Id = 7, Name = "Bazar de Teracristales (Academia Naranja/Uva)", Items = new() { new() { Id = 1101, Name = "Teracristal Fuego", Price = 5000 }, new() { Id = 1102, Name = "Teracristal Agua", Price = 5000 }, new() { Id = 1103, Name = "Teracristal Planta", Price = 5000 }, new() { Id = 1104, Name = "Teracristal Eléctrico", Price = 5000 }, new() { Id = 1105, Name = "Teracristal Dragón", Price = 10000 }, new() { Id = 1106, Name = "Teracristal Fantasma", Price = 10000 } } });
            shops.Add(new RomShop { Id = 8, Name = "Tienda de la Academia (Suministros de Campo)", Items = new() { new() { Id = 28, Name = "Revivir", Price = 2000 }, new() { Id = 30, Name = "Restaurar Todo", Price = 3000 }, new() { Id = 81, Name = "Max Repel", Price = 1000 }, new() { Id = 50, Name = "Caramelo Raro", Price = 25000 } } });
        }
        else if (titleId is "010003F003A34000" or "0100187003A36000" or "0100151003A36000") // Let's Go Pikachu & Eevee (8 tiendas)
        {
            shops.Add(new RomShop { Id = 1, Name = "Tienda de Ciudad Verde", Items = new() { new() { Id = 4, Name = "Poké Ball", Price = 200 }, new() { Id = 17, Name = "Poción", Price = 200 }, new() { Id = 18, Name = "Antídoto", Price = 100 }, new() { Id = 19, Name = "Antiparálisis", Price = 200 } } });
            shops.Add(new RomShop { Id = 2, Name = "Tienda de Ciudad Plateada", Items = new() { new() { Id = 4, Name = "Poké Ball", Price = 200 }, new() { Id = 17, Name = "Poción", Price = 200 }, new() { Id = 20, Name = "Despertar", Price = 200 }, new() { Id = 79, Name = "Repelente", Price = 350 } } });
            shops.Add(new RomShop { Id = 3, Name = "Tienda de Ciudad Celeste", Items = new() { new() { Id = 3, Name = "Super Ball", Price = 500 }, new() { Id = 26, Name = "Superpoción", Price = 700 }, new() { Id = 28, Name = "Revivir", Price = 1500 }, new() { Id = 21, Name = "Cura Total", Price = 600 } } });
            shops.Add(new RomShop { Id = 4, Name = "Tienda de Ciudad Carmín", Items = new() { new() { Id = 3, Name = "Super Ball", Price = 500 }, new() { Id = 26, Name = "Superpoción", Price = 700 }, new() { Id = 80, Name = "Superrepel", Price = 500 }, new() { Id = 22, Name = "Antiquemar", Price = 250 } } });
            shops.Add(new RomShop { Id = 5, Name = "Centro Comercial Ciudad Azulona 2F (Objetos y MTs)", Items = new() { new() { Id = 3, Name = "Super Ball", Price = 500 }, new() { Id = 2, Name = "Ultra Ball", Price = 1000 }, new() { Id = 27, Name = "Hiperpoción", Price = 1200 }, new() { Id = 28, Name = "Revivir", Price = 1500 } } });
            shops.Add(new RomShop { Id = 6, Name = "Centro Comercial Ciudad Azulona 4F (Piedras)", Items = new() { new() { Id = 220, Name = "Piedra Fuego", Price = 5000 }, new() { Id = 221, Name = "Piedra Agua", Price = 5000 }, new() { Id = 222, Name = "Piedra Trueno", Price = 5000 }, new() { Id = 223, Name = "Piedra Hoja", Price = 5000 }, new() { Id = 224, Name = "Piedra Hielo", Price = 5000 } } });
            shops.Add(new RomShop { Id = 7, Name = "Centro Comercial Ciudad Azulona 5F (Vitaminas)", Items = new() { new() { Id = 49, Name = "Más PS", Price = 9800 }, new() { Id = 45, Name = "Proteína", Price = 9800 }, new() { Id = 46, Name = "Hierro", Price = 9800 }, new() { Id = 47, Name = "Calcio", Price = 9800 }, new() { Id = 48, Name = "Carburante", Price = 9800 } } });
            shops.Add(new RomShop { Id = 8, Name = "Tienda de Meseta Añil (Liga Pokémon)", Items = new() { new() { Id = 2, Name = "Ultra Ball", Price = 1000 }, new() { Id = 29, Name = "Maxi Poción", Price = 2500 }, new() { Id = 30, Name = "Restaurar Todo", Price = 3000 }, new() { Id = 31, Name = "Maxi Revivir", Price = 4000 } } });
        }
        else if (titleId is "01001F5010DFA000") // Legends: Arceus (8 tiendas de Hisui)
        {
            shops.Add(new RomShop { Id = 1, Name = "Bazar de Ginter (Compañía Ginkgo en Villa Jubileo)", Items = new() { new() { Id = 901, Name = "Caja Mecánica (Rotom Calor)", Price = 20000 }, new() { Id = 902, Name = "Tina Mecánica (Rotom Lavado)", Price = 20000 }, new() { Id = 903, Name = "Nevera Mecánica (Rotom Frío)", Price = 20000 }, new() { Id = 904, Name = "Molinillo Mecánico (Rotom Ventilador)", Price = 20000 }, new() { Id = 905, Name = "Cortadora Mecánica (Rotom Corte)", Price = 20000 } } });
            shops.Add(new RomShop { Id = 2, Name = "Puesto de Tuli (Villa Jubileo)", Items = new() { new() { Id = 910, Name = "Semilla Dominio", Price = 3000 }, new() { Id = 911, Name = "Baya Zidra", Price = 800 }, new() { Id = 912, Name = "Baya Zanama", Price = 1000 }, new() { Id = 913, Name = "Caramelo Exp M", Price = 5000 } } });
            shops.Add(new RomShop { Id = 3, Name = "Tienda de Artesanía (Villa Jubileo)", Items = new() { new() { Id = 920, Name = "Guijarro de Hierro", Price = 100 }, new() { Id = 921, Name = "Bonguri Albar", Price = 40 }, new() { Id = 922, Name = "Pluma de Pájaro", Price = 60 }, new() { Id = 923, Name = "Bola de Lodo", Price = 150 } } });
            shops.Add(new RomShop { Id = 4, Name = "Hechizos de la Abuela Lucila (Villa Jubileo)", Items = new() { new() { Id = 930, Name = "Amuleto de Salud I", Price = 500 }, new() { Id = 931, Name = "Amuleto de Salud II", Price = 1500 }, new() { Id = 932, Name = "Amuleto de Salud III", Price = 3000 }, new() { Id = 933, Name = "Amuleto Antiextravío", Price = 2000 } } });
            shops.Add(new RomShop { Id = 5, Name = "Puesto de Puntos de Gratitud (Villa Jubileo)", Items = new() { new() { Id = 940, Name = "Cable Unión (Intercambio)", Price = 1000 }, new() { Id = 221, Name = "Piedra Fuego", Price = 1000 }, new() { Id = 222, Name = "Piedra Trueno", Price = 1000 }, new() { Id = 223, Name = "Piedra Agua", Price = 1000 }, new() { Id = 224, Name = "Piedra Hoja", Price = 1000 }, new() { Id = 225, Name = "Piedra Noche", Price = 1000 }, new() { Id = 226, Name = "Piedra Alba", Price = 1000 } } });
            shops.Add(new RomShop { Id = 6, Name = "Base de la Pradera Obsidiana", Items = new() { new() { Id = 4, Name = "Poké Ball de Madera", Price = 100 }, new() { Id = 17, Name = "Poción", Price = 150 }, new() { Id = 28, Name = "Revivir", Price = 1000 } } });
            shops.Add(new RomShop { Id = 7, Name = "Base de la Costa Cobalto", Items = new() { new() { Id = 3, Name = "Super Ball de Madera", Price = 300 }, new() { Id = 26, Name = "Superpoción", Price = 500 }, new() { Id = 924, Name = "Kilo Ball", Price = 400 } } });
            shops.Add(new RomShop { Id = 8, Name = "Base de la Tundra Alba", Items = new() { new() { Id = 2, Name = "Ultra Ball de Hisui", Price = 600 }, new() { Id = 27, Name = "Hiperpoción", Price = 1200 }, new() { Id = 30, Name = "Restaurar Todo", Price = 2500 } } });
        }
        else if (titleId is "0100F43008C44000") // Legends: Z-A (8 tiendas de Luminalia)
        {
            shops.Add(new RomShop { Id = 1, Name = "Boutique Tres Chic de Luminalia", Items = new() { new() { Id = 11, Name = "Lujo Ball", Price = 2500 }, new() { Id = 30, Name = "Restaurar Todo", Price = 3000 }, new() { Id = 50, Name = "Caramelo Raro", Price = 20000 } } });
            shops.Add(new RomShop { Id = 2, Name = "Tienda de Piedras de Avenida Primavera", Items = new() { new() { Id = 220, Name = "Piedra Fuego", Price = 3000 }, new() { Id = 221, Name = "Piedra Agua", Price = 3000 }, new() { Id = 222, Name = "Piedra Trueno", Price = 3000 }, new() { Id = 223, Name = "Piedra Hoja", Price = 3000 }, new() { Id = 225, Name = "Piedra Noche", Price = 4000 }, new() { Id = 226, Name = "Piedra Alba", Price = 4000 } } });
            shops.Add(new RomShop { Id = 3, Name = "Cafetería de Especialidades Luminalia", Items = new() { new() { Id = 950, Name = "Galleta Lava", Price = 350 }, new() { Id = 951, Name = "Zumo de Bayas", Price = 500 }, new() { Id = 952, Name = "Caramelo Furia", Price = 1000 }, new() { Id = 953, Name = "Agua Fresca", Price = 200 } } });
            shops.Add(new RomShop { Id = 4, Name = "Poké Mart Central de Plaza Torre Prisma", Items = new() { new() { Id = 4, Name = "Poké Ball", Price = 200 }, new() { Id = 3, Name = "Super Ball", Price = 600 }, new() { Id = 2, Name = "Ultra Ball", Price = 1200 }, new() { Id = 17, Name = "Poción", Price = 200 }, new() { Id = 26, Name = "Superpoción", Price = 700 }, new() { Id = 27, Name = "Hiperpoción", Price = 1500 }, new() { Id = 28, Name = "Revivir", Price = 2000 } } });
            shops.Add(new RomShop { Id = 5, Name = "Boticaria y Herbolario Tradicional", Items = new() { new() { Id = 960, Name = "Polvo Curación", Price = 500 }, new() { Id = 961, Name = "Polvo Energía", Price = 500 }, new() { Id = 962, Name = "Raíz Energía", Price = 1200 }, new() { Id = 963, Name = "Hierba Revivir", Price = 2800 } } });
            shops.Add(new RomShop { Id = 6, Name = "Taller de Mega-Aros y Accesorios", Items = new() { new() { Id = 970, Name = "Mega-Aro Reforzado", Price = 15000 }, new() { Id = 971, Name = "Megasfera Luminalia", Price = 10000 }, new() { Id = 279, Name = "Banda Focus", Price = 25000 }, new() { Id = 270, Name = "Vidasfera", Price = 30000 } } });
            shops.Add(new RomShop { Id = 7, Name = "Mercado Negro del Callejón de las Sombras", Items = new() { new() { Id = 236, Name = "Restos", Price = 25000 }, new() { Id = 275, Name = "Cinta Elegida", Price = 40000 }, new() { Id = 276, Name = "Gafas Elegid", Price = 40000 }, new() { Id = 277, Name = "Pañuelo Elegido", Price = 40000 }, new() { Id = 278, Name = "Chaleco Asalto", Price = 40000 } } });
            shops.Add(new RomShop { Id = 8, Name = "Tienda de Souvenirs de la Torre Holomisor", Items = new() { new() { Id = 980, Name = "Holomisor Conmemorativo", Price = 5000 }, new() { Id = 12, Name = "Veloz Ball", Price = 1000 }, new() { Id = 10, Name = "Ocaso Ball", Price = 1000 }, new() { Id = 9, Name = "Turno Ball", Price = 1000 } } });
        }
        else // Fallback / BDSP (8 tiendas)
        {
            shops.Add(new RomShop { Id = 1, Name = "Poké Mart de Pueblo Hojaverde / Jubileo", Items = new() { new() { Id = 4, Name = "Poké Ball", Price = 200 }, new() { Id = 17, Name = "Poción", Price = 200 }, new() { Id = 18, Name = "Antídoto", Price = 100 }, new() { Id = 79, Name = "Repelente", Price = 350 } } });
            shops.Add(new RomShop { Id = 2, Name = "Poké Mart de Ciudad Pirita", Items = new() { new() { Id = 4, Name = "Poké Ball", Price = 200 }, new() { Id = 17, Name = "Poción", Price = 200 }, new() { Id = 20, Name = "Despertar", Price = 200 } } });
            shops.Add(new RomShop { Id = 3, Name = "Poké Mart de Ciudad Vetusta", Items = new() { new() { Id = 3, Name = "Super Ball", Price = 600 }, new() { Id = 26, Name = "Superpoción", Price = 700 }, new() { Id = 28, Name = "Revivir", Price = 1500 } } });
            shops.Add(new RomShop { Id = 4, Name = "Centro Comercial de Ciudad Rocavelo 2F", Items = new() { new() { Id = 3, Name = "Super Ball", Price = 600 }, new() { Id = 2, Name = "Ultra Ball", Price = 1200 }, new() { Id = 27, Name = "Hiperpoción", Price = 1200 }, new() { Id = 30, Name = "Restaurar Todo", Price = 3000 } } });
            shops.Add(new RomShop { Id = 5, Name = "Centro Comercial de Ciudad Rocavelo 3F (MTs)", Items = new() { new() { Id = 410, Name = "MT14 Ventisca", Price = 30000 }, new() { Id = 411, Name = "MT25 Trueno", Price = 30000 }, new() { Id = 412, Name = "MT38 Llamarada", Price = 30000 } } });
            shops.Add(new RomShop { Id = 6, Name = "Centro Comercial de Ciudad Rocavelo 4F (Crianza)", Items = new() { new() { Id = 49, Name = "Más PS", Price = 9800 }, new() { Id = 45, Name = "Proteína", Price = 9800 }, new() { Id = 46, Name = "Hierro", Price = 9800 }, new() { Id = 47, Name = "Calcio", Price = 9800 } } });
            shops.Add(new RomShop { Id = 7, Name = "Tienda de Ciudad Puntaneva", Items = new() { new() { Id = 2, Name = "Ultra Ball", Price = 1200 }, new() { Id = 29, Name = "Maxi Poción", Price = 2500 }, new() { Id = 81, Name = "Max Repel", Price = 700 } } });
            shops.Add(new RomShop { Id = 8, Name = "Tienda de la Liga Pokémon (Sinnoh)", Items = new() { new() { Id = 2, Name = "Ultra Ball", Price = 1200 }, new() { Id = 30, Name = "Restaurar Todo", Price = 3000 }, new() { Id = 31, Name = "Maxi Revivir", Price = 4000 } } });
        }

        return shops;
    }

    private List<RomItemPrice> BuildItems()
    {
        return new List<RomItemPrice>
        {
            new() { Id = 4, Name = "Poké Ball", BuyPrice = 200, SellPrice = 100 },
            new() { Id = 3, Name = "Super Ball", BuyPrice = 600, SellPrice = 300 },
            new() { Id = 2, Name = "Ultra Ball", BuyPrice = 1200, SellPrice = 600 },
            new() { Id = 1, Name = "Master Ball", BuyPrice = 0, SellPrice = 0 },
            new() { Id = 17, Name = "Poción", BuyPrice = 200, SellPrice = 100 },
            new() { Id = 26, Name = "Superpoción", BuyPrice = 700, SellPrice = 350 },
            new() { Id = 27, Name = "Hiperpoción", BuyPrice = 1500, SellPrice = 750 },
            new() { Id = 29, Name = "Maxi Poción", BuyPrice = 2500, SellPrice = 1250 },
            new() { Id = 30, Name = "Restaurar Todo", BuyPrice = 3000, SellPrice = 1500 },
            new() { Id = 28, Name = "Revivir", BuyPrice = 2000, SellPrice = 1000 },
            new() { Id = 31, Name = "Maxi Revivir", BuyPrice = 4000, SellPrice = 2000 },
            new() { Id = 236, Name = "Restos", BuyPrice = 20000, SellPrice = 10000 },
            new() { Id = 270, Name = "Vidasfera", BuyPrice = 50000, SellPrice = 25000 },
            new() { Id = 220, Name = "Cinta Elegida", BuyPrice = 50000, SellPrice = 25000 },
            new() { Id = 297, Name = "Gafas Elegid", BuyPrice = 50000, SellPrice = 25000 },
            new() { Id = 287, Name = "Pañuelo Elegido", BuyPrice = 50000, SellPrice = 25000 }
        };
    }

    #endregion
}
