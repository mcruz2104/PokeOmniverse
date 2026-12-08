using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

public class RomAnalysisService
{
    private static readonly Lazy<RomAnalysisService> _instance = new(() => new RomAnalysisService());
    public static RomAnalysisService Instance => _instance.Value;

    private readonly Dictionary<string, RomAnalysisResult> _cache = new(StringComparer.OrdinalIgnoreCase);
    private RomAnalysisResult? _currentResult;

    public RomAnalysisResult? CurrentResult => _currentResult;
    public event Action<RomAnalysisResult>? AnalysisCompleted;

    #region Localization Maps

    private static readonly Dictionary<string, string> ZoneNameTranslations = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Route ", "Ruta " },
        { "Walking", "Hierba Alta / Caminando" },
        { "Surfing", "Surf (Agua)" },
        { "Surf", "Surf (Agua)" },
        { "Old Rod", "Caña Vieja" },
        { "Good Rod", "Caña Buena" },
        { "Super Rod", "Supercaña" },
        { "Fishing", "Pesca" },
        { "Spots", "Zonas Especiales / Sombras" },
        { "Dark Grass", "Hierba Oscura (Dobles)" },
        { "Doubles", "Combate Doble" },
        { "Cave", "Cueva" },
        { "Forest", "Bosque" },
        { "Tower", "Torre" },
        { "City", "Ciudad" },
        { "Town", "Pueblo" },
        { "Island", "Isla" },
        { "Bridge", "Puente" },
        { "Mt. ", "Monte " },
        { "Mount ", "Monte " },
        { "Victory Road", "Calle Victoria" },
        { "Granite Cave", "Cueva Granito" },
        { "Petalburg Woods", "Bosque Petalia" },
        { "Meteor Falls", "Cascadas Meteoro" },
        { "Jagged Pass", "Desfiladero" },
        { "Safari Zone", "Zona Safari" },
        { "Santaral Forest", "Bosque de Novarte" },
        { "Glittering Cave", "Cueva Brillante" },
        { "Frost Cavern", "Gruta Helada" },
        { "Terminus Cave", "Cueva Desenlace" },
        { "Reflection Cave", "Cueva Reflejos" },
        { "Connecting Cave", "Gruta Tierraunida" },
        { "Dewford Town", "Pueblo Azuliza" },
        { "Pacifidlog Town", "Pueblo Oromar" },
        { "Rustboro City", "Ciudad Férrica" },
        { "Slateport City", "Ciudad Portual" },
        { "Mauville City", "Ciudad Malvalona" },
        { "Lavaridge Town", "Pueblo Lavacalda" },
        { "Petalburg City", "Ciudad Petalia" },
        { "Fortree City", "Ciudad Arborada" },
        { "Lilycove City", "Ciudad Calagua" },
        { "Mossdeep City", "Ciudad Algaria" },
        { "Sootopolis City", "Ciudad Arrecípolis" },
        { "Ever Grande City", "Ciudad Colosalia" },
        { "Oldale Town", "Pueblo Escaso" },
        { "Littleroot Town", "Villa Raíz" },
        { "Verdanturf Town", "Pueblo Verdegal" },
        { "Fallarbor Town", "Pueblo Pardal" },
        { "Sea Mauville", "Malvamar" },
        { "Shoal Cave", "Cueva Cardumen" },
        { "Fiery Path", "Senda Ígnea" },
        { "Mt. Chimney", "Monte Cenizo" },
        { "Mt. Pyre", "Monte Pírico" },
        { "Cave of Origin", "Cueva Ancestral" },
        { "Seafloor Cavern", "Caverna Abisal" },
        { "Sky Pillar", "Pilar Celeste" },
        { "Rusturf Tunnel", "Túnel Férrfico" },
        { "Desert Underpass", "Túnel Desértico" },
        { "Scorched Slab", "Cueva Solar" },
        { "Ancient Tomb", "Tumba Antigua" },
        { "Desert Ruins", "Ruinas del Desierto" },
        { "Island Cave", "Cueva Insular" },
        { "Southern Island", "Isla del Sur" },
        { "Team Aqua Hideout", "Guarida Aqua" },
        { "Team Magma Hideout", "Guarida Magma" },
        { "Underwater", "Bajo el agua" },
        { "Long Grass", "Hierba Alta (Densa)" },
        { "Rough Terrain", "Terreno Rocoso" },
        { "Yellow Flowers", "Flores Amarillas" },
        { "Purple Flowers", "Flores Púrpuras" },
        { "Red Flowers", "Flores Rojas" },
        { "Rock Smash", "Golpe Roca" },
        { "Falling", "Sombra / Techo" },
        { "Rustling Bush", "Arbusto Moviéndose" },
        { "Trash Cans", "Cubos de Basura" }
    };

    private static readonly Dictionary<string, string> CharacterNamesEs = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Brendan", "Bruno" },
        { "May", "Aura" },
        { "Wally", "Blasco" },
        { "Archie", "Aquiles" },
        { "Maxie", "Magno" },
        { "Steven", "Máximo" },
        { "Roxanne", "Petra" },
        { "Brawly", "Marcial" },
        { "Wattson", "Erico" },
        { "Flannery", "Candela" },
        { "Norman", "Norman" },
        { "Winona", "Alana" },
        { "Tate & Liza", "Vito y Leti" },
        { "Tate&Liza", "Vito y Leti" },
        { "Wallace", "Plubio" },
        { "Juan", "Galano" },
        { "Sidney", "Sixto" },
        { "Phoebe", "Fátima" },
        { "Glacia", "Nívea" },
        { "Drake", "Dracón" },
        { "Matt", "Tatiano" },
        { "Shelly", "Silvina" },
        { "Tabitha", "Tabo" },
        { "Courtney", "Carola" },
        { "Zinnia", "Tristana" },
        { "Cheren", "Cheren" },
        { "Bianca", "Bel" },
        { "N", "N" },
        { "Ghetsis", "Ghechis" },
        { "Alder", "Mirto" },
        { "Iris", "Iris" },
        { "Drayden", "Lirio" },
        { "Elesa", "Camila" },
        { "Skyla", "Gerania" },
        { "Burgh", "Camus" },
        { "Lenora", "Aloe" },
        { "Cress", "Maíz" },
        { "Chili", "Zeo" },
        { "Cilan", "Millo" },
        { "Brycen", "Junco" },
        { "Marlon", "Ciprián" },
        { "Roxie", "Hiedra" },
        { "Colress", "Acromo" },
        { "Hugh", "Matís" },
        { "Cynthia", "Cintia" },
        { "Roark", "Roco" },
        { "Gardenia", "Gardenia" },
        { "Fantina", "Fantina" },
        { "Maylene", "Brega" },
        { "Crasher Wake", "Mananti" },
        { "Byron", "Acerón" },
        { "Candice", "Inverna" },
        { "Volkner", "Lectro" },
        { "Aaron", "Alecrán" },
        { "Bertha", "Gaia" },
        { "Flint", "Fausto" },
        { "Lucian", "del Risco" },
        { "Shauna", "Xana" },
        { "Tierno", "Benigno" },
        { "Trevor", "Trovato" },
        { "Calem", "Kalm" },
        { "Serena", "Serena" },
        { "Viola", "Violeta" },
        { "Grant", "Lino" },
        { "Korrina", "Corelia" },
        { "Ramos", "Amaro" },
        { "Clemont", "Lem" },
        { "Valerie", "Valeria" },
        { "Olympia", "Ástrid" },
        { "Wulfric", "Édel" },
        { "Malva", "Malva" },
        { "Siebold", "Narciso" },
        { "Wikstrom", "Tileo" },
        { "Drasna", "Drácena" },
        { "Diantha", "Dianta" },
        { "Lysandre", "Lysson" },
        { "Guzma", "Guzmán" },
        { "Kukui", "Kukui" },
        { "Hala", "Kaudan" },
        { "Olivia", "Mayla" },
        { "Nanu", "Denio" },
        { "Hapu", "Hela" },
        { "Ilima", "Liam" },
        { "Lana", "Nereida" },
        { "Kiawe", "Kiawe" },
        { "Mallow", "Lulú" },
        { "Sophocles", "Chris" },
        { "Acerola", "Zarala" },
        { "Mina", "Rika" },
        { "Kahili", "Kahili" },
        { "Gladion", "Gladio" },
        { "Hau", "Tilo" },
        { "Lusamine", "Samina" },
        { "Faba", "Fabio" },
        { "Wicke", "Profundis" },
        { "Plumeria", "Plumeria" }
    };

    private static readonly Dictionary<string, string> TrainerClassEs = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Youngster", "Joven" },
        { "Lass", "Chica" },
        { "Bug Catcher", "Cazabichos" },
        { "Camper", "Campista" },
        { "Picnicker", "Dominguera" },
        { "Hiker", "Montañero" },
        { "Fisherman", "Pescador" },
        { "Sailor", "Marinero" },
        { "Swimmer", "Nadador" },
        { "Swimmer F", "Nadadora" },
        { "Swimmer M", "Nadador" },
        { "Black Belt", "Karateka" },
        { "Battle Girl", "Luchadora" },
        { "Scientist", "Científico" },
        { "Psychic", "Médium" },
        { "School Kid", "Escolar" },
        { "Schoolkid", "Escolar" },
        { "Guitarist", "Guitarrista" },
        { "Ace Trainer", "Entrenador Guay" },
        { "Ace Trainer F", "Entrenadora Guay" },
        { "Ace Trainer M", "Entrenador Guay" },
        { "Veteran", "Veterano" },
        { "Lady", "Dama" },
        { "Gentleman", "Caballero" },
        { "Rich Boy", "Niño Bien" },
        { "Pokemaniac", "Pokémaníaco" },
        { "Poke Maniac", "Pokémaníaco" },
        { "Pokemon Breeder", "Criapokémon" },
        { "Pokemon Ranger", "Ranger" },
        { "Beauty", "Damisela" },
        { "Biker", "Motorista" },
        { "Cue Ball", "Calvo" },
        { "Burglar", "Ladrón" },
        { "Firebreather", "Escupefuego" },
        { "Juggler", "Malabarista" },
        { "Bird Keeper", "Ornitólogo" },
        { "Twins", "Gemelas" },
        { "Tuber", "Playero" },
        { "Ruin Maniac", "Ruimaníaco" },
        { "Officer", "Policía" },
        { "Waiter", "Camarero" },
        { "Waitress", "Camarera" },
        { "Artist", "Pintor" },
        { "Baker", "Panadera" },
        { "Maid", "Doncella" },
        { "Clown", "Payaso" },
        { "Janitor", "Conserje" },
        { "Doctor", "Médico" },
        { "Nurse", "Enfermera" },
        { "Backpacker", "Mochilero" },
        { "Triathlete", "Triatleta" },
        { "Collector", "Coleccionista" },
        { "Super Nerd", "Supernecio" },
        { "Gym Leader", "Líder de Gimnasio" },
        { "Leader", "Líder" },
        { "Elite Four", "Alto Mando" },
        { "Champion", "Campeón" },
        { "Rival", "Rival" },
        { "Pokemon Trainer", "Entrenador Pokémon" },
        { "Team Rocket Grunt", "Recluta Team Rocket" },
        { "Team Rocket", "Team Rocket" },
        { "Team Magma Grunt", "Recluta Team Magma" },
        { "Team Magma", "Team Magma" },
        { "Team Aqua Grunt", "Recluta Team Aqua" },
        { "Team Aqua", "Team Aqua" },
        { "Team Galactic Grunt", "Recluta Team Galactic" },
        { "Team Galactic", "Team Galactic" },
        { "Team Plasma Grunt", "Recluta Team Plasma" },
        { "Team Plasma", "Team Plasma" },
        { "Team Flare Grunt", "Recluta Team Flare" },
        { "Team Flare", "Team Flare" },
        { "Team Skull Grunt", "Recluta Team Skull" },
        { "Team Skull", "Team Skull" },
        { "Aether Foundation Grunt", "Empleado Fundación Æther" },
        { "Aether Foundation", "Fundación Æther" },
        { "Aqua Leader", "Líder Aqua" },
        { "Magma Leader", "Líder Magma" },
        { "Aqua Admin", "Comandante Aqua" },
        { "Magma Admin", "Comandante Magma" },
        { "Delinquent", "Delincuente" },
        { "Street Thug", "Macarra" },
        { "Punk Guy", "Chico Punk" },
        { "Punk Girl", "Chica Punk" },
        { "Hex Maniac", "Brujita" },
        { "Aroma Lady", "Señorita Aroma" },
        { "Preschooler", "Preescolar" },
        { "Ninja Boy", "Chico Ninja" },
        { "Kindler", "Fogonero" },
        { "Dragon Tamer", "Domadragón" },
        { "Expert", "Peleador Experto" },
        { "Pokefan", "Pokéfan" }
    };

    private static readonly string[] NaturesEs = new[]
    {
        "Fuerte", "Huraña", "Audaz", "Firme", "Pícara",
        "Osada", "Dócil", "Plácida", "Agitada", "Floja",
        "Miedosa", "Activa", "Seria", "Alegre", "Ingenua",
        "Modesta", "Afable", "Mansa", "Tímida", "Alocada",
        "Serena", "Amable", "Grosera", "Cauta", "Rara"
    };

    private static readonly Dictionary<string, string> ItemsEs = new(StringComparer.OrdinalIgnoreCase)
    {
        { "none", "Ninguno" },
        { "leftovers", "Restos" },
        { "life orb", "Vidasfera" },
        { "choice band", "Cinta Elegida" },
        { "choice specs", "Gafas Elegid" },
        { "choice scarf", "Pañuelo Elegido" },
        { "focus sash", "Banda Focus" },
        { "focus band", "Cinta Focus" },
        { "assault vest", "Chaleco Asalto" },
        { "eviolite", "Mineral Evol" },
        { "rocky helmet", "Casco Dentado" },
        { "air balloon", "Globo Helio" },
        { "expert belt", "Cinta Experto" },
        { "quick claw", "Garra Rápida" },
        { "scope lens", "Periscopio" },
        { "wide lens", "Lupa" },
        { "muscle band", "Cinta Fuerte" },
        { "wise glasses", "Gafas Especiales" },
        { "sitrus berry", "Baya Zidra" },
        { "lum berry", "Baya Ziuela" },
        { "oran berry", "Baya Aranja" },
        { "leppa berry", "Baya Zanama" }
    };

    #endregion

    public async Task<RomAnalysisResult?> AnalyzeRomAsync(string romPath, IProgress<(string status, double percent)>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(romPath) || (!File.Exists(romPath) && !Directory.Exists(romPath)))
            return null;

        if (_cache.TryGetValue(romPath, out var cached))
        {
            _currentResult = cached;
            progress?.Report(("Datos cargados desde caché", 100));
            AnalysisCompleted?.Invoke(cached);
            return cached;
        }

        // Check if this is a Nintendo Switch ROM or extracted directory
        var detector = new RomDetector();
        var detected = detector.Detect(romPath);
        if (detected.IsValid && (detected.Platform?.StartsWith("Switch", StringComparison.OrdinalIgnoreCase) == true))
        {
            var switchResult = await SwitchAnalysisService.Instance.AnalyzeSwitchRomAsync(romPath, progress);
            if (switchResult != null)
            {
                // Sin caché aquí: si cambia el mod activo hay que volver a leer (SwitchDumpService guarda su propia caché).
                _currentResult = switchResult;
                AnalysisCompleted?.Invoke(switchResult);
                return switchResult;
            }
        }

        return await Task.Run(() =>
        {
            try
            {
                progress?.Report(("Localizando motor de inspección PokeOmniInspector...", 10));

                string javaExe = FindJavaExe();
                if (string.IsNullOrEmpty(javaExe))
                {
                    SystemLogger.Instance.Error("ANALYSIS", "No se encontró un entorno Java instalado (JRE o JDK).");
                    return null;
                }

                string toolsDir = FindToolsDir();
                string pokeRandoJar = Path.Combine(toolsDir, "PokeRandoZX.jar");

                if (!File.Exists(pokeRandoJar))
                {
                    SystemLogger.Instance.Error("ANALYSIS", $"No se encontró PokeRandoZX.jar en: {toolsDir}");
                    return null;
                }

                progress?.Report(("Ejecutando análisis binario de ROM (Rutas, Entrenadores, Pokédex)...", 30));
                SystemLogger.Instance.Info("ANALYSIS", $"Iniciando inspección universal de: {Path.GetFileName(romPath)}");

                var psi = new ProcessStartInfo
                {
                    FileName = javaExe,
                    Arguments = $"{JavaRuntimeHelper.JvmArgs} -cp \"{JavaRuntimeHelper.Classpath(pokeRandoJar, toolsDir)}\" PokeOmniInspector \"{romPath}\" all",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                {
                    SystemLogger.Instance.Error("ANALYSIS", "No se pudo iniciar el proceso Java de inspección.");
                    return null;
                }

                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (proc.ExitCode != 0 && string.IsNullOrWhiteSpace(stdout))
                {
                    SystemLogger.Instance.Error("ANALYSIS", $"El inspector falló con código {proc.ExitCode}: {stderr}");
                    return null;
                }

                progress?.Report(("Procesando estructuras de datos JSON...", 70));

                int jsonStart = stdout.IndexOf("{\n");
                if (jsonStart == -1) jsonStart = stdout.IndexOf('{');
                int jsonEnd = stdout.LastIndexOf('}');

                if (jsonStart == -1 || jsonEnd == -1 || jsonEnd <= jsonStart)
                {
                    SystemLogger.Instance.Error("ANALYSIS", "Salida JSON inválida del inspector de ROM.");
                    return null;
                }

                string jsonStr = stdout.Substring(jsonStart, jsonEnd - jsonStart + 1);
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                };

                var result = JsonSerializer.Deserialize<RomAnalysisResult>(jsonStr, options);
                if (result == null)
                {
                    SystemLogger.Instance.Error("ANALYSIS", "Error al deserializar el análisis de la ROM.");
                    return null;
                }

                result.RomPath = romPath;

                progress?.Report(("Aplicando localización al español y optimizando...", 85));
                LocalizeResult(result);

                _cache[romPath] = result;
                _currentResult = result;

                SystemLogger.Instance.Success("ANALYSIS", $"Inspección completada: {result.TotalRoutes} rutas, {result.TotalTrainers} entrenadores, {result.TotalPokemon} Pokémon y {result.TotalShops} tiendas.");
                progress?.Report(("Análisis completado con éxito", 100));

                AnalysisCompleted?.Invoke(result);
                return result;
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("ANALYSIS", $"Excepción durante el análisis: {ex.Message}");
                return null;
            }
        });
    }

    public static void LocalizeResult(RomAnalysisResult result)
    {
        // 0. Initialize and Localize Items
        foreach (var it in result.Items)
        {
            it.OriginalBuyPrice = it.BuyPrice;
            it.Name = FormatItemName(it.Id, it.Name, result);
        }

        // 0.1 Localize Shop Items
        foreach (var s in result.Shops)
        {
            foreach (var sItem in s.Items)
            {
                sItem.Name = FormatItemName(sItem.Id, sItem.Name, result);
            }
        }

        // 0.2 Localize Field Items
        foreach (var fi in result.FieldItems)
        {
            fi.OriginalName = fi.Name;
            fi.Name = FormatItemName(fi.ItemId, fi.Name, result);
        }

        // 0.25 Localize located items (ubicación real leída de la ROM)
        foreach (var li in result.ItemLocations)
        {
            li.Name = FormatItemName(li.ItemId, li.Name, result);
        }

        // 0.3 Localize Field TMs
        foreach (var ftm in result.FieldTms)
        {
            if (ftm.MoveId > 0)
            {
                ftm.MoveName = GetLocalizedMove(ftm.MoveId);
                ftm.DisplayName = $"MT{ftm.TmNumber:D2} ({ftm.MoveName})";
            }
            else
            {
                ftm.DisplayName = $"MT{ftm.TmNumber:D2}";
            }
        }

        // 1. Localize Routes and Zones
        foreach (var r in result.Routes)
        {
            r.OriginalName = r.Name;
            r.Name = LocalizeZoneName(r.Name);

            foreach (var z in r.Zones)
            {
                z.Type = LocalizeZoneName(z.Type);

                string low = z.Type.ToLower();
                if (low.Contains("surf") || low.Contains("agua")) z.Icon = "waves";
                else if (low.Contains("pesc") || low.Contains("caña")) z.Icon = "fish";
                else if (low.Contains("cueva") || low.Contains("cave") || low.Contains("roca")) z.Icon = "mountain";
                else z.Icon = "trees";
            }
        }

        // 1.1 Map Field Items to Routes
        RouteItemDatabase.MapItemsToRoutes(result, LocalizeZoneName);

        // 1.2 Enhance and Localize Statics
        StaticPokemonDatabase.EnhanceStaticsWithVanillaInfo(result);

        // 2. Localize Trainers
        LocalizeTrainerList(result.Trainers.Gym, "gym", "Líder de Gimnasio / Liga");
        LocalizeTrainerList(result.Trainers.Boss, "boss", "Jefe / Rival");
        LocalizeTrainerList(result.Trainers.Regular, "regular", "Entrenador");

        // 3. Localize Pokemon Types, Moves and Abilities
        foreach (var p in result.Pokedex)
        {
            p.Type1Es = TypeColors.GetNameEs(p.Type1);
            p.Type2Es = TypeColors.GetNameEs(p.Type2);
            p.Type1Color = TypeColors.GetHexColor(p.Type1);
            p.Type2Color = TypeColors.GetHexColor(p.Type2);

            p.Ability1 = GetLocalizedAbility(p.Ability1Id);
            p.Ability2 = GetLocalizedAbility(p.Ability2Id);
            p.AbilityHidden = GetLocalizedAbility(p.AbilityHiddenId);

            foreach (var m in p.Learnset)
            {
                m.MoveName = GetLocalizedMove(m.MoveId);
            }
        }
    }

    public static void LocalizeTrainerList(List<RomTrainer> trainers, string category, string defaultBadge)
    {
        foreach (var t in trainers)
        {
            t.Category = category;
            t.Badge = defaultBadge;
            t.OriginalName = t.Name;
            t.Name = LocalizeTrainerName(t.Name);
            t.Title = t.Name;

            foreach (var p in t.Team)
            {
                if (p.IsNatureRandom || p.NatureId < 0)
                {
                    p.Nature = LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "Random (in battle)" : "Aleatoria (en combate)";
                }
                else if (p.NatureId >= 0 && p.NatureId < NaturesEs.Length)
                {
                    p.Nature = LocalizationService.Instance.CurrentLanguage == AppLanguage.English
                        ? (p.NatureId < ActiveStrings.Natures.Count ? ActiveStrings.Natures[p.NatureId] : $"Nature #{p.NatureId}")
                        : NaturesEs[p.NatureId];
                }

                p.HeldItem = GetLocalizedItem(p.HeldItemId, p.HeldItem);

                if (p.AbilityId > 0)
                {
                    p.Ability = GetLocalizedAbility(p.AbilityId);
                }
                else if (!string.IsNullOrWhiteSpace(p.Ability) && !p.Ability.Equals("Standard", StringComparison.OrdinalIgnoreCase) && !p.Ability.Equals("Estándar", StringComparison.OrdinalIgnoreCase))
                {
                    // Mantener el nombre ya obtenido del inspector
                }
                else
                {
                    p.Ability = GetLocalizedAbility(p.SpeciesId, p.AbilitySlot);
                }

                var locMoves = new List<string>();
                foreach (var mId in p.MoveIds)
                {
                    if (mId > 0)
                    {
                        locMoves.Add(GetLocalizedMove(mId));
                    }
                }
                if (locMoves.Count == 0) locMoves.Add(LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "Tackle" : "Placaje");
                p.Moves = locMoves;
            }
        }
    }

    public static string LocalizeZoneName(string name)
    {
        if (string.IsNullOrEmpty(name)) return LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "Unknown Route" : "Ruta Desconocida";
        if (LocalizationService.Instance.CurrentLanguage == AppLanguage.English)
            return name;

        string res = name;
        foreach (var kv in ZoneNameTranslations.OrderByDescending(k => k.Key.Length))
        {
            if (res.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
            {
                res = Regex.Replace(res, Regex.Escape(kv.Key), kv.Value, RegexOptions.IgnoreCase);
            }
        }
        return res.Replace("(Agua) (Agua)", "(Agua)").Trim();
    }

    public static string LocalizeTrainerName(string name)
    {
        if (string.IsNullOrEmpty(name)) return LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "Trainer" : "Entrenador";
        if (LocalizationService.Instance.CurrentLanguage == AppLanguage.English)
            return name;

        string res = name;

        // Proper names
        foreach (var kv in CharacterNamesEs.OrderByDescending(k => k.Key.Length))
        {
            string pattern = @"\b" + Regex.Escape(kv.Key) + @"\b";
            res = Regex.Replace(res, pattern, kv.Value, RegexOptions.IgnoreCase);
        }

        // Trainer classes
        foreach (var kv in TrainerClassEs.OrderByDescending(k => k.Key.Length))
        {
            string pattern = @"\b" + Regex.Escape(kv.Key) + @"\b";
            res = Regex.Replace(res, pattern, kv.Value, RegexOptions.IgnoreCase);
        }

        return res;
    }

    private static readonly PKHeX.Core.GameStrings EsStrings = PKHeX.Core.GameInfo.GetStrings("es");
    private static readonly PKHeX.Core.GameStrings EnStrings = PKHeX.Core.GameInfo.GetStrings("en");

    private static PKHeX.Core.GameStrings ActiveStrings =>
        LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? EnStrings : EsStrings;

    public static string GetLocalizedSpecies(int speciesId, string fallbackName = "")
    {
        if (speciesId <= 0) return fallbackName;
        var strings = ActiveStrings;
        try
        {
            if (speciesId < strings.Species.Count && !string.IsNullOrEmpty(strings.Species[speciesId]))
                return strings.Species[speciesId];
        }
        catch { }
        return !string.IsNullOrEmpty(fallbackName) ? fallbackName : $"Pokémon #{speciesId}";
    }

    public static string GetLocalizedMove(int moveId)
    {
        var strings = ActiveStrings;
        if (moveId <= 0) return LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "Tackle" : "Placaje";
        try
        {
            if (moveId < strings.Move.Count && !string.IsNullOrEmpty(strings.Move[moveId]))
                return strings.Move[moveId];
        }
        catch { }
        return LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? $"Move #{moveId}" : $"Movimiento #{moveId}";
    }

    public static string GetLocalizedAbility(int abilityId)
    {
        if (abilityId <= 0) return string.Empty;
        var strings = ActiveStrings;
        try
        {
            if (abilityId < strings.Ability.Count && !string.IsNullOrEmpty(strings.Ability[abilityId]))
                return strings.Ability[abilityId];
        }
        catch { }
        return LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? $"Ability #{abilityId}" : $"Habilidad #{abilityId}";
    }

    public static string FormatItemName(int itemId, string rawName, RomAnalysisResult? result)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return $"Objeto #{itemId}";

        // 1. TMs (MTs)
        var tmMatch = Regex.Match(rawName, @"^(?:TM|MT)\s*0*(\d+)", RegexOptions.IgnoreCase);
        if (tmMatch.Success && int.TryParse(tmMatch.Groups[1].Value, out int tmNum))
        {
            string prefix = LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "TM" : "MT";
            if (result?.TmMoves != null && tmNum >= 1 && tmNum <= result.TmMoves.Count)
            {
                int moveId = result.TmMoves[tmNum - 1];
                string moveName = GetLocalizedMove(moveId);
                return $"{prefix}{tmNum:D2} ({moveName})";
            }
            int fallbackMoveId = TMHMDataService.GetMoveId(null, itemId, rawName);
            if (fallbackMoveId > 0)
            {
                string moveName = GetLocalizedMove(fallbackMoveId);
                return $"{prefix}{tmNum:D2} ({moveName})";
            }
            return $"{prefix}{tmNum:D2}";
        }

        // 2. HMs (MOs)
        var hmMatch = Regex.Match(rawName, @"^(?:HM|MO)\s*0*(\d+)", RegexOptions.IgnoreCase);
        if (hmMatch.Success && int.TryParse(hmMatch.Groups[1].Value, out int hmNum))
        {
            string prefix = LocalizationService.Instance.CurrentLanguage == AppLanguage.English ? "HM" : "MO";
            if (result?.HmMoves != null && hmNum >= 1 && hmNum <= result.HmMoves.Count)
            {
                int moveId = result.HmMoves[hmNum - 1];
                string moveName = GetLocalizedMove(moveId);
                return $"{prefix}{hmNum:D2} ({moveName})";
            }
            int fallbackMoveId = TMHMDataService.GetMoveId(null, itemId, rawName);
            if (fallbackMoveId > 0)
            {
                string moveName = GetLocalizedMove(fallbackMoveId);
                return $"{prefix}{hmNum:D2} ({moveName})";
            }
            return $"{prefix}{hmNum:D2}";
        }

        // 3. Regular items via PKHeX localized strings
        return GetLocalizedItem(itemId, rawName);
    }

    public static string GetLocalizedItem(int itemId, string itemName)
    {
        var strings = ActiveStrings;
        try
        {
            if (itemId > 0 && itemId < strings.Item.Count && !string.IsNullOrEmpty(strings.Item[itemId]))
                return strings.Item[itemId];
        }
        catch { }

        if (LocalizationService.Instance.CurrentLanguage == AppLanguage.Spanish)
        {
            if (!string.IsNullOrEmpty(itemName) && ItemsEs.TryGetValue(itemName.ToLower().Trim(), out var itEs))
                return itEs;
            return string.IsNullOrWhiteSpace(itemName) || itemName.Equals("none", StringComparison.OrdinalIgnoreCase) ? "Ninguno" : itemName;
        }

        return string.IsNullOrWhiteSpace(itemName) || itemName.Equals("none", StringComparison.OrdinalIgnoreCase) ? "None" : itemName;
    }

    private static string GetLocalizedAbility(int speciesId, int slot)
    {
        try
        {
            var p = PKHeX.Core.PersonalTable.SV.GetFormEntry((ushort)speciesId, 0);
            int abId = slot == 0 ? p.Ability1 : (slot == 1 ? p.Ability2 : p.AbilityH);
            return GetLocalizedAbility(abId);
        }
        catch { }
        return "Habilidad Estándar";
    }

    private static string FindJavaExe() => JavaRuntimeHelper.FindJavaExe();

    private static string FindToolsDir() => JavaRuntimeHelper.FindToolsDir();
}
