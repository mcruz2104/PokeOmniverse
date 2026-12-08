using System;
using System.Collections.Generic;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

public class LocalizationService
{
    private static readonly Lazy<LocalizationService> _instance = new(() => new LocalizationService());
    public static LocalizationService Instance => _instance.Value;

    public AppLanguage CurrentLanguage { get; private set; } = AppLanguage.Spanish;
    public string CurrentLanguageCode => CurrentLanguage == AppLanguage.Spanish ? "es" : "en";

    public event Action<AppLanguage>? LanguageChanged;

    /// <summary>
    /// Optional callback for UI platforms (e.g. WPF) to receive key-value pairs and update resource dictionaries.
    /// </summary>
    public static Action<AppLanguage, IReadOnlyDictionary<string, string>>? OnApplyResources;

    private readonly Dictionary<string, (string Es, string En)> _translations = new(StringComparer.OrdinalIgnoreCase);

    public LocalizationService()
    {
        RegisterAllTranslations();
    }

    public void ToggleLanguage()
    {
        SetLanguage(CurrentLanguage == AppLanguage.Spanish ? AppLanguage.English : AppLanguage.Spanish);
    }

    public void SetLanguage(AppLanguage language)
    {
        CurrentLanguage = language;
        var currentMap = GetCurrentStrings();
        OnApplyResources?.Invoke(language, currentMap);
        LanguageChanged?.Invoke(language);
    }

    public string GetString(string key)
    {
        if (_translations.TryGetValue(key, out var pair))
        {
            return CurrentLanguage == AppLanguage.Spanish ? pair.Es : pair.En;
        }
        return key;
    }

    public string this[string key] => GetString(key);

    /// <summary>Texto en el idioma activo a partir de sus dos versiones.</summary>
    public static string Pick(string es, string en) => Instance.CurrentLanguage == AppLanguage.English ? en : es;

    public IReadOnlyDictionary<string, string> GetCurrentStrings()
    {
        var dict = new Dictionary<string, string>(_translations.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in _translations)
        {
            dict[kvp.Key] = CurrentLanguage == AppLanguage.Spanish ? kvp.Value.Es : kvp.Value.En;
        }
        return dict;
    }

    public void Add(string key, string es, string en)
    {
        _translations[key] = (es, en);
    }

    private void RegisterAllTranslations()
    {
        // 1. Cabecera y Navegación
        Add("Loc_HeaderSubtitle", "Suite Universal Nativa • Gen 1 a Gen 9", "Universal Native Suite • Gen 1 to Gen 9");
        Add("Loc_HeaderEngineStatus", "C# .NET 10 • PKHeX.Core 26.8", "C# .NET 10 • PKHeX.Core 26.8");
        Add("Loc_NavDashboard", "Centro de Control", "Dashboard");
        Add("Loc_NavExplorer", "Explorador de Rutas", "Route Explorer");
        Add("Loc_NavPokedex", "Explorador de Pokémon", "Pokémon Explorer");
        Add("Loc_NavShopExplorer", "Explorador de Tiendas", "Shop Explorer");
        Add("Loc_NavWikidex", "Wikidex Universal", "Universal Wikidex");
        Add("Loc_NavRandomizer", "Randomizador ZX", "ZX Randomizer");
        Add("Loc_NavPkHax", "Editor PKHeX / Saves", "PKHeX Save Editor");
        Add("Loc_NavLogs", "Registro del Sistema", "System Logs");
        Add("Loc_EngineOnline", "MOTOR ONLINE", "ENGINE ONLINE");
        Add("Loc_EngineSub", "Aceleración DirectX Activa", "DirectX Acceleration Active");
        Add("Loc_ThemeDark", "Tema Oscuro", "Dark Theme");
        Add("Loc_ThemeLight", "Tema Claro", "Light Theme");
        Add("Loc_LangLabel", "Español (ES)", "English (EN)");

        // 2. Dashboard
        Add("Loc_DashboardTitle", "Centro de Control & Descubrimiento", "Control Center & Discovery");
        Add("Loc_DashboardSubtitle", "Arrastra o selecciona una ROM para inspeccionar sus datos", "Drag or select a ROM to inspect its data");
        Add("Loc_DropRomTitle", "Arrastra tu ROM aquí", "Drop your ROM here");
        Add("Loc_DropRomSub", "o haz clic para explorar tus archivos (GB, GBC, GBA, NDS, 3DS, Switch)", "or click to browse your files (GB, GBC, GBA, NDS, 3DS, Switch)");
        Add("Loc_BtnBrowseRom", "Explorar Archivo...", "Browse File...");
        Add("Loc_LocalRomsTitle", "ROMs Detectadas Localmente", "Locally Detected ROMs");
        Add("Loc_BtnRefresh", "Actualizar", "Refresh");
        Add("Loc_ColPlatform", "Plataforma", "Platform");
        Add("Loc_ColGame", "Juego", "Game");
        Add("Loc_ColPath", "Ruta", "Path");
        Add("Loc_ColSize", "Tamaño", "Size");
        Add("Loc_ColAction", "Acción", "Action");
        Add("Loc_BtnLoad", "Cargar", "Load");
        Add("Loc_NoRomLoaded", "Ninguna ROM Cargada", "No ROM Loaded");
        Add("Loc_NoRomBadge", "SIN ROM", "NO ROM");
        Add("Loc_RomPrompt", "Arrastra un archivo a esta ventana o pulsa el botón para seleccionar tu ROM.", "Drag a file to this window or click the button to select your ROM.");
        Add("Loc_AnalysisCompleteBadge", "⚡ ANÁLISIS UNIVERSAL COMPLETADO", "⚡ UNIVERSAL ANALYSIS COMPLETE");
        Add("Loc_AnalysisSub", "Tablas de encuentros salvajes, probabilidades exactas y equipos de entrenadores listos para examinar.", "Wild encounter tables, exact encounter rates, and trainer teams ready to examine.");
        Add("Loc_BtnViewRoutes", "🗺️ Ver Rutas y Entrenadores ➔", "🗺️ View Routes & Trainers ➔");
        Add("Loc_BtnViewPokedex", "📖 Ver Explorador de Pokémon ➔", "📖 View Pokémon Explorer ➔");

        // 3. Randomizador - Header, Presets y Acciones
        Add("Loc_RandTitle", "🎲 UNIVERSAL RANDOMIZER STUDIO", "🎲 UNIVERSAL RANDOMIZER STUDIO");
        Add("Loc_RandBadge", "Official ZX Engine v4.6.1", "Official ZX Engine v4.6.1");
        Add("Loc_RandRomNoticePrefix", "ROM Objetivo:", "Target ROM:");
        Add("Loc_RandNoRomNotice", "ROM Objetivo: Ninguna ROM seleccionada (carga una en el Dashboard o pulsa 'Seleccionar ROM')", "Target ROM: No ROM selected (load one in Dashboard or click 'Select ROM')");
        Add("Loc_PresetLabel", "Preset:", "Preset:");
        Add("Loc_PresetBaseline", "1. Por Defecto (Baseline / Sin cambios)", "1. Vanilla (Unchanged)");
        Add("Loc_PresetDualocke", "2. Dualocke / Nuzlocke Equilibrado", "2. Balanced (Dualocke)");
        Add("Loc_PresetChaos", "3. Caos Total (Full Chaos)", "3. Full Chaos");
        Add("Loc_PresetThemed", "4. Líderes de Gimnasio Temáticos", "4. Themed Gyms");
        Add("Loc_PresetRace", "5. Modo Carrera (Anti-Cheat)", "5. Race Mode");
        Add("Loc_BtnNewPreset", "➕ Nuevo Preset", "➕ New Preset");
        Add("Loc_BtnUpdatePreset", "💾 Actualizar", "💾 Update");
        Add("Loc_BtnDeletePreset", "🗑️ Borrar", "🗑️ Delete");
        Add("Loc_PresetNamePrompt", "Introduce el nombre del nuevo preset:", "Enter a name for the new preset:");
        Add("Loc_PresetSaved", "Preset guardado con éxito.", "Preset saved successfully.");
        Add("Loc_PresetUpdated", "Preset actualizado con éxito.", "Preset updated successfully.");
        Add("Loc_PresetDeleted", "Preset eliminado correctamente.", "Preset deleted successfully.");
        Add("Loc_PresetDeleteConfirm", "¿Seguro que deseas eliminar el preset '{0}'?", "Are you sure you want to delete preset '{0}'?");
        Add("Loc_SeedLabel", "Semilla (Seed):", "Seed:");
        Add("Loc_BtnRandomSeedText", "Aleatorio", "Random");
        Add("Loc_BtnLoadProfile", "📂 Cargar Perfil (.rnqs)", "📂 Load Profile (.rnqs)");
        Add("Loc_BtnSaveProfile", "💾 Guardar Perfil (.rnqs)", "💾 Save Profile (.rnqs)");
        Add("Loc_BtnCopyString", "📋 Copiar Código", "📋 Copy String");
        Add("Loc_BtnSelectRom", "Seleccionar ROM...", "Select ROM...");
        Add("Loc_BtnResetDefaults", "↺ Restablecer Por Defecto", "↺ Reset Defaults");
        Add("Loc_BtnExecuteRandomize", "🎲 Randomizar y Guardar ROM...", "🎲 Randomize and Save ROM...");
        Add("Loc_ChkMakeLog", "Generar Spoiler Log (.txt)", "Make Spoiler Log (.txt)");
        Add("Loc_ChkMakeNuzlockeGuide", "Guía Nuzlocke (.txt)", "Nuzlocke Guide (.txt)");
        Add("Loc_MakeNuzlockeGuideDesc", "Genera un archivo .txt con los Level Caps exactos de cada líder y un checklist de todas las rutas atrapables sin duplicados.", "Generates a .txt guide with exact gym level caps and an encounter route tracker.");
        Add("Loc_ChkMakeEvoGuide", "Guía de Evoluciones (.txt)", "Evolution Guide (.txt)");
        Add("Loc_MakeEvoGuideDesc", "Genera un archivo .txt con el listado detallado de todas las evoluciones fáciles o modificadas para jugar en solitario.", "Generates a .txt guide with detailed rules for all modified/easier evolutions.");
        Add("Loc_ReadyToRandomize", "Listo para randomizar. Selecciona tus opciones y pulsa el botón.", "Ready to randomize. Select your options and click the button.");
        Add("Loc_RandAlertNoRomTitle", "Sin ROM cargada", "No ROM Loaded");
        Add("Loc_RandAlertNoRomMsg", "Por favor, carga primero una ROM antes de randomizar.\nPuedes pulsar 'Seleccionar ROM...' en la barra superior o cargarla en el Dashboard.", "Please load a ROM before randomizing.\nYou can click 'Select ROM...' on the top bar or load one in the Dashboard.");
        Add("Loc_RandSaveRomTitle", "Guardar ROM Randomizada Como", "Save Randomized ROM As");
        Add("Loc_RandStartingEngine", "Iniciando motor Universal Pokemon Randomizer ZX...", "Starting Universal Pokemon Randomizer ZX engine...");
        Add("Loc_RandSuccessTitle", "Randomización Exitosa", "Randomization Successful");
        Add("Loc_RandSuccessStatus", "¡Randomización completada con éxito! Semilla: {0}", "Randomization completed successfully! Seed: {0}");
        Add("Loc_RandSuccessMsg", "¡Tu ROM ha sido randomizada con éxito!\n\nDestino:\n{0}\n\nSemilla utilizada: {1}{2}\n\n¿Deseas abrir la carpeta contenedora en el Explorador de Windows?", "Your ROM has been randomized successfully!\n\nDestination:\n{0}\n\nSeed used: {1}{2}\n\nDo you want to open the containing folder in Windows Explorer?");
        Add("Loc_RandErrorTitle", "Error de Randomización", "Randomization Error");
        Add("Loc_RandErrorStatus", "Error en la randomización.", "Error during randomization.");
        Add("Loc_AnalysisStatsFmt", "{0} rutas analizadas • {1} entrenadores cargados • {2} Pokémon listados", "{0} routes analyzed • {1} trainers loaded • {2} Pokémon listed");
        Add("Loc_RomsFoundFmt", "({0} encontradas)", "({0} found)");

        // 4. Randomizador - Pestañas (8 Tabs)
        Add("Loc_TabTraits", "Rasgos Pokémon", "Pokemon Traits");
        Add("Loc_TabStarters", "Iniciales y Estáticos", "Starters & Statics");
        Add("Loc_TabMoves", "Movimientos", "Moves & Sets");
        Add("Loc_TabTrainers", "Entrenadores", "Trainers");
        Add("Loc_TabWild", "Pokémon Salvajes", "Wild Pokemon");
        Add("Loc_TabTms", "MT / MO y Tutores", "TM / HM & Tutors");
        Add("Loc_TabItems", "Objetos y Tiendas", "Items & Shops");

        // 5. Randomizador - Tab 1 (Rasgos Pokémon)
        Add("Loc_BaseStatsGroup", "Estadísticas Base de Pokémon", "Pokemon Base Statistics");
        Add("Loc_OptUnchanged", "Sin cambios", "Unchanged");
        Add("Loc_OptShuffle", "Barajar", "Shuffle");
        Add("Loc_OptRandom", "Aleatorio", "Random");
        Add("Loc_BaseStatsFollowEvolutions", "Seguir evoluciones", "Follow Evolutions");
        Add("Loc_BaseStatsFollowMegas", "Seguir Megaevoluciones", "Follow Mega Evolutions");
        Add("Loc_AssignEvoStatsRandomly", "Aleatorizar estadísticas añadidas al evolucionar", "Randomize Added Stats on Evolution");
        Add("Loc_UpdateBaseStatsGen", "Actualizar estadísticas base a Generación:", "Update Base Stats to Generation:");
        Add("Loc_StandardizeExpCurves", "Estandarizar curvas de EXP a:", "Standardize EXP Curves to:");
        Add("Loc_ExpMediumFast", "Medio Rápido", "Medium Fast");
        Add("Loc_ExpErratic", "Errático", "Erratic");
        Add("Loc_ExpFast", "Rápido", "Fast");
        Add("Loc_ExpMediumSlow", "Medio Lento", "Medium Slow");
        Add("Loc_ExpSlow", "Lento", "Slow");
        Add("Loc_ExpFluctuating", "Fluctuante", "Fluctuating");
        Add("Loc_ExpLegendariesSlow", "Legendarios: Lenta", "Legendaries: Slow");
        Add("Loc_ExpStrongLegendariesSlow", "Legendarios fuertes: Lenta", "Strong Legendaries: Slow");
        Add("Loc_ExpAllPokemon", "Todos los Pokémon", "All Pokemon");
        Add("Loc_PokemonTypesGroup", "Tipos de Pokémon", "Pokemon Types");
        Add("Loc_TypesFollowEvolutions", "Aleatorio (seguir evoluciones)", "Random (follow evolutions)");
        Add("Loc_TypesCompletelyRandom", "Aleatorio (completo)", "Random (completely)");
        Add("Loc_TypesFollowMegas", "Seguir Megaevoluciones", "Follow Mega Evolutions");
        Add("Loc_TypesForceDual", "Forzar tipos dobles", "Force Dual Types");
        Add("Loc_PokemonAbilitiesGroup", "Habilidades de Pokémon", "Pokemon Abilities");
        Add("Loc_AbilitiesAllowWonderGuard", "Permitir Superguarda", "Allow Wonder Guard");
        Add("Loc_AbilitiesFollowEvolutions", "Seguir evoluciones", "Follow Evolutions");
        Add("Loc_AbilitiesTrapping", "Habilidades de atrapar", "Trapping Abilities");
        Add("Loc_AbilitiesCombineDuplicate", "Combinar habilidades duplicadas", "Combine Duplicate Abilities");
        Add("Loc_AbilitiesFollowMegas", "Seguir Megaevoluciones", "Follow Mega Evolutions");
        Add("Loc_AbilitiesNegative", "Habilidades negativas", "Negative Abilities");
        Add("Loc_AbilitiesEnsureTwo", "Asegurar dos habilidades", "Ensure Two Abilities");
        Add("Loc_AbilitiesBad", "Habilidades malas", "Bad Abilities");
        Add("Loc_BtnBan", "Banear...", "Ban...");
        Add("Loc_PokemonEvolutionsGroup", "Evoluciones de Pokémon", "Pokemon Evolutions");
        Add("Loc_EvosRandomEveryLevel", "Aleatorio a cada nivel", "Random Every Level");
        Add("Loc_EvosSimilarStrength", "Fuerza similar", "Similar Strength");
        Add("Loc_EvosSameTyping", "Mismo tipo", "Same Typing");
        Add("Loc_EvosLimitThreeStages", "Limitar evoluciones a tres etapas", "Limit Evolutions to Three Stages");
        Add("Loc_EvosForceChange", "Forzar cambio de especie", "Force Change");
        Add("Loc_EvosAllowAltFormes", "Permitir formas alternativas", "Allow Alternate Formes");
        Add("Loc_ChangeImpossibleEvos", "Cambiar evoluciones imposibles o raras", "Change Impossible or Rare Evolutions");
        Add("Loc_MakeEvosEasier", "Hacer evoluciones más fáciles", "Make Evolutions Easier");
        Add("Loc_RemoveTimeBasedEvos", "Eliminar evoluciones por hora del día", "Remove Time-Based Evolutions");

        // 6. Randomizador - Tab 2 (Iniciales, Estáticos y Trades)
        Add("Loc_StartersGroup", "Pokémon Iniciales", "Starter Pokemon");
        Add("Loc_StartersCustom", "Personalizado", "Custom");
        Add("Loc_StartersCompletelyRandom", "Aleatorio (completo)", "Random (completely)");
        Add("Loc_StartersTwoEvos", "Aleatorio (básico con 2 evoluciones)", "Random (basic Pokemon with 2 evolutions)");
        Add("Loc_StartersHeldItems", "Aleatorizar objetos equipados en iniciales", "Randomize Starter Held Items");
        Add("Loc_BanBadItems", "Banear objetos malos", "Ban Bad Items");
        Add("Loc_StaticsGroup", "Pokémon Estáticos", "Static Pokemon");
        Add("Loc_StaticSwapLegendaries", "Intercambiar Legendarios y Estándares", "Swap Legendaries & Swap Standards");
        Add("Loc_StaticCompletelyRandom", "Aleatorio (completo)", "Random (completely)");
        Add("Loc_StaticSimilarStrength", "Aleatorio (fuerza similar)", "Random (similar strength)");
        Add("Loc_StaticLimit600", "Aleatorizar BST 600+", "Randomize 600+ BST");
        Add("Loc_LimitMainGameLegendaries", "Limitar Legendarios en historia principal", "Limit Main-Game Legendaries");
        Add("Loc_SwapMegaEvolvables", "Intercambiar Megaevolucionables", "Swap Mega Evolvables");
        Add("Loc_FixMusic", "Corregir música de combate", "Fix Music");
        Add("Loc_LevelModifier", "Modificador porcentual de nivel:", "Percentage Level Modifier:");
        Add("Loc_StaticAllowAltFormes", "Permitir formas alternativas", "Allow Alternate Formes");
        Add("Loc_StartersAllowAltFormes", "Permitir formas alternativas", "Allow Alternate Formes");
        Add("Loc_AllowAltFormes", "Permitir formas alternativas", "Allow Alternate Formes");
        Add("Loc_TradesGroup", "Intercambios en el Juego", "In-Game Trades");
        Add("Loc_TradesGivenOnly", "Aleatorizar sólo el Pokémon recibido", "Randomize Given Pokemon Only");
        Add("Loc_TradesGivenAndReq", "Aleatorizar Pokémon pedido y recibido", "Randomize Both Requested & Given Pokemon");
        Add("Loc_TradesAny", "Intercambio prodigioso (aceptan cualquier Pokémon)", "Wonder Trade (any Pokémon accepted)");
        Add("Loc_TradesNicknames", "Aleatorizar motes", "Randomize Nicknames");
        Add("Loc_TradesOTs", "Aleatorizar EO (Entrenador Original)", "Randomize OTs");
        Add("Loc_TradesIVs", "Aleatorizar IVs", "Randomize IVs");
        Add("Loc_TradesItems", "Aleatorizar objetos equipados", "Randomize Items");

        // 7. Randomizador - Tab 3 (Movimientos y Sets)
        Add("Loc_MoveDataGroup", "Datos de Movimientos", "Move Data");
        Add("Loc_RandomizeMovePower", "Aleatorizar potencia de movimientos", "Randomize Move Power");
        Add("Loc_RandomizeMoveAccuracy", "Aleatorizar precisión de movimientos", "Randomize Move Accuracy");
        Add("Loc_RandomizeMovePP", "Aleatorizar PP de movimientos", "Randomize Move PP");
        Add("Loc_RandomizeMoveTypes", "Aleatorizar tipos de movimientos", "Randomize Move Types");
        Add("Loc_RandomizeMoveCategory", "Aleatorizar categoría de movimientos", "Randomize Move Category");
        Add("Loc_UpdateMovesGen", "Actualizar movimientos a Generación:", "Update Moves to Generation:");
        Add("Loc_PokemonMovesetsGroup", "Sets de Movimientos de Pokémon", "Pokemon Movesets");
        Add("Loc_MovesetsPreferSTAB", "Aleatorio (preferir mismo tipo)", "Random (preferring same type)");
        Add("Loc_MovesetsCompletelyRandom", "Aleatorio (completo)", "Random (completely)");
        Add("Loc_MovesetsLogicalScaled", "Aleatorio (Escala lógica de poder por nivel)", "Random (Logical Power Scaling by Level)");
        Add("Loc_MovesetsLogicalScaledDesc", "Nivel ≤16: Pot ≤40 | Nivel ≤32: Pot ≤80 | Nivel ≤46: Pot ≤100 | Nivel >46: Sin restricciones", "Level ≤16: Pow ≤40 | Level ≤32: Pow ≤80 | Level ≤46: Pow ≤100 | Level >46: Unrestricted");
        Add("Loc_MovesetsMetronomeOnly", "Modo Sólo Metrónomo", "Metronome Only Mode");
        Add("Loc_MovesetsStabProbability", "Probabilidad de STAB:", "STAB Move Probability:");
        Add("Loc_MovesetsStabProbabilityDesc", "Porcentaje de probabilidad de que los movimientos aprendidos coincidan con los tipos del Pokémon (STAB).", "Percentage probability that learnt moves match the Pokémon's types (STAB).");
        Add("Loc_GuaranteedLevel1Moves", "Movimientos garantizados a nivel 1", "Guaranteed Level 1 Moves");
        Add("Loc_ReorderDamagingMoves", "Reordenar movimientos de daño", "Reorder Damaging Moves");
        Add("Loc_NoGameBreakingMoves", "Sin movimientos que rompan el juego", "No Game-Breaking Moves");
        Add("Loc_ForceGoodDamagingMoves", "Forzar % de buenos movimientos de daño:", "Force % of Good Damaging Moves:");
        Add("Loc_EvolutionMovesForAll", "Movimientos evolutivos para todos los Pokémon", "Evolution Moves for All Pokemon");
        Add("Loc_MovesetsBanZAndMaxMoves", "Banear Movimientos Z y Gigamax", "Ban Z-Moves & Dynamax/Gigamax Moves");
        Add("Loc_MovesetsBanZAndMaxMovesDesc", "Excluye todos los movimientos Z y movimientos Dinamax/Gigamax de los sets aprendidos por nivel (evita ataques sin PP o no ejecutables).", "Excludes all Z-Moves and Dynamax/Gigamax moves from level-up learnsets (avoids 0 PP or unexecutable attacks).");
        Add("Loc_MovesetsBanHMs", "Prohibir MOs por nivel", "Ban HMs from Learnsets");
        Add("Loc_MovesetsBanHMsDesc", "Evita que los Pokémon aprendan MOs (Corte, Surf, Fuerza, etc.) subiendo de nivel, previniendo bloquear movimientos sin Quita-Movimientos.", "Prevents Pokémon from learning HM moves (Cut, Surf, Strength, etc.) via leveling up, avoiding locked moveslots without Move Deleter.");

        // 8. Randomizador - Tab 4 (Entrenadores y Tótem)
        Add("Loc_TrainerPokemonGroup", "Pokémon de Entrenadores", "Trainer Pokemon");
        Add("Loc_TrainerModeUnchanged", "Sin cambios", "Unchanged");
        Add("Loc_TrainerModeRandom", "Aleatorio", "Random");
        Add("Loc_TrainerModeGymE4Themed", "Temático por tipo (Líderes & Alto Mando)", "Type-Themed (Gyms & E4)");
        Add("Loc_TrainerModeAllThemed", "Temático por tipo (Todos)", "Type-Themed (All)");
        Add("Loc_TrainerModeDistributed", "Distribuido", "Distributed");
        Add("Loc_TrainerModeMainPlaythrough", "Historia principal", "Main Playthrough");
        Add("Loc_DoubleBattleMode", "Modo de combate doble", "Double Battle Mode");
        Add("Loc_BetterTrainerMovesets", "Mejores sets de movimientos", "Better Movesets");
        Add("Loc_AdditionalPokemonFor", "Pokémon adicionales para...", "Additional Pokemon for...");
        Add("Loc_Boss", "Jefes", "Boss");
        Add("Loc_Important", "Importantes", "Important");
        Add("Loc_Regular", "Normales", "Regular");
        Add("Loc_AddHeldItemsTo", "Añadir objetos equipados a...", "Add Held Items to...");
        Add("Loc_BossTrainers", "Entrenadores Jefes", "Boss Trainers");
        Add("Loc_ImportantTrainers", "Entrenadores Importantes", "Important Trainers");
        Add("Loc_RegularTrainers", "Entrenadores Normales", "Regular Trainers");
        Add("Loc_ConsumableOnly", "Sólo consumibles", "Consumable Only");
        Add("Loc_SensibleItems", "Objetos útiles", "Sensible Items");
        Add("Loc_HighestLevelOnly", "Sólo al nivel más alto", "Highest Level Only");
        Add("Loc_RivalCarriesStarter", "El rival conserva su inicial toda la partida", "Rival Carries Starter Through Game");
        Add("Loc_TrainersSimilarStrength", "Intentar usar Pokémon de fuerza similar", "Try to Use Pokemon with Similar Strength");
        Add("Loc_WeightTypesByPokemon", "Ponderar tipos por número de Pokémon", "Weight Types by # of Pokemon");
        Add("Loc_DontUseLegendaries", "No usar Legendarios", "Don't Use Legendaries");
        Add("Loc_NoEarlyWonderGuard", "Sin Superguarda en juego temprano", "No Early Wonder Guard");
        Add("Loc_TrainersEarlyGameProtection", "Protección Early Game (Máx. 4 Pokémon)", "Early Game Protection (Max 4 Pokémon)");
        Add("Loc_TrainersEarlyGameProtectionDesc", "Limita a un máximo de 4 Pokémon los equipos de entrenadores antes y durante el 1er gimnasio para evitar combates imposibles al inicio.", "Limits trainer teams to a maximum of 4 Pokémon before and up to the 1st gym to prevent early-game wipes.");
        Add("Loc_NoDynamax", "Sin Dinamax ni Gigamax (Switch)", "No Dynamax or Gigantamax (Switch)");
        Add("Loc_NoDynamaxDesc", "Espada/Escudo: ningún entrenador (líderes y campeón incluidos) puede usar el Dinamax ni el Gigamax, y los Pokémon estáticos y regalados no traen el factor Gigamax.", "Sword/Shield: no trainer (gym leaders and Champion included) can Dynamax or Gigantamax, and static and gift Pokémon have no Gigantamax factor.");
        Add("Loc_RemoveDynamaxBand", "Quitar la Maximuñequera (experimental)", "Remove the Dynamax Band (experimental)");
        Add("Loc_RemoveDynamaxBandDesc", "Espada/Escudo: Magnolia no te da la Maximuñequera, así que tú tampoco puedes dinamaxizar. Experimental: sin probar en una partida; puede que alguna parte del juego (como las incursiones Dinamax) la necesite.", "Sword/Shield: Magnolia doesn't give you the Dynamax Band, so you can't Dynamax either. Experimental: not tested in a playthrough; some parts of the game (like Max Raids) may need it.");
        Add("Loc_RandomShinyTrainer", "Pokémon variocolor (Shiny) en entrenadores", "Random Shiny Trainer Pokemon");
        Add("Loc_RandomizeTrainerNames", "Aleatorizar nombres de entrenadores", "Randomize Trainer Names");
        Add("Loc_RandomizeTrainerClassNames", "Aleatorizar clases de entrenadores", "Randomize Trainer Class Names");
        Add("Loc_ForceFullyEvolvedAt", "Forzar evolución completa al nivel:", "Force Fully Evolved at Level:");
        Add("Loc_SmartLevelScalingTrainers", "Escalado inteligente por nivel y filtro anti-basura", "Smart Level Scaling & Anti-Weak Filter");
        Add("Loc_SmartLevelScalingTrainersDesc", "Fuerza evoluciones intermedias (20+) o finales (35+) y prohíbe Pokémon débiles (Luvdisc, Unown, Delibird, etc.) a niveles altos", "Forces mid evolutions (20+) or final (35+) and bans weak Pokémon (Luvdisc, Unown, Delibird, etc.) at high levels");
        Add("Loc_PokemonLeagueUnique", "La Liga Pokémon tiene Pokémon únicos:", "Pokemon League Has Unique Pokemon:");
        Add("Loc_TotemPokemonGroup", "Pokémon Tótem", "Totem Pokemon");
        Add("Loc_TotemSimilarStrength", "Aleatorio (fuerza similar)", "Random (similar strength)");
        Add("Loc_AllyPokemonGroup", "Pokémon Aliado", "Ally Pokemon");
        Add("Loc_AllySimilarStrength", "Aleatorio (fuerza similar)", "Random (similar strength)");
        Add("Loc_AurasGroup", "Auras Tótem", "Auras");
        Add("Loc_AuraSameStrength", "Aleatorio (misma potencia)", "Random (same strength)");
        Add("Loc_RandomizeHeldItems", "Aleatorizar objetos equipados", "Randomize Held Items");

        // 9. Randomizador - Tab 5 (Salvajes)
        Add("Loc_WildPokemonGroup", "Pokémon Salvajes", "Wild Pokemon");
        Add("Loc_WildAreaMapping", "Mapeo 1 a 1 por área", "Area 1-to-1 Mapping");
        Add("Loc_WildGlobalMapping", "Mapeo 1 a 1 global", "Global 1-to-1 Mapping");
        Add("Loc_WildAdditionalRuleGroup", "Regla adicional", "Additional Rule");
        Add("Loc_RuleNone", "Ninguna", "None");
        Add("Loc_RuleSimilarStrength", "Fuerza similar", "Similar Strength");
        Add("Loc_RuleCatchEmAll", "Modo Hazte con Todos", "Catch Em All Mode");
        Add("Loc_RuleTypeThemed", "Áreas temáticas por tipo", "Type Themed Areas");
        Add("Loc_SmartLevelScalingWild", "Escalado inteligente por nivel y evolución (Salvajes)", "Smart Level Scaling & Evolution (Wild)");
        Add("Loc_SmartLevelScalingWildDesc", "Escala las evoluciones (Fase 2 a 20+, Final a 35+) y reemplaza Pokémon basura (BST < 420) a niveles altos", "Scales evolutions (Stage 2 at 20+, Final at 35+) and replaces weak Pokémon (BST < 420) at high levels");
        Add("Loc_RemoveVisibleWild", "Quitar los Pokémon visibles (Switch)", "Remove visible wild Pokémon (Switch)");
        Add("Loc_RemoveVisibleWildDesc", "Espada/Escudo: ya no hay Pokémon salvajes paseando a la vista; solo quedan los que saltan sin verse en la hierba alta, el agua y la pesca, así que no sabes qué te toca hasta el combate. Ojo: las zonas que solo tenían Pokémon visibles se quedan sin encuentros. Sin probar todavía en una partida.", "Sword/Shield: no more wild Pokémon wandering in view; only the hidden ones in tall grass, water and fishing remain, so you don't know what you get until the battle. Note: areas that only had visible Pokémon end up with no encounters. Not yet tested in a playthrough.");
        Add("Loc_UseTimeBasedEncounters", "Usar encuentros basados en la hora", "Use Time Based Encounters");
        Add("Loc_SetMinCatchRate", "Fijar ratio mínimo de captura:", "Set Minimum Catch Rate:");
        Add("Loc_BalanceShakingGrass", "Equilibrar hierba movediza", "Balance Shaking Grass Pokemon");

        // 10. Randomizador - Tab 6 (MT / MO y Tutores)
        Add("Loc_TmsHmsGroup", "MT/MO", "TM/HM");
        Add("Loc_TmMovesGroup", "Movimientos de MT/MO", "TM/HM Moves");
        Add("Loc_KeepFieldMoveTMs", "Mantener MTs de movimientos de campo", "Keep Field Move TMs");
        Add("Loc_TmLevelUpSanity", "Coherencia con subida de nivel", "TM/Levelup Move Sanity");
        Add("Loc_TmCompatibilityGroup", "Compatibilidad de MT/MO", "TM/HM Compatibility");
        Add("Loc_TmCompatPreferType", "Aleatorio (preferir mismo tipo)", "Random (prefer same type)");
        Add("Loc_TmCompatCompletely", "Aleatorio (completo)", "Random (completely)");
        Add("Loc_TmCompatFull", "Compatibilidad total (100%)", "Full Compatibility");
        Add("Loc_FullHMCompat", "Compatibilidad total de MOs", "Full HM Compatibility");
        Add("Loc_MoveTutorsGroup", "Tutores de Movimientos", "Move Tutors");
        Add("Loc_MoveTutorMovesGroup", "Movimientos de Tutores", "Move Tutor Moves");
        Add("Loc_KeepFieldMoveTutors", "Mantener tutores de movimientos de campo", "Keep Field Move Tutors");
        Add("Loc_TutorLevelUpSanity", "Coherencia de tutores con subida de nivel", "Tutor/Levelup Move Sanity");
        Add("Loc_MoveTutorCompatGroup", "Compatibilidad de Tutores", "Move Tutor Compatibility");
        Add("Loc_TutorCompatPreferType", "Aleatorio (preferir mismo tipo)", "Random (prefer same type)");
        Add("Loc_TutorCompatFull", "Compatibilidad total", "Full Compatibility");

        // 11. Randomizador - Tab 7 (Objetos y Tiendas)
        Add("Loc_FieldItemsGroup", "Objetos de Campo", "Field Items");
        Add("Loc_FieldItemsRandomEven", "Aleatorio (distribución equitativa)", "Random (even distribution)");
        Add("Loc_PickupItemsGroup", "Objetos de Recogida (Pickup)", "Pickup Items");
        Add("Loc_SpecialShopsGroup", "Tiendas Especiales", "Special Shops");
        Add("Loc_BanOPShopItems", "Banear objetos de tienda rotos (OP)", "Ban Overpowered Shop Items");
        Add("Loc_BanRegularShopItems", "Banear objetos normales de tienda", "Ban Regular Shop Items");
        Add("Loc_BalanceShopPrices", "Equilibrar precios de tiendas", "Balance Shop Item Prices");
        Add("Loc_GuaranteeEvoItems", "Garantizar objetos de evolución", "Guarantee Evolution Items");
        Add("Loc_GuaranteeXItems", "Garantizar objetos de combate (X Items)", "Guarantee X Items");

        // 12. Randomizador - Tab 8 (Ajustes Varios)
        Add("Loc_RaceMode", "Modo Carrera (Anti-Cheat: oculta semilla y desactiva logs)", "Race Mode (Anti-Cheat: disables log & hides seed)");
        Add("Loc_ShinyChance", "Probabilidad de Pokémon variocolor (Shiny)", "Random Shiny Trainer Pokemon / Shiny Boost");

        // 13. Explorador & Pokédex
        Add("Loc_ExplorerTitle", "Explorador de Rutas y Encuentros", "Route & Encounter Explorer");
        Add("Loc_ExplorerSubtitle", "Analiza cada zona, hierba, surf, pesca y equipos de entrenadores", "Analyze every zone, grass, surf, fishing, and trainer teams");
        Add("Loc_TabWildEncounters", "Encuentros Salvajes", "Wild Encounters");
        Add("Loc_TabTrainerTeams", "Entrenadores de la Zona", "Zone Trainers");
        Add("Loc_ColSlot", "Slot", "Slot");
        Add("Loc_ColSpecies", "Especie", "Species");
        Add("Loc_ColLevel", "Nivel", "Level");
        Add("Loc_ColRate", "Probabilidad", "Encounter Rate");
        Add("Loc_ColMethod", "Método", "Method");
        Add("Loc_ExplorerEmptyTitle", "Ninguna ROM analizada aún", "No ROM analyzed yet");
        Add("Loc_ExplorerEmptyDesc", "Carga una ROM de Pokémon (GB, GBA, NDS, 3DS o Switch) en el Dashboard. El sistema extraerá automáticamente todas las rutas, probabilidades de aparición y equipos de entrenadores.", "Load a Pokemon ROM (GB, GBA, NDS, 3DS, or Switch) in the Dashboard. The system will automatically extract all routes, encounter rates, and trainer teams.");
        Add("Loc_PokedexTitle", "Explorador de Pokémon de la ROM", "ROM Pokémon Explorer");
        Add("Loc_PokedexSearchPlaceholder", "Buscar por nombre, número o tipo...", "Search by name, number or type...");
        Add("Loc_FilterAllTypes", "Todos los Tipos", "All Types");
        Add("Loc_StatHP", "PS", "HP");
        Add("Loc_StatAtk", "Ataque", "Attack");
        Add("Loc_StatDef", "Defensa", "Defense");
        Add("Loc_StatSpA", "At. Esp", "Sp. Atk");
        Add("Loc_StatSpD", "Def. Esp", "Sp. Def");
        Add("Loc_StatSpe", "Velocidad", "Speed");
        Add("Loc_StatTotal", "Total", "Total");
        Add("Loc_AbilitiesLabel", "Habilidades:", "Abilities:");
        Add("Loc_EvolutionChain", "Cadena Evolutiva:", "Evolution Chain:");
        Add("Loc_PokedexEmptyTitle", "Explorador de Pokémon no disponible", "Pokémon Explorer Not Available");
        Add("Loc_PokedexEmptyDesc", "Carga una ROM en el Centro de Control para consultar todas las especies nativas de esa entrega con sus estadísticas completas y learnsets.", "Load a ROM in the Dashboard to inspect all native species for that title with complete base stats and learnsets.");
        Add("Loc_RealRomDataBadge", "Datos Reales de la ROM", "Real ROM Data");
        Add("Loc_PokedexSub", "Explora las estadísticas base, habilidades, evoluciones y movimientos aprendidos de cada especie en esta ROM.", "Explore base stats, abilities, evolutions, and learned moves for every species in this ROM.");
        Add("Loc_RomEditPending", "⚠️ Cambios pendientes: {0} Pokémon", "⚠️ Pending changes: {0} Pokémon");
        Add("Loc_RomEditSaveRom", "💾 Guardar Cambios en la ROM", "💾 Save Changes to ROM");
        Add("Loc_RomEditDiscard", "Deshacer", "Discard");
        Add("Loc_RomEditDiscardAll", "Deshacer Todo", "Discard All");
        Add("Loc_RomEditSaving", "Reconstruyendo ROM con los nuevos datos...", "Rebuilding ROM with new data...");
        Add("Loc_RomEditSaveSuccess", "¡ROM modificada y reconstruida con éxito! Se ha creado una copia de seguridad .bak", "ROM successfully modified and rebuilt! A .bak backup copy has been created.");
        Add("Loc_RomEditConfirmTitle", "Confirmar Modificación de ROM", "Confirm ROM Modification");
        Add("Loc_RomEditConfirmDesc", "¿Deseas guardar y reconstruir la ROM con las modificaciones realizadas?\n\nArchivo: {0}\nSe creará automáticamente una copia de seguridad ({0}.bak).", "Do you want to save and rebuild the ROM with the applied changes?\n\nFile: {0}\nA backup copy will be automatically created ({0}.bak).");
        Add("Loc_RomEditAddMove", "+ Añadir Movimiento", "+ Add Move");
        Add("Loc_RomEditDeleteMove", "Eliminar", "Delete");
        Add("Loc_RomEditAbility1", "Habilidad 1", "Ability 1");
        Add("Loc_RomEditAbility2", "Habilidad 2", "Ability 2");
        Add("Loc_RomEditAbilityHidden", "Habilidad Oculta", "Hidden Ability");
        Add("Loc_RomEditLearnsetEditor", "EDITOR DE APRENDIZAJE POR NIVEL", "LEVEL-UP LEARNSET EDITOR");
        Add("Loc_RomEditAbilitiesEditor", "HABILIDADES DE LA ESPECIE", "SPECIES ABILITIES");

        // Explorador de Tiendas y Precios
        Add("Loc_ShopExplorerTitle", "Explorador de Tiendas y Precios", "Shop & Price Explorer");
        Add("Loc_ShopExplorerSub", "Visualiza y edita los objetos que vende cada tienda de la ROM, o ajusta precios globales como en pk3ds.", "View and edit shop inventories in the ROM, or adjust global prices like in pk3ds.");
        Add("Loc_ShopTabMarts", "🏪 Tiendas e Inventarios", "🏪 Shops & Inventories");
        Add("Loc_ShopTabPrices", "💰 Editor Global de Precios", "💰 Global Price Editor");
        Add("Loc_ShopEmptyTitle", "Explorador de Tiendas no disponible", "Shop Explorer Not Available");
        Add("Loc_ShopEmptyDesc", "Carga una ROM en el Centro de Control para explorar todas las tiendas, bazares y boutiques del juego.", "Load a ROM in the Dashboard to explore all marts, emporiums, and boutiques in the game.");
        Add("Loc_ShopListHeader", "TIENDAS DE LA ROM", "ROM SHOPS");
        Add("Loc_ShopSearchPlaceholder", "Buscar tienda...", "Search shop...");
        Add("Loc_ShopItemSearchPlaceholder", "Buscar objeto por nombre o #ID...", "Search item by name or #ID...");
        Add("Loc_ShopAddItem", "+ Añadir Objeto", "+ Add Item");
        Add("Loc_ShopRemoveItem", "Eliminar", "Remove");
        Add("Loc_ShopColId", "ID", "ID");
        Add("Loc_ShopColItem", "Objeto", "Item");
        Add("Loc_ShopColBuyPrice", "Precio Compra", "Buy Price");
        Add("Loc_ShopColSellPrice", "Precio Venta", "Sell Price");
        Add("Loc_ShopColActions", "Acciones", "Actions");
        Add("Loc_PriceBatchHeader", "AJUSTES GLOBALES DE PRECIOS", "GLOBAL PRICE ADJUSTMENTS");
        Add("Loc_PriceBatchHalf", "Mitad de Precio (-50%)", "Half Price (-50%)");
        Add("Loc_PriceBatchDouble", "Doble de Precio (x2)", "Double Price (x2)");
        Add("Loc_PriceBatchBalanced", "Precios Balanceados ZX", "ZX Balanced Prices");
        Add("Loc_PriceBatchReset", "Restaurar Originales", "Reset Original");
        Add("Loc_PriceBatchApplyCustom", "Aplicar Factor", "Apply Multiplier");
        Add("Loc_PriceColOriginal", "Precio Original", "Original Price");
        Add("Loc_PriceColStatus", "Estado", "Status");
        Add("Loc_PriceStatusModified", "Modificado", "Modified");
        Add("Loc_PriceStatusOriginal", "Original", "Original");
        Add("Loc_ShopPendingChanges", "⚠️ {0} cambios pendientes", "⚠️ {0} pending changes");
        Add("Loc_ShopSaveSuccess", "¡Tiendas y precios actualizados con éxito en la ROM!", "Shops and prices successfully updated in ROM!");

        // Wikidex Universal
        Add("Loc_WikidexTitle", "Wikidex Universal", "Universal Wikidex");
        Add("Loc_WikidexSub", "Enciclopedia completa e independiente de ROMs • Gen 1 a Gen 9 (1025 Pokémon)", "Complete ROM-independent encyclopedia • Gen 1 to Gen 9 (1025 Pokémon)");
        Add("Loc_WikidexSearchPlaceholder", "Buscar especie (#ID, nombre o tipo)...", "Search species (#ID, name, or type)...");
        Add("Loc_WikidexFilterAllGens", "Todas las Gens", "All Gens");
        Add("Loc_WikidexFilterAllTypes", "Todos los Tipos", "All Types");
        Add("Loc_WikidexBaseStats", "ESTADÍSTICAS BASE", "BASE STATS");
        Add("Loc_WikidexDefensiveChart", "TABLA DEFENSIVA (DAÑO RECIBIDO)", "DEFENSIVE TABLE (DAMAGE RECEIVED)");
        Add("Loc_WikidexOffensiveChart", "TABLA OFENSIVA (COBERTURA STAB)", "OFFENSIVE TABLE (STAB COVERAGE)");
        Add("Loc_WikidexEvolutions", "LÍNEA EVOLUTIVA", "EVOLUTION LINE");
        Add("Loc_WikidexLearnset", "MOVIMIENTOS POR NIVEL", "LEVEL-UP LEARNSET");
        Add("Loc_WikidexPhysicalData", "DATOS BIOLÓGICOS Y DE CAPTURA", "BIOLOGICAL & CAPTURE DATA");
        Add("Loc_WikidexAbilities", "HABILIDADES", "ABILITIES");
        Add("Loc_WikidexHeight", "Altura", "Height");
        Add("Loc_WikidexWeight", "Peso", "Weight");
        Add("Loc_WikidexGender", "Género", "Gender");
        Add("Loc_WikidexCatchRate", "Ratio Captura", "Catch Rate");
        Add("Loc_WikidexBaseExp", "EXP Base", "Base EXP");
        Add("Loc_WikidexEggGroups", "Grupos Huevo", "Egg Groups");
        Add("Loc_WikidexWeakExtreme", "Superdébil (×4)", "Extreme Weakness (×4)");
        Add("Loc_WikidexWeak", "Débil (×2)", "Weakness (×2)");
        Add("Loc_WikidexNormal", "Daño Normal (×1)", "Normal Damage (×1)");
        Add("Loc_WikidexResist", "Resistente (×½)", "Resistant (×½)");
        Add("Loc_WikidexResistExtreme", "Superresistente (×¼)", "Extreme Resistance (×¼)");
        Add("Loc_WikidexImmune", "Inmune (×0)", "Immune (×0)");
        Add("Loc_WikidexMatchupTitle", "EFECTIVIDAD DE TIPOS (DAÑO RECIBIDO)", "TYPE EFFECTIVENESS (DAMAGE TAKEN)");
        Add("Loc_WikidexDamageTaken", "Daño recibido", "Damage taken");
        Add("Loc_WikidexTypes", "Tipos", "Types");
        Add("Loc_WikidexRowX4", "Superdébil a", "Very weak to");
        Add("Loc_WikidexRowX2", "Débil a", "Weak to");
        Add("Loc_WikidexRowX1", "Daño normal", "Normal damage");
        Add("Loc_WikidexRowHalf", "Resistente a", "Resistant to");
        Add("Loc_WikidexRowQuarter", "Superresistente a", "Very resistant to");
        Add("Loc_WikidexRowX0", "Inmune a", "Immune to");
        Add("Loc_WikidexNone", "Ninguno", "None");
        Add("Loc_WikidexMatchupNote", "Según la última generación, en combate normal.", "Based on the latest generation, under normal battle conditions.");
        Add("Loc_WikidexStatsTitle", "CARACTERÍSTICAS BASE", "BASE STATS");
        Add("Loc_WikidexStatsHeader", "Características base", "Base stats");
        Add("Loc_WikidexLevel50", "Nivel 50", "Level 50");
        Add("Loc_WikidexLevel100", "Nivel 100", "Level 100");
        Add("Loc_WikidexMin", "Mín.", "Min.");
        Add("Loc_WikidexMax", "Máx.", "Max.");
        Add("Loc_WikidexStatsNote", "Mín.: naturaleza desfavorable, 0 EVs y 0 IVs. Máx.: naturaleza favorable, 252 EVs y 31 IVs.", "Min.: hindering nature, 0 EVs and 0 IVs. Max.: beneficial nature, 252 EVs and 31 IVs.");
        // Textos fijos de las vistas (antes escritos a mano en el XAML)
        Add("Loc_Ui_None", "(Ninguno)", "(None)");
        Add("Loc_Ui_Empty", "(Vacío)", "(Empty)");
        Add("Loc_Ui_AddItem", "+ Añadir Objeto", "+ Add Item");
        Add("Loc_Ui_00Items", "0 / 0 Objetos", "0 / 0 Items");
        Add("Loc_Ui_00Zones", "0 / 0 zonas", "0 / 0 zones");
        Add("Loc_Ui_0PokMonLoaded", "0 Pokémon cargados", "0 Pokémon loaded");
        Add("Loc_Ui_0Shops0Items", "0 Tiendas • 0 Objetos", "0 Shops • 0 Items");
        Add("Loc_Ui_0BoxesSelected0Eggs", "0 cajas seleccionadas (0 huevos)", "0 boxes selected (0 eggs)");
        Add("Loc_Ui_0Trainers", "0 entrenadores", "0 trainers");
        Add("Loc_Ui_0Species", "0 especies", "0 species");
        Add("Loc_Ui_0Statics", "0 estáticos", "0 statics");
        Add("Loc_Ui_0Modified", "0 modificados", "0 modified");
        Add("Loc_Ui_0Moves", "0 movimientos", "0 moves");
        Add("Loc_Ui_0Items", "0 objetos", "0 items");
        Add("Loc_Ui_100AllShiny", "100% (¡Todos Shiny!)", "100% (All Shiny!)");
        Add("Loc_Ui_1025Found", "1025 encontradas", "1025 found");
        Add("Loc_Ui_2In100002Standard", "2 de 1000 (0.2% - Estándar)", "2 in 1000 (0.2% - Standard)");
        Add("Loc_Ui_Actions", "ACCIONES", "ACTIONS");
        Add("Loc_Ui_Atk", "ATQ", "ATK");
        Add("Loc_Ui_Friendship", "Amistad", "Friendship");
        Add("Loc_Ui_EnlargesOrShrinksTheWholeMainWindow", "Amplía o reduce toda la ventana principal", "Enlarges or shrinks the whole main window");
        Add("Loc_Ui_AppliesAThemeCopiedWithCopyThemeCode", "Aplica un tema copiado con «Copiar código del tema»", "Applies a theme copied with \"Copy theme code\"");
        Add("Loc_Ui_SpAtk", "At. Esp.", "Sp. Atk");
        Add("Loc_Ui_Attack", "Ataque", "Attack");
        Add("Loc_Ui_AddToShop", "Añadir a la Tienda", "Add to Shop");
        Add("Loc_Ui_MoveDown", "Bajar orden", "Move down");
        Add("Loc_Ui_HeaderGlow", "Brillo de la cabecera", "Header glow");
        Add("Loc_Ui_SearchBySpeciesSpanishOrEnglishNicknameO", "Busca por especie (en español o inglés), por mote o por número de la Pokédex.", "Search by species (Spanish or English), nickname or Pokédex number.");
        Add("Loc_Ui_SearchAndPickTheItemYouWantToAddToThisPo", "Busca y selecciona el objeto que deseas añadir a esta bolsa", "Search and pick the item you want to add to this pouch");
        Add("Loc_Ui_SearchPokMon", "Buscar Pokémon", "Search Pokémon");
        Add("Loc_Ui_TraitsAndEvolution", "CARACTERÍSTICAS Y EVOLUCIÓN", "TRAITS AND EVOLUTION");
        Add("Loc_Ui_FullItemCatalog", "CATÁLOGO GENERAL DE OBJETOS", "FULL ITEM CATALOG");
        Add("Loc_Ui_GrowthRate", "CRECIMIENTO", "GROWTH RATE");
        Add("Loc_Ui_PreviousBoxWhileDraggingAPokMonHoverHere", "Caja anterior (mientras arrastras un Pokémon, pasa por encima para cambiar de caja)", "Previous box (while dragging a Pokémon, hover here to switch box)");
        Add("Loc_Ui_NextBoxWhileDraggingAPokMonHoverHereToSw", "Caja siguiente (mientras arrastras un Pokémon, pasa por encima para cambiar de caja)", "Next box (while dragging a Pokémon, hover here to switch box)");
        Add("Loc_Ui_WorkOutTheSecondaryColorAutomaticallyToM", "Calcular el secundario automáticamente a juego con el principal", "Work out the secondary color automatically to match the main one");
        Add("Loc_Ui_ChangePokMon", "Cambiar Pokémon...", "Change Pokémon...");
        Add("Loc_Ui_Cancel", "Cancelar", "Cancel");
        Add("Loc_Ui_Category", "Categoría", "Category");
        Add("Loc_Ui_Close", "Cerrar", "Close");
        Add("Loc_Ui_Girl", "Chica (♀)", "Girl (♀)");
        Add("Loc_Ui_Boy", "Chico (♂)", "Boy (♂)");
        Add("Loc_Ui_OriginalColorClickToGoBackToIt", "Color inicial (clic para volver a él)", "Original color (click to go back to it)");
        Add("Loc_Ui_NewColor", "Color nuevo", "New color");
        Add("Loc_Ui_RandomAccentColors", "Colores de acento aleatorios", "Random accent colors");
        Add("Loc_Ui_QuickColors", "Colores rápidos", "Quick colors");
        Add("Loc_Ui_Regular", "Comunes", "Regular");
        Add("Loc_Ui_ConfirmGreen", "Confirmar (verde)", "Confirm (green)");
        Add("Loc_Ui_CopiesYourThemeToTheClipboardToShareOrKe", "Copia tu tema al portapapeles para compartirlo o guardarlo", "Copies your theme to the clipboard to share or keep it");
        Add("Loc_Ui_FromSquareCorners0ToVeryRounded200", "De esquinas rectas (0 %) a muy redondeadas (200 %)", "From square corners (0 %) to very rounded (200 %)");
        Add("Loc_Ui_SpDef", "Def. Esp.", "Sp. Def");
        Add("Loc_Ui_Defense", "Defensa", "Defense");
        Add("Loc_Ui_ColorGradientOfTheTopBar", "Degradado de color de la barra superior", "Color gradient of the top bar");
        Add("Loc_Ui_Off0None", "Desactivado (0% - Ninguno)", "Off (0% - None)");
        Add("Loc_Ui_Undo", "Deshacer", "Undo");
        Add("Loc_Ui_Edited", "EDITADA", "EDITED");
        Add("Loc_Ui_Trainers", "ENTRENADORES", "TRAINERS");
        Add("Loc_Ui_PokMonSpecies", "ESPECIES POKÉMON", "POKÉMON SPECIES");
        Add("Loc_Ui_Status", "ESTADO", "STATUS");
        Add("Loc_Ui_StatsBattleBase", "ESTADÍSTICAS (COMBATE / BASE)", "STATS (BATTLE / BASE)");
        Add("Loc_Ui_BaseStats", "ESTADÍSTICAS BASE", "BASE STATS");
        Add("Loc_Ui_BaseExperience", "EXPERIENCIA BASE", "BASE EXPERIENCE");
        Add("Loc_Ui_ChooseWhichPokMonGoesInThisEncounterOrSt", "Elige qué Pokémon ocupará este encuentro o inicial", "Choose which Pokémon goes in this encounter or starter");
        Add("Loc_Ui_ChooseWhichItemGoesInThisSpotOnTheRoute", "Elige qué objeto ocupará esta posición en la ruta", "Choose which item goes in this spot on the route");
        Add("Loc_Ui_RemoveFromShop", "Eliminar de la tienda", "Remove from shop");
        Add("Loc_Ui_RemoveMove", "Eliminar movimiento", "Remove move");
        Add("Loc_Ui_EncryptionHex", "Encriptación (hex)", "Encryption (hex)");
        Add("Loc_Ui_FatefulEncounter", "Encuentro fiel (Fateful Encounter)", "Fateful Encounter");
        Add("Loc_Ui_ActualEncounters", "Encuentros reales", "Actual encounters");
        Add("Loc_Ui_Trainer", "Entrenador", "Trainer");
        Add("Loc_Ui_TrainerOt", "Entrenador (EO)", "Trainer (OT)");
        Add("Loc_Ui_ThisAreaHasNoGroundItemsOrTmsInThisVersi", "Esta zona no contiene objetos recogibles en el suelo ni MTs en esta versión del juego.", "This area has no ground items or TMs in this version of the game.");
        Add("Loc_Ui_Browse", "Examinar...", "Browse...");
        Add("Loc_Ui_BackgroundCardsAndTextAccentColorsAreKep", "Fondo, tarjetas y texto. Los colores de acento se mantienen al cambiar de tema.", "Background, cards and text. Accent colors are kept when you switch themes.");
        Add("Loc_Ui_Font", "Fuente", "Font");
        Add("Loc_Ui_SavingChangesToTheRom", "Guardando cambios en la ROM...", "Saving changes to the ROM...");
        Add("Loc_Ui_SavingItemsToTheRom", "Guardando objetos en la ROM...", "Saving items to the ROM...");
        Add("Loc_Ui_Gender", "GÉNERO", "GENDER");
        Add("Loc_Ui_OtGender", "Género del EO", "OT gender");
        Add("Loc_Ui_Female", "Hembra (♀)", "Female (♀)");
        Add("Loc_Ui_FlipPid", "Invertir PID", "Flip PID");
        Add("Loc_Ui_GoToPokMon", "Ir al Pokémon", "Go to Pokémon");
        Add("Loc_Ui_Bosses", "Jefes", "Bosses");
        Add("Loc_Ui_LaunchesTheAdvancedNintendoSwitchEditorA", "Lanza el editor y randomizador avanzado para Nintendo Switch (pkNX)", "Launches the advanced Nintendo Switch editor and randomizer (pkNX)");
        Add("Loc_Ui_LaunchPknxForThisNintendoSwitchGame", "Lanzar pkNX para este juego de Nintendo Switch", "Launch pkNX for this Nintendo Switch game");
        Add("Loc_Ui_Legality", "Legalidad", "Legality");
        Add("Loc_Ui_ReadyToGenerateEggs", "Listo para generar huevos", "Ready to generate eggs");
        Add("Loc_Ui_EvolutionLine", "LÍNEA EVOLUTIVA", "EVOLUTION LINE");
        Add("Loc_Ui_Leaders", "Líderes", "Leaders");
        Add("Loc_Ui_Modified", "MODIFICADO", "MODIFIED");
        Add("Loc_Ui_Moves", "MOVIMIENTOS (ESPAÑOL)", "MOVES");
        Add("Loc_Ui_Male", "Macho (♂)", "Male (♂)");
        Add("Loc_Ui_SameOptionsAsTheOtherGamesGreyedOutOnesD", "Mismas opciones que el resto de juegos. Las que salen en gris no existen en la 8.ª generación.", "Same options as the other games. Greyed-out ones do not exist in Generation 8.");
        Add("Loc_Ui_ChangeAbilitiesOrMovesAndPressSaveToRebu", "Modifica habilidades o movimientos y pulsa Guardar para reconstruir la ROM.", "Change abilities or moves and press Save to rebuild the ROM.");
        Add("Loc_Ui_ChangeThisItemInTheRom", "Modificar este objeto en la ROM", "Change this item in the ROM");
        Add("Loc_Ui_DeveloperModeEnabled", "Modo Desarrollador Activado", "Developer Mode Enabled");
        Add("Loc_Ui_Move", "Movimiento", "Move");
        Add("Loc_Ui_Moves2", "Movimientos", "Moves");
        Add("Loc_Ui_RelearnMoves", "Movimientos recordados (Relearn)", "Relearn moves");
        Add("Loc_Ui_Max", "Máx", "Max");
        Add("Loc_Ui_Nature", "NATURALEZA", "NATURE");
        Add("Loc_Ui_Level", "Nivel", "Level");
        Add("Loc_Ui_NoGroundItemsRecordedForThisArea", "No se registran objetos en el suelo para esta zona", "No ground items recorded for this area");
        Add("Loc_Ui_Item", "OBJETO", "ITEM");
        Add("Loc_Ui_Original2", "ORIGINAL", "ORIGINAL");
        Add("Loc_Ui_OriginalVanilla", "Original (Vanilla)", "Original (Vanilla)");
        Add("Loc_Ui_BuyPrice", "PRECIO COMPRA", "BUY PRICE");
        Add("Loc_Ui_BuyPriceEditable", "PRECIO COMPRA (EDITABLE)", "BUY PRICE (EDITABLE)");
        Add("Loc_Ui_SellPrice", "PRECIO VENTA", "SELL PRICE");
        Add("Loc_Ui_HoverToSeeTheNameClickToApplyItToTheColo", "Pasa el ratón por encima para ver el nombre. Haz clic para aplicarlo al color que estás editando.", "Hover to see the name. Click to apply it to the color you are editing.");
        Add("Loc_Ui_Pow", "Pot.", "Pow.");
        Add("Loc_Ui_Acc", "Prec.", "Acc.");
        Add("Loc_Ui_Main", "Principal", "Main");
        Add("Loc_Ui_RemoveTheSelectedItemFromTheBag", "Quitar el objeto seleccionado de la bolsa", "Remove the selected item from the bag");
        Add("Loc_Ui_CatchRate", "RATIO DE CAPTURA", "CATCH RATE");
        Add("Loc_Ui_Routes", "RUTAS", "ROUTES");
        Add("Loc_Ui_ReloadBox", "Recargar caja", "Reload box");
        Add("Loc_Ui_RebuildingRomWithThePokerandozxEngine", "Reconstruyendo ROM con motor PokeRandoZX...", "Rebuilding ROM with the PokeRandoZX engine...");
        Add("Loc_Ui_CornerRounding", "Redondeo de esquinas", "Corner rounding");
        Add("Loc_Ui_LiveLogOfRomDetectionCitraSavesAndRandom", "Registro en tiempo real de detección de ROMs, partidas de Citra y operaciones del randomizador.", "Live log of ROM detection, Citra saves and randomizer operations.");
        Add("Loc_Ui_RestoresThisPokMonSOriginalAbilitiesAndM", "Restaura las habilidades y movimientos originales de este Pokémon", "Restores this Pokémon's original abilities and moves");
        Add("Loc_Ui_RestoreShop", "Restaurar Tienda", "Restore Shop");
        Add("Loc_Ui_RestoreTheOriginalVanillaSpecies", "Restaurar especie original vanilla", "Restore the original vanilla species");
        Add("Loc_Ui_Spa", "SPA", "SPA");
        Add("Loc_Ui_Spd", "SPD", "SPD");
        Add("Loc_Ui_Secondary", "Secundario", "Secondary");
        Add("Loc_Ui_SelectATrainer", "Selecciona un entrenador", "Select a trainer");
        Add("Loc_Ui_SelectARoute", "Selecciona una ruta", "Select a route");
        Add("Loc_Ui_SelectAShop", "Selecciona una tienda", "Select a shop");
        Add("Loc_Ui_Select", "Seleccionar", "Select");
        Add("Loc_Ui_SelectPokMonSpecies", "Seleccionar Especie Pokémon", "Select Pokémon Species");
        Add("Loc_Ui_SelectItem", "Seleccionar Objeto", "Select Item");
        Add("Loc_Ui_IfYouHaveRyujinxItsModsFolderIsUsedYouCa", "Si tienes Ryujinx, se usa su carpeta de mods. También puedes elegir la tarjeta SD de una consola con Atmosphère.", "If you have Ryujinx, its mods folder is used. You can also pick the SD card of a console running Atmosphère.");
        Add("Loc_Ui_Genderless", "Sin género (—)", "Genderless (—)");
        Add("Loc_Ui_MoveUp", "Subir orden", "Move up");
        Add("Loc_Ui_BaseTotal", "TOTAL BASE", "BASE TOTAL");
        Add("Loc_Ui_BaseTotalBst", "TOTAL BASE (BST)", "BASE TOTAL (BST)");
        Add("Loc_Ui_InterfaceSize", "Tamaño de la interfaz", "Interface size");
        Add("Loc_Ui_TextSize", "Tamaño de la letra", "Text size");
        Add("Loc_Ui_TextSizeTip", "Agranda o achica solo el texto. Con las fuentes pixel, los tamaños marcados como «nítida» se ven sin bordes irregulares.", "Makes only the text bigger or smaller. With pixel fonts, sizes marked “sharp” have no uneven edges.");
        Add("Loc_Ui_Sharp", "nítida", "sharp");
        Add("Loc_Ui_PixelFonts", "Fuentes pixel", "Pixel fonts");
        Add("Loc_Ui_WindowsFonts", "Fuentes de Windows", "Windows fonts");
        Add("Loc_Ui_BackgroundTint", "Tinte del fondo", "Background tint");
        Add("Loc_Ui_Type", "Tipo", "Type");
        Add("Loc_Ui_TintsBackgroundsAndCardsWithTheMainColor", "Tiñe fondos y tarjetas con el color principal", "Tints backgrounds and cards with the main color");
        Add("Loc_Ui_All", "Todos", "All");
        Add("Loc_Ui_UseMySecondaryColorInsteadOfGreenSaveSet", "Usar mi color secundario en vez del verde (botones Guardar, Fijar, Aplicar...)", "Use my secondary color instead of green (Save, Set, Apply... buttons)");
        Add("Loc_Ui_Spe", "VEL", "SPE");
        Add("Loc_Ui_Speed", "Velocidad", "Speed");
        Add("Loc_Ui_GoesBackToTheOriginalPokeomniverseLook", "Vuelve al aspecto original de PokeOmniverse", "Goes back to the original PokeOmniverse look");
        Add("Loc_Ui_CapsulesInTheMedicinePocket", "cápsulas en bolsillo Medicinas", "capsules in the Medicine pocket");
        Add("Loc_Ui_DiscardChanges", "↺ Descartar Cambios", "↺ Discard Changes");
        Add("Loc_Ui_Original", "↺ Original", "↺ Original");
        Add("Loc_Ui_Reset", "↺ Restablecer", "↺ Reset");
        Add("Loc_Ui_RevertPokMon", "↺ Revertir Pokémon", "↺ Revert Pokémon");
        Add("Loc_Ui_SortByLevel", "⇅ Ordenar por Nivel", "⇅ Sort by Level");
        Add("Loc_Ui_0PendingChanges", "⚠️ 0 cambios pendientes", "⚠️ 0 pending changes");
        Add("Loc_Ui_1PokMonModified", "⚠️ 1 Pokémon modificado", "⚠️ 1 Pokémon modified");
        Add("Loc_Ui_1StaticModified", "⚠️ 1 estático modificado", "⚠️ 1 static modified");
        Add("Loc_Ui_OpenInPknx", "⚡ Abrir en pkNX", "⚡ Open in pkNX");
        Add("Loc_Ui_OpenPknx", "⚡ Abrir pkNX", "⚡ Open pkNX");
        Add("Loc_Ui_Wheel", "⚪ Rueda", "⚪ Wheel");
        Add("Loc_Ui_PendingChange", "✏️ MODIFICADO PENDIENTE", "✏️ PENDING CHANGE");
        Add("Loc_Ui_Shiny", "✨ Variocolor (Shiny)", "✨ Shiny");
        Add("Loc_Ui_Square", "⬛ Cuadrado", "⬛ Square");
        Add("Loc_Ui_StaticsAndStarters", "⭐ Estáticos & Iniciales", "⭐ Statics & Starters");
        Add("Loc_Ui_Starters", "⭐ Iniciales", "⭐ Starters");
        Add("Loc_Ui_BaseTheme", "🌗 Tema base", "🌗 Base theme");
        Add("Loc_Ui_Encounters", "🌿 Encuentros", "🌿 Encounters");
        Add("Loc_Ui_GiftsAndMegas", "🎁 Regalos & Megas", "🎁 Gifts & Megas");
        Add("Loc_Ui_AddItemToInventory", "🎒 Añadir Objeto al Inventario", "🎒 Add Item to Inventory");
        Add("Loc_Ui_GroundItems", "🎒 Objetos del Suelo", "🎒 Ground Items");
        Add("Loc_Ui_Colors", "🎨 Colores", "🎨 Colors");
        Add("Loc_Ui_Customize", "🎨 Personalizar", "🎨 Customize");
        Add("Loc_Ui_Randomized", "🎲 RANDOMIZADO", "🎲 RANDOMIZED");
        Add("Loc_Ui_SurpriseMe", "🎲 Sorpréndeme", "🎲 Surprise me");
        Add("Loc_Ui_Legendaries", "👑 Legendarios", "👑 Legendaries");
        Add("Loc_Ui_Save", "💾 Guardar", "💾 Save");
        Add("Loc_Ui_SaveStaticsToRom", "💾 Guardar Estáticos en ROM", "💾 Save Statics to ROM");
        Add("Loc_Ui_SaveItemsToRom", "💾 Guardar Objetos en ROM", "💾 Save Items to ROM");
        Add("Loc_Ui_FieldTms", "💿 MTs de Campo", "💿 Field TMs");
        Add("Loc_Ui_CopyThemeCode", "📋 Copiar código del tema", "📋 Copy theme code");
        Add("Loc_Ui_SpeciesAndStats", "📖 Especies & Stats", "📖 Species & Stats");
        Add("Loc_Ui_PasteCode", "📥 Pegar código", "📥 Paste code");
        Add("Loc_Ui_Trades", "🔄 Intercambios", "🔄 Trades");
        Add("Loc_Ui_TypeToSearchAbilities", "🔍 Escribe para buscar habilidad", "🔍 Type to search abilities");
        Add("Loc_Ui_HiddenDowsing", "🔍 Ocultos (Zahorí)", "🔍 Hidden (Dowsing)");
        Add("Loc_Ui_Visible", "🔴 Visibles", "🔴 Visible");
        Add("Loc_Ui_Others", "🗑️ Otros", "🗑️ Others");
        Add("Loc_Ui_FineTuning", "🛠 Ajustes finos", "🛠 Fine tuning");
        Add("Loc_Ui_PokMonRomEditor", "🛠️ EDITOR DE ROM POKÉMON", "🛠️ POKÉMON ROM EDITOR");
        Add("Loc_Ui_Fossils", "🦴 Fósiles", "🦴 Fossils");
        Add("Loc_WikidexOffExtreme", "Súper Eficaz Dual (×4)", "Super Effective Dual (×4)");
        Add("Loc_WikidexOffSuper", "Súper Eficaz (×2)", "Super Effective (×2)");
        Add("Loc_WikidexOffNormal", "Eficaz Normal (×1)", "Normal Effectiveness (×1)");
        Add("Loc_WikidexOffResist", "Poco Eficaz (×½)", "Not Very Effective (×½)");
        Add("Loc_WikidexOffResistExtreme", "Muy Poco Eficaz (×¼)", "Barely Effective (×¼)");
        Add("Loc_WikidexOffImmune", "Sin Efecto (×0)", "No Effect (×0)");
        Add("Loc_WikidexOfflineBadge", "100% Offline • 1025 Pokémon", "100% Offline • 1025 Pokémon");
        Add("Loc_WikidexLoadedCount", "{0} Pokémon encontrados", "{0} Pokémon found");

        // 14. Editor PKHeX (PkHaxView)
        Add("Loc_PkHaxTitle", "Editor de Partidas Guardadas (PKHeX Core)", "Save File Editor (PKHeX Core)");
        Add("Loc_PkHaxSubtitle", "Edita cajas, equipo, entrenadores, IVs, EVs, ataques y objetos", "Edit boxes, party, trainers, IVs, EVs, attacks, and items");
        Add("Loc_BtnOpenSave", "Abrir Partida (.sav, .dsv, main)...", "Open Save (.sav, .dsv, main)...");
        Add("Loc_PkAutoDetect", "⚡ Auto-detectar Partidas (Citra/Ryujinx/Local)", "⚡ Auto-detect Saves (Citra/Ryujinx/Local)");
        Add("Loc_PkLegacyBtnSaveDisk", "💾 Guardar en Disco", "💾 Save to Disk");
        Add("Loc_PkNoSaveLoaded", "Ninguna Partida Cargada", "No Save Loaded");
        Add("Loc_PkSavePrompt", "Arrastra tu archivo 'main' / '.sav' o pulsa en Auto-detectar para comenzar a editar.", "Drag your 'main' / '.sav' file or click Auto-detect to start editing.");
        Add("Loc_PkNoPokemonLoaded", "Selecciona un Pokémon del equipo o de una caja para editar", "Select a Pokemon from party or box to edit");
        Add("Loc_PkLegacyBtnSet", "📥 Fijar Cambios (Set)", "📥 Set Changes");
        Add("Loc_PkLegacyBtnView", "👁️ Cargar en Editor", "👁️ Load in Editor");
        Add("Loc_PkLegacyBtnDelete", "🗑️ Vaciar Ranura", "🗑️ Delete Slot");
        Add("Loc_PkLegacyBtnClone", "📋 Clonar Pokémon", "📋 Clone Pokemon");
        Add("Loc_PkLegalityLegal", "Legal ✔️", "Legal ✔️");
        Add("Loc_PkLegalityWarning", "Ilegal / Advertencia ⚠️", "Illegal / Warning ⚠️");

        // Pestañas del Editor Izquierdo (Legacy)
        Add("Loc_PkLegacyTabMain", "Principal (Main)", "Main");
        Add("Loc_PkLegacyTabMet", "Encuentro (Met)", "Met");
        Add("Loc_PkLegacyTabStats", "Estadísticas (Stats)", "Stats");
        Add("Loc_PkTabAttacks", "Movimientos (Attacks)", "Attacks");
        Add("Loc_PkLegacyTabOtMisc", "EO / Otros (OT/Misc)", "OT/Misc");

        // Tab Main
        Add("Loc_PkSpecies", "Especie:", "Species:");
        Add("Loc_PkNickname", "Mote:", "Nickname:");
        Add("Loc_PkIsNicknamed", "Moteado", "Nicknamed");
        Add("Loc_PkLevel", "Nivel:", "Level:");
        Add("Loc_PkExp", "EXP:", "EXP:");
        Add("Loc_PkNature", "Naturaleza:", "Nature:");
        Add("Loc_PkStatNature", "Efecto Naturaleza:", "Stat Nature:");
        Add("Loc_PkHeldItem", "Objeto:", "Held Item:");
        Add("Loc_PkAbility", "Habilidad:", "Ability:");
        Add("Loc_PkFriendship", "Amistad:", "Friendship:");
        Add("Loc_PkForm", "Forma:", "Form:");
        Add("Loc_PkGender", "Género:", "Gender:");
        Add("Loc_PkGenderMale", "Macho (♂)", "Male (♂)");
        Add("Loc_PkGenderFemale", "Hembra (♀)", "Female (♀)");
        Add("Loc_PkGenderless", "Sin Género (—)", "Genderless (—)");
        Add("Loc_PkShiny", "Variocolor (Shiny ✨)", "Shiny ✨");
        Add("Loc_PkIsEgg", "¿Es Huevo?", "Is Egg");
        Add("Loc_PkPokerus", "Pokérus:", "Pokérus:");

        // Tab Met
        Add("Loc_PkOriginGame", "Juego de Origen:", "Origin Game:");
        Add("Loc_PkMetLocation", "Lugar de Encuentro:", "Met Location:");
        Add("Loc_PkMetLevel", "Nivel de Encuentro:", "Met Level:");
        Add("Loc_PkMetDate", "Fecha de Encuentro:", "Met Date:");
        Add("Loc_PkBall", "Poké Ball:", "Ball:");
        Add("Loc_PkFateful", "Encuentro Fatídico / Fiel", "Fateful Encounter");

        // Tab Stats
        Add("Loc_PkIVs", "Valores Individuales (IVs):", "Individual Values (IVs):");
        Add("Loc_PkEVs", "Puntos de Esfuerzo (EVs):", "Effort Values (EVs):");
        Add("Loc_PkTotalStats", "Estadísticas Finales:", "Total Stats:");
        Add("Loc_PkTotalIVs", "Total IVs:", "Total IVs:");
        Add("Loc_PkTotalEVs", "Total EVs (máx 510):", "Total EVs (max 510):");
        Add("Loc_PkHiddenPower", "Poder Oculto:", "Hidden Power:");

        // Tab Attacks
        Add("Loc_PkMove1", "Movimiento 1:", "Move 1:");
        Add("Loc_PkMove2", "Movimiento 2:", "Move 2:");
        Add("Loc_PkMove3", "Movimiento 3:", "Move 3:");
        Add("Loc_PkMove4", "Movimiento 4:", "Move 4:");
        Add("Loc_PkPP", "PP:", "PP:");
        Add("Loc_PkPPUps", "Más PP (0-3):", "PP Ups (0-3):");
        Add("Loc_PkRelearnMoves", "Movimientos de Recuerdo:", "Relearn Moves:");

        // Tab OT/Misc
        Add("Loc_PkOtName", "Nombre EO:", "OT Name:");
        Add("Loc_PkOtGender", "Género EO:", "OT Gender:");
        Add("Loc_PkTid", "TID (ID Entrenador):", "TID (Trainer ID):");
        Add("Loc_PkSid", "SID (ID Secreto):", "SID (Secret ID):");
        Add("Loc_PkPid", "PID (Personalidad Hex):", "PID (Personality Hex):");
        Add("Loc_PkEncryptionConstant", "Constante de Cifrado:", "Encryption Constant:");

        // Pestañas de Guardado Derecha
        Add("Loc_PkTabParty", "Equipo Pokémon (6)", "Party Pokemon (6)");
        Add("Loc_PkTabBox", "Cajas del PC (30)", "PC Boxes (30)");
        Add("Loc_PkTabTrainer", "Datos de Entrenador", "Trainer Info");
        Add("Loc_PkTabBag", "Bolsa & Objetos", "Bag & Items");
        Add("Loc_PkBoxSelector", "Caja:", "Box:");
        Add("Loc_PkTrainerMoney", "Dinero (₽ / $):", "Money (₽ / $):");
        Add("Loc_PkMaxMoney", "Max Dinero ($9,999,999)", "Max Money ($9,999,999)");
        Add("Loc_PkMaxItems", "Max Todos los Objetos (999x)", "Max All Items (999x)");
        Add("Loc_PkEmptySlot", "(Vacío)", "(Empty)");


        // =====================================================================
        // 14. Editor PKHeX / SAV - Suite Completa
        // =====================================================================
        Add("Loc_PkTitle", "PKHaX Suite (Gen 1-9)", "PKHaX Suite (Gen 1-9)");
        Add("Loc_PkCoreVer", "PKHeX.Core v26.8", "PKHeX.Core v26.8");
        Add("Loc_PkDropHint", "Arrastra cualquier archivo de partida aquí o pulsa 'Abrir Partida...'", "Drop any save file here or click 'Open Save...'");
        Add("Loc_DropSaveTitle", "Arrastra y suelta tu archivo de guardado aquí (.sav, .dsv, main...)", "Drag and drop your save file here (.sav, .dsv, main...)");
        Add("Loc_DropSaveSub", "o haz clic para examinar tu equipo y abrirlo directamente", "or click to browse your computer and open directly");
        Add("Loc_PkBtnOpenSave", "Abrir Partida...", "Open Save...");
        Add("Loc_PkBtnSaveDisk", "Guardar en Disco", "Save to Disk");

        // Subpestañas Verticales Izquierda
        Add("Loc_PkTabMain", "Inicio", "Main");
        Add("Loc_PkTabMet", "Origen y EO", "Origin & OT");
        Add("Loc_PkTabStats", "Estadísticas", "Stats");
        Add("Loc_PkTabMoves", "Movimiento", "Attacks");
        Add("Loc_PkTabCosmetics", "Cosmética", "Cosmetics");
        Add("Loc_PkTabOtMisc", "EO/Varios", "OT/Misc");

        // Pestaña 1: Inicio
        Add("Loc_PkLabelSpecies", "Especie:", "Species:");
        Add("Loc_PkLabelNickname", "Mote:", "Nickname:");
        Add("Loc_PkLabelExp", "EXP:", "EXP:");
        Add("Loc_PkLabelLevel", "Nivel:", "Level:");
        Add("Loc_PkLabelNature", "Naturaleza:", "Nature:");
        Add("Loc_PkLabelForm", "Forma:", "Form:");
        Add("Loc_PkLabelHeldItem", "Objeto:", "Held Item:");
        Add("Loc_PkLabelAbility", "Habilidad:", "Ability:");
        Add("Loc_PkLabelLanguage", "Idioma:", "Language:");
        Add("Loc_PkCheckEgg", "Huevo", "Egg");
        Add("Loc_PkCheckInfected", "Infectado", "Infected");
        Add("Loc_PkCheckCured", "Curado", "Cured");
        Add("Loc_PkBtnSet", "📥 Fijar (Set)", "📥 Set");
        Add("Loc_PkBtnCopy", "📄 Copiar", "📄 Copy");
        Add("Loc_PkBtnCopyTip", "Copia el Pokémon del editor (con los cambios que tenga) para pegarlo en otro hueco", "Copy the Pokémon in the editor (with its edits) to paste it in another slot");
        Add("Loc_PkBtnPaste", "📋 Pegar", "📋 Paste");
        Add("Loc_PkBtnPasteTip", "Pega el Pokémon copiado en el hueco seleccionado de la caja o del equipo", "Paste the copied Pokémon into the selected box or party slot");
        Add("Loc_PkBtnDelete", "🗑️ Borrar", "🗑️ Delete");
        Add("Loc_PkBtnGenerate", "Generar", "Generate");

        // Pestaña 3: Estadísticas
        Add("Loc_PkStatHeaderStat", "Stat", "Stat");
        Add("Loc_PkStatHeaderBase", "Base", "Base");
        Add("Loc_PkStatHeaderIV", "IV (31)", "IV (31)");
        Add("Loc_PkStatHeaderEV", "EV (252)", "EV (252)");
        Add("Loc_PkStatHeaderTotal", "Total", "Total");
        Add("Loc_PkStatHp", "PS", "HP");
        Add("Loc_PkStatAtk", "Ataque", "Attack");
        Add("Loc_PkStatDef", "Defensa", "Defense");
        Add("Loc_PkStatSpA", "At. Esp.", "Sp. Atk");
        Add("Loc_PkStatSpD", "Def. Esp.", "Sp. Def");
        Add("Loc_PkStatSpe", "Veloc.", "Speed");
        Add("Loc_PkTotalEvsPrefix", "EVs Totales:", "Total EVs:");
        Add("Loc_PkBtnMaxIvs", "Max IVs", "Max IVs");
        Add("Loc_PkBtnClearEvs", "Limpiar EVs", "Clear EVs");

        // Pestaña 4: Movimiento
        Add("Loc_PkMovesTitle", "Movimientos Conocidos", "Current Moves");
        Add("Loc_PkRelearnTitle", "Movimientos de Recuerdo", "Relearn Moves");

        // Pestaña 5: Cosmética
        Add("Loc_PkCosmeticsTitle", "Datos Cosméticos y Afecto", "Cosmetics & Affection");
        Add("Loc_PkGender", "Género:", "Gender:");
        Add("Loc_PkFriendship", "Amistad:", "Friendship:");
        Add("Loc_PkAffection", "Afecto:", "Affection:");
        Add("Loc_PkEnjoyment", "Disfrute:", "Enjoyment:");
        Add("Loc_PkRibbons", "Cintas:", "Ribbons:");

        // Pestaña 6: EO/Varios
        Add("Loc_PkOtTitle", "Datos del Entrenador Original (EO)", "Original Trainer (OT) Info");
        Add("Loc_PkMoney", "Dinero:", "Money:");
        Add("Loc_PkRegion", "Región:", "Region:");
        Add("Loc_PkConsole", "Consola 3DS:", "3DS Console:");

        // Pestañas Derecha
        Add("Loc_PkSubtabBox", "Caja", "Box");
        Add("Loc_PkSubtabParty", "Equipo", "Party");
        Add("Loc_PkSubtabInventory", "Inventario", "Inventory");
        Add("Loc_PkInventoryNoSave", "Abre una partida para editar su inventario.", "Open a save file to edit its inventory.");
        Add("Loc_PkDragHint", "Arrastra un Pokémon para moverlo", "Drag a Pokémon to move it");
        Add("Loc_PkBtnExportTeam", "Exportar equipo", "Export team");
        Add("Loc_PkBtnExportTeamTip", "Copia el equipo al portapapeles en formato Pokémon Showdown", "Copy the party to the clipboard in Pokémon Showdown format");
        Add("Loc_PkBtnRandomNature", "Aleatoria", "Random");
        Add("Loc_PkBtnRandomNatureTip", "Pone una naturaleza aleatoria", "Set a random nature");
        Add("Loc_PkBtnClearMoves", "Limpiar", "Clear");
        Add("Loc_PkBtnClearMovesTip", "Vacía los 4 movimientos y los movimientos reaprendidos", "Clear the 4 moves and the relearn moves");

        // Acciones Ranura Caja
        Add("Loc_PkSlotPrefix", "Ranura:", "Slot:");
        Add("Loc_PkBtnExportPkm", "Exportar .pkm", "Export .pkm");
        Add("Loc_PkBtnImportPkm", "Importar .pkm", "Import .pkm");

        // Pestaña Equipo
        Add("Loc_PkPartyTitle", "Equipo Activo (6 Ranuras)", "Active Party (6 Slots)");
        Add("Loc_PkPartySub", "Pokémon que viajan con el entrenador en su partida.", "Pokémon traveling in the active party.");


        // Editor de Inventario Dialog
        Add("Loc_InvTabItems", "Objetos", "Items");
        Add("Loc_InvTabKey", "Clave", "Key");
        Add("Loc_InvTabTm", "MT/MO", "TM/HM");
        Add("Loc_InvTabMedicine", "Medicinas", "Medicine");
        Add("Loc_InvTabBerries", "Bayas", "Berries");
        Add("Loc_InvColItem", "Objeto", "Item");
        Add("Loc_InvColCount", "Cantidad", "Count");
        Add("Loc_InvBtnSort", "Ordenar", "Sort");
        Add("Loc_InvBtnMaxAll", "Todos máx.", "Max All");
        Add("Loc_InvLabelCount", "Cuenta:", "Count:");
        Add("Loc_InvBtnSave", "Aplicar cambios", "Apply changes");
        Add("Loc_InvBtnDiscard", "Descartar cambios", "Discard changes");
        Add("Loc_InvBtnAddItem", "➕ Añadir Objeto", "➕ Add Item");
        Add("Loc_InvBtnRemoveItem", "🗑️ Quitar", "🗑️ Remove");
        Add("Loc_InvAddTitle", "Añadir Objeto al Inventario", "Add Item to Inventory");
        Add("Loc_InvSearchPlaceholder", "Buscar por nombre o #ID (ej. Caramelo, Master)...", "Search by name or #ID (e.g. Candy, Master)...");
        Add("Loc_InvQuantity", "Cantidad:", "Quantity:");
        Add("Loc_InvBtnAdd", "Añadir", "Add");
        Add("Loc_InvClose", "Cerrar", "Close");
        Add("Loc_InvFilterCurrent", "Filtrar en bolsa...", "Filter in pouch...");
        Add("Loc_InvSlotsCount", "{0} / {1} ranuras ocupadas", "{0} / {1} slots used");
        Add("Loc_InvPouchFull", "La bolsa está llena ({0} ranuras). No se pueden añadir más objetos distintos.", "The pouch is full ({0} slots). Cannot add more distinct items.");
        Add("Loc_InvAlreadyInPouch", "El objeto ya está en la bolsa. Se ha actualizado la cantidad a {0}.", "Item already in pouch. Quantity updated to {0}.");

        // 15. Registro del Sistema (LogsView)
        Add("Loc_LogsTitle", "Registro de Eventos y Diagnóstico", "Event Logs & Diagnostics");
        Add("Loc_LogsFilterAll", "Todos", "All");
        Add("Loc_LogsFilterInfo", "Información", "Info");
        Add("Loc_LogsFilterWarn", "Avisos", "Warnings");
        Add("Loc_LogsFilterError", "Errores", "Errors");
        Add("Loc_BtnClearLogs", "Limpiar", "Clear");
        Add("Loc_BtnCopyLogs", "Copiar Logs", "Copy Logs");

        // =====================================================================
        // 16. Randomizer ToolTips (Descripciones Emergentes)
        // =====================================================================
        Add("Loc_PresetComboTip", "Selecciona un perfil de configuración predeterminado o personalizado para cargar sus opciones.", "Select a default or custom preset profile to load its options.");
        Add("Loc_BtnSaveNewPresetTip", "Crea un nuevo preset personalizado a partir de los ajustes actuales de la pantalla.", "Create a new custom preset from the current screen settings.");
        Add("Loc_BtnUpdatePresetTip", "Sobrescribe el preset seleccionado con las opciones configuradas actualmente.", "Overwrite the selected preset with the currently configured options.");
        Add("Loc_BtnDeletePresetTip", "Elimina de forma permanente el preset personalizado seleccionado.", "Permanently delete the selected custom preset.");
        Add("Loc_SeedInputTip", "Semilla numérica que determina la aleatorización; usar el mismo número genera la misma partida.", "Numeric seed determining randomization; using the same number generates identical results.");
        Add("Loc_BtnRandomSeedTip", "Genera una semilla numérica aleatoria para una partida única e irrepetible.", "Generate a random numeric seed for a unique and fresh playthrough.");
        Add("Loc_BaseStatsUnchangedDesc", "Conserva las estadísticas base oficiales de cada Pokémon sin ninguna alteración.", "Keeps each Pokémon's official base stats without any alteration.");
        Add("Loc_BaseStatsShuffleDesc", "Baraja las 6 estadísticas entre sí (ej. Ataque a Velocidad), manteniendo la misma suma total (BST).", "Shuffles the 6 base stats among each other, maintaining the exact same base stat total (BST).");
        Add("Loc_BaseStatsRandomDesc", "Genera estadísticas totalmente aleatorias para cada especie, preservando su BST original.", "Generates completely random base stats for each species while preserving its original BST.");
        Add("Loc_BaseStatsFollowEvolutionsDesc", "Si una pre-evolución tiene un stat dominante, sus evoluciones heredarán la misma proporción.", "If a pre-evolution has a dominant stat, its evolutions will inherit the same proportion.");
        Add("Loc_BaseStatsFollowMegasDesc", "Las megaevoluciones distribuirán su aumento de +100 puntos en consonancia con la forma base.", "Mega evolutions will distribute their +100 point boost consistently with the base form.");
        Add("Loc_AssignEvoStatsRandomlyDesc", "Las ganancias de estadísticas al evolucionar se asignan al azar en lugar de incrementos fijos.", "Stat gains upon evolution are assigned randomly instead of standard fixed increments.");
        Add("Loc_UpdateBaseStatsDesc", "Actualiza las estadísticas base de Pokémon antiguos a las mejoras oficiales de entregas posteriores.", "Updates older Pokémon base stats to official buffs from later generations.");
        Add("Loc_UpdateBaseStatsGenDesc", "Generación límite hasta la cual se importarán las mejoras de estadísticas base oficiales.", "Target generation limit up to which official base stat buffs will be imported.");
        Add("Loc_StandardizeExpCurvesDesc", "Estandariza la curva de nivel de los Pokémon para que suban de nivel a un ritmo uniforme.", "Standardizes Pokémon leveling curves so they gain levels at a uniform pace.");
        Add("Loc_ExpCurveDesc", "Curva de experiencia base aplicada a los Pokémon (ej. Medio Rápido para ritmo equilibrado).", "Base experience curve applied to Pokémon (e.g. Medium Fast for balanced pacing).");
        Add("Loc_ExpLegendariesSlowDesc", "Asigna curva de experiencia Lenta exclusivamente a los Pokémon legendarios.", "Assigns the Slow experience curve strictly to legendary Pokémon.");
        Add("Loc_ExpStrongLegendariesSlowDesc", "Asigna curva Lenta solo a legendarios mayores con BST superior a 600.", "Assigns the Slow curve only to major legendaries with BST over 600.");
        Add("Loc_ExpAllPokemonDesc", "Aplica la curva de experiencia seleccionada a todos y cada uno de los Pokémon del juego.", "Applies the selected experience curve to every single Pokémon in the game.");
        Add("Loc_TypesUnchangedDesc", "Conserva los tipos elementales oficiales de cada especie.", "Keeps official elemental types for each species.");
        Add("Loc_TypesFollowEvolutionsDesc", "Aleatoriza los tipos garantizando que las líneas evolutivas compartan al menos un tipo común.", "Randomizes types while ensuring evolutionary lines share at least one common type.");
        Add("Loc_TypesCompletelyRandomDesc", "Asigna tipos elementales completamente al azar a cada especie sin restricciones.", "Assigns elemental types completely at random to every species without restriction.");
        Add("Loc_TypesFollowMegasDesc", "Las megaevoluciones adaptan sus tipos elementales según la nueva combinación de la forma base.", "Mega evolutions adapt their elemental types based on the base form's new typing.");
        Add("Loc_DualTypeOnlyDesc", "Obliga a que todos los Pokémon tengan siempre dos tipos elementales (ninguno será tipo puro).", "Forces all Pokémon to always have two elemental types (no pure types).");
        Add("Loc_AbilitiesUnchangedDesc", "Mantiene las habilidades pasivas oficiales de cada Pokémon.", "Keeps official passive abilities for each Pokémon.");
        Add("Loc_AbilitiesRandomizeDesc", "Aleatoriza las habilidades primarias, secundarias y ocultas de todos los Pokémon.", "Randomizes primary, secondary, and hidden abilities of all Pokémon.");
        Add("Loc_AllowWonderGuardDesc", "Permite que la habilidad Superguarda pueda aparecer aleatoriamente en cualquier especie.", "Allows the Wonder Guard ability to appear randomly on any species.");
        Add("Loc_AbilitiesFollowEvolutionsDesc", "Asegura que un Pokémon mantenga su habilidad al evolucionar si su evolución tiene ranura compatible.", "Ensures a Pokémon keeps its ability upon evolving if its evolution has a compatible slot.");
        Add("Loc_BanTrappingAbilitiesDesc", "Prohíbe habilidades que impiden huir o cambiar (Sombra Trampa, Trampa Arena, Imán).", "Bans abilities that prevent fleeing or switching (Shadow Tag, Arena Trap, Magnet Pull).");
        Add("Loc_WeighDuplicateAbilitiesDesc", "Evita que especies con dos ranuras reciban exactamente la misma habilidad duplicada.", "Prevents species with two ability slots from receiving duplicate identical abilities.");
        Add("Loc_AbilitiesFollowMegasDesc", "Las megaevoluciones reciben habilidades lógicas acordes a su forma estándar.", "Mega evolutions receive abilities consistent with their standard form.");
        Add("Loc_BanNegativeAbilitiesDesc", "Bloquea habilidades autodestructivas o perjudiciales como Ausente, Inicio Lento o Flaqueza.", "Bans detrimental abilities like Truant, Slow Start, or Defeatist.");
        Add("Loc_EnsureTwoAbilitiesDesc", "Garantiza que toda especie posea al menos dos opciones de habilidad distintas.", "Guarantees that every species possesses at least two distinct ability options.");
        Add("Loc_BanBadAbilitiesDesc", "Abre el menú para prohibir manualmente cualquier habilidad no deseada del juego.", "Opens the menu to manually ban any unwanted abilities from the game.");
        Add("Loc_EvosUnchangedDesc", "Conserva los métodos y especies de evolución oficiales del juego.", "Keeps official evolution methods and species unchanged.");
        Add("Loc_EvosRandomDesc", "Aleatoriza a qué especie evoluciona cada Pokémon (ej. Charmander a Gyarados).", "Randomizes which species each Pokémon evolves into (e.g. Charmander into Gyarados).");
        Add("Loc_EvosRandomEveryLevelDesc", "El Pokémon intenta evolucionar a una especie aleatoria cada vez que sube un nivel.", "The Pokémon attempts to evolve into a random species every time it levels up.");
        Add("Loc_EvosSimilarStrengthDesc", "Restringe las evoluciones a especies con una suma de estadísticas (BST) similar.", "Restricts evolutions to species with a similar base stat total (BST).");
        Add("Loc_EvosSameTypingDesc", "Obliga a que la evolución conserve al menos uno de los tipos de su pre-evolución.", "Forces the evolution to retain at least one type from its pre-evolution.");
        Add("Loc_EvosMaxThreeStagesDesc", "Impide que una línea evolutiva supere un máximo de tres etapas consecutivas.", "Prevents evolution lines from exceeding a maximum of three consecutive stages.");
        Add("Loc_EvosForceChangeDesc", "Garantiza que la especie resultante de evolucionar sea distinta a la anterior.", "Guarantees the resulting evolution is a different species from the pre-evolution.");
        Add("Loc_EvosAllowAltFormesDesc", "Permite que las evoluciones puedan resultar en formas regionales (Alola, Galar, etc.).", "Allows evolutions to result in regional or alternate forms (Alola, Galar, etc.).");
        Add("Loc_ChangeImpossibleEvosDesc", "Las evoluciones por intercambio y las que piden una condición rara (conocer un movimiento, llevar otro Pokémon, un objeto equipado, un lugar concreto, belleza...) pasan a evolucionar por nivel. Si eso taparía otra rama (Eevee, Slowpoke...), se usa una piedra libre.", "Trade evolutions and those needing a rare condition (knowing a move, another Pokémon in the party, a held item, a specific place, beauty...) evolve by level instead. If that would block another branch (Eevee, Slowpoke...), a free stone is used.");
        Add("Loc_MakeEvosEasierDesc", "Reduce los niveles de evolución a 40 como máximo, y las evoluciones por amistad también funcionan por nivel según la fuerza del Pokémon (Budew ~15, Lucario ~38).", "Caps evolution levels at 40, and friendship evolutions also work by level depending on the Pokémon's strength (Budew ~15, Lucario ~38).");
        Add("Loc_RemoveTimeBasedEvosDesc", "Permite que evoluciones diurnas/nocturnas (Espeon/Umbreon) evolucionen con Piedra Solar/Lunar.", "Allows daytime/nighttime evolutions (Espeon/Umbreon) to evolve using Sun/Moon Stones.");
        Add("Loc_StartersUnchangedDesc", "Mantiene los 3 Pokémon iniciales originales de la historia.", "Keeps the story's original 3 starter Pokémon.");
        Add("Loc_StartersCustomDesc", "Permite elegir manualmente con los selectores qué tres Pokémon te ofrecerá el profesor.", "Allows manually choosing which three Pokémon the professor offers using dropdowns.");
        Add("Loc_Starter1ComboDesc", "Elige la especie específica que ocupará el primer inicial.", "Choose the specific species for the first starter.");
        Add("Loc_Starter2ComboDesc", "Elige la especie específica que ocupará el segundo inicial.", "Choose the specific species for the second starter.");
        Add("Loc_Starter3ComboDesc", "Elige la especie específica que ocupará el tercer inicial.", "Choose the specific species for the third starter.");
        Add("Loc_StartersCompletelyRandomDesc", "Selecciona 3 iniciales totalmente al azar de entre toda la Pokédex.", "Picks 3 starters completely at random from the entire Pokédex.");
        Add("Loc_StartersTwoEvosDesc", "Restringe los iniciales a especies básicas que tengan 2 fases evolutivas (estilo inicial tradicional).", "Restricts starters to basic species with 2 evolution stages (traditional starter style).");
        Add("Loc_StartersHeldItemsDesc", "Equipa a los Pokémon iniciales con un objeto útil desde el inicio de la aventura.", "Equips starter Pokémon with a useful held item from the start of your journey.");
        Add("Loc_BanBadStarterItemsDesc", "Impide que los iniciales reciban objetos inútiles como Cartas o basura.", "Prevents starters from receiving useless items like Mail or trash.");
        Add("Loc_StarterAllowAltFormesDesc", "Permite que los Pokémon iniciales puedan ser formas regionales o alternativas.", "Allows starter Pokémon to be regional or alternate forms.");
        Add("Loc_StaticUnchangedDesc", "Mantiene los Pokémon estáticos (legendarios, Snorlax, fósiles, etc.) en sus especies originales.", "Keeps static Pokémon (legendaries, Snorlax, fossils, etc.) in their original species.");
        Add("Loc_StaticLegendaryMatchingDesc", "Reemplaza legendarios por otros legendarios, y estáticos comunes por otros comunes.", "Replaces legendaries with other legendaries, and regular statics with regular species.");
        Add("Loc_StaticCompletelyRandomDesc", "Aleatoriza todos los Pokémon estáticos por cualquier especie al azar.", "Randomizes all static encounters to any species completely at random.");
        Add("Loc_StaticSimilarStrengthDesc", "Reemplaza cada Pokémon estático por otro con estadísticas base (BST) semejantes.", "Replaces each static encounter with another of similar base stat total (BST).");
        Add("Loc_StaticLimit600Desc", "Impide que los encuentros normales reciban Pokémon legendarios mayores con más de 600 BST.", "Prevents regular encounters from becoming major legendaries with over 600 BST.");
        Add("Loc_LimitMainGameLegendariesDesc", "Reserva los legendarios más poderosos para encuentros del postgame o eventos clave.", "Reserves the most powerful legendaries for postgame or key events.");
        Add("Loc_StaticAllowAltFormesDesc", "Permite que los encuentros estáticos incluyan formas regionales o alternativas.", "Allows static encounters to include regional or alternate forms.");
        Add("Loc_SwapStaticMegasDesc", "Permite que aparezcan especies con megaevolución en combates estáticos especiales.", "Allows species with mega evolutions to appear in special static battles.");
        Add("Loc_CorrectStaticMusicDesc", "Corrige la música de batalla para que suene el tema oficial del nuevo Pokémon aparecido.", "Adjusts battle music so the official theme of the newly assigned Pokémon plays.");
        Add("Loc_StaticLevelModifiedDesc", "Aplica un modificador porcentual al nivel de todos los Pokémon estáticos.", "Applies a percentage level modifier to all static Pokémon.");
        Add("Loc_StaticLevelModifierDesc", "Porcentaje de aumento o reducción de nivel para encuentros estáticos.", "Percentage level increase or reduction for static encounters.");
        Add("Loc_TradesUnchangedDesc", "Conserva los intercambios originales con NPCs del juego.", "Keeps original NPC in-game trades unchanged.");
        Add("Loc_TradesGivenOnlyDesc", "Aleatoriza solo el Pokémon que te da el NPC, pidiéndote el Pokémon original.", "Randomizes only the Pokémon given by the NPC, requesting the original species.");
        Add("Loc_TradesGivenAndReqDesc", "Aleatoriza tanto el Pokémon que te pide el NPC como el que recibes a cambio.", "Randomizes both the Pokémon requested by the NPC and the one received.");
        Add("Loc_TradesAnyDesc", "Como el Intercambio prodigioso: le das al NPC el Pokémon que quieras de tu equipo y te da uno al azar. Ya no hace falta tener el Pokémon que pide.", "Like Wonder Trade: give the NPC any Pokémon from your party and get a random one back. You no longer need the Pokémon it asks for.");
        Add("Loc_TradesNicknamesDesc", "Genera motes divertidos y personalizados para los Pokémon recibidos por intercambio.", "Generates fun and custom nicknames for Pokémon received via trade.");
        Add("Loc_TradesOTsDesc", "Aleatoriza el nombre de Entrenador Original (EO) del NPC que te transfiere el Pokémon.", "Randomizes the Original Trainer (OT) name of the trading NPC.");
        Add("Loc_TradesIVsDesc", "Otorga genes (IVs) elevados o perfectos a los Pokémon obtenidos por intercambio.", "Grants high or perfect individual values (IVs) to traded Pokémon.");
        Add("Loc_TradesItemsDesc", "Aleatoriza el objeto equipado que porta el Pokémon intercambiado.", "Randomizes the held item carried by the traded Pokémon.");
        Add("Loc_RandomizeMovePowersDesc", "Aleatoriza el valor de potencia de ataque de todos los movimientos de combate.", "Randomizes the power value of all battle moves.");
        Add("Loc_RandomizeMoveAccuraciesDesc", "Aleatoriza la precisión porcentual de todos los movimientos.", "Randomizes the accuracy percentage of all moves.");
        Add("Loc_RandomizeMovePPsDesc", "Aleatoriza los Puntos de Poder (PP) disponibles para cada ataque.", "Randomizes the Power Points (PP) available for each move.");
        Add("Loc_RandomizeMoveTypesDesc", "Aleatoriza el tipo elemental asignado a cada movimiento (ej. Surf de tipo Fuego).", "Randomizes the elemental type of each move (e.g. Surf becomes Fire type).");
        Add("Loc_RandomizeMoveCategoryDesc", "Aleatoriza si un ataque es de categoría Física o Especial independientemente de su tipo.", "Randomizes whether a move is Physical or Special regardless of its type.");
        Add("Loc_UpdateMovesDesc", "Actualiza potencia, precisión, PP, prioridad y efectos secundarios de los movimientos a los de generaciones recientes (Cháchara confunde siempre, Colmillo Veneno 50%, Disparo Demora -2, Giro Rápido sube Velocidad...).", "Updates move power, accuracy, PP, priority and secondary effects to recent generation values (Chatter always confuses, Poison Fang 50%, String Shot -2, Rapid Spin raises Speed...).");
        Add("Loc_UpdateMovesGenDesc", "Generación oficial de referencia para actualizar los datos de los movimientos.", "Official reference generation for updating move data.");
        Add("Loc_MovesetsUnchangedDesc", "Mantiene los movimientos que cada Pokémon aprende por nivel de forma oficial.", "Keeps official level-up learnsets for each Pokémon.");
        Add("Loc_MovesetsPreferSTABDesc", "Aleatoriza los movimientos favoreciendo fuertemente los ataques de su mismo tipo (STAB).", "Randomizes movesets strongly favoring attacks of the Pokémon's own type (STAB).");
        Add("Loc_MovesetsCompletelyRandomDesc", "Asigna movimientos completamente al azar a cada nivel sin filtros ni restricciones.", "Assigns completely random moves at each level without filters or restrictions.");
        Add("Loc_MovesetsMetronomeOnlyDesc", "Modo Caos: Todos los Pokémon aprenden únicamente el movimiento Metrónomo a todos los niveles.", "Chaos Mode: Every Pokémon strictly learns Metronome at all levels.");
        Add("Loc_StartWithGuaranteedMovesDesc", "Garantiza que todo Pokémon tenga ataques asignados a nivel 1 para no iniciar desarmado.", "Guarantees every Pokémon has attacks at level 1 so they don't start unarmed.");
        Add("Loc_GuaranteedMovesDesc", "Cantidad de movimientos dañinos directos garantizados al nivel 1 (1 a 4).", "Number of guaranteed direct damage moves at level 1 (1 to 4).");
        Add("Loc_ReorderDamagingMovesDesc", "Reordena los movimientos dañinos al inicio para que la IA enemiga ataque de inmediato.", "Reorders damaging moves to the front so enemy AI attacks immediately.");
        Add("Loc_BlockBrokenMovesetMovesDesc", "Bloquea ataques de muerte súbita (Fisura, Guillotina) o movimientos rotos como Tambor a nivel 1.", "Blocks one-hit KO attacks (Fissure, Guillotine) or broken moves like Belly Drum at level 1.");
        Add("Loc_MovesetsForceGoodDamagingDesc", "Garantiza que un porcentaje mínimo de los movimientos aprendidos por nivel inflija buen daño directo.", "Ensures a minimum percentage of level-up moves deal good direct damage.");
        Add("Loc_MovesetsGoodDamagingDesc", "Porcentaje mínimo de movimientos con daño directo de calidad en el learnset.", "Minimum percentage of quality damaging moves in learnsets.");
        Add("Loc_EvolutionMovesForAllDesc", "Permite que todos los Pokémon aprendan movimientos especiales exclusivos de evolución.", "Allows all Pokémon to learn special evolution-exclusive moves.");
        Add("Loc_TrainerModeDesc", "Modo de aleatorización de equipos rivales: Sin cambios, Aleatorio, Fuerza similar o Temático.", "Trainer team randomization mode: Unchanged, Random, Similar strength, or Themed.");
        Add("Loc_DoubleBattleModeDesc", "Transforma todos los combates de entrenadores del juego en Combates Dobles (2 vs 2).", "Transforms all trainer battles in the game into Double Battles (2 vs 2).");
        Add("Loc_BetterTrainerMovesetsDesc", "Proporciona a los entrenadores repertorios de ataques competitivos adaptados a su nivel.", "Provides trainers with competitive, level-tailored movesets.");
        Add("Loc_AddBossPkDesc", "Añade Pokémon extra a los equipos de líderes de gimnasio, Alto Mando y campeones.", "Adds extra Pokémon to gym leaders, Elite Four, and champions.");
        Add("Loc_CmbAddBossPkDesc", "Número de Pokémon adicionales para líderes y campeones (1 a 5).", "Number of additional Pokémon for leaders and champions (1 to 5).");
        Add("Loc_AddImportantPkDesc", "Añade Pokémon extra a rivales y entrenadores importantes de la trama.", "Adds extra Pokémon to rivals and important story trainers.");
        Add("Loc_CmbAddImportantPkDesc", "Número de Pokémon adicionales para rivales y entrenadores clave (1 a 5).", "Number of additional Pokémon for rivals and key trainers (1 to 5).");
        Add("Loc_AddRegularPkDesc", "Añade Pokémon extra a todos los entrenadores comunes de rutas y mazmorras.", "Adds extra Pokémon to regular route and dungeon trainers.");
        Add("Loc_CmbAddRegularPkDesc", "Número de Pokémon adicionales para entrenadores comunes (1 a 5).", "Number of additional Pokémon for regular trainers (1 to 5).");
        Add("Loc_HeldBossDesc", "Equipa objetos competitivos (bayas, vidasferas, restos) a los Pokémon de jefes y líderes.", "Equips competitive items (berries, life orbs, leftovers) on boss and gym leader Pokémon.");
        Add("Loc_HeldImportantDesc", "Equipa objetos útiles en combate a los Pokémon de rivales y entrenadores clave.", "Equips useful battle items on rivals and key trainer Pokémon.");
        Add("Loc_HeldRegularDesc", "Equipa objetos a los Pokémon de los entrenadores comunes de rutas.", "Equips items on regular route trainers' Pokémon.");
        Add("Loc_HeldConsumableOnlyDesc", "Restringe los objetos equipados a consumibles (bayas, hierbas) que desaparecen tras el uso.", "Restricts held items to consumables (berries, herbs) that are consumed in battle.");
        Add("Loc_SensibleItemsOnlyDesc", "Evita objetos absurdos (ej. Toxisfera sin Agallas, o Cinta Elección sin ataques físicos).", "Prevents nonsensical items (e.g. Toxic Orb without Guts, or Choice Band without physical moves).");
        Add("Loc_HeldHighestLevelOnlyDesc", "Solo equipa un objeto al Pokémon de mayor nivel (el as del equipo de cada entrenador).", "Only equips a held item on the highest-level Pokémon (each trainer's ace Pokémon).");
        Add("Loc_RivalCarriesStarterDesc", "Tu rival mantendrá y evolucionará su Pokémon inicial asignado durante toda la aventura.", "Your rival will keep and evolve their assigned starter throughout the journey.");
        Add("Loc_TrainersSimilarStrengthDesc", "Reemplaza los Pokémon de los entrenadores por especies con BST similar a la original.", "Replaces trainers' Pokémon with species of similar base stat total (BST).");
        Add("Loc_WeightTypesByPokemonDesc", "Pondera los tipos elementales de los equipos según la abundancia real de especies.", "Weights team elemental types based on real species availability.");
        Add("Loc_TrainersBlockLegendariesDesc", "Impide que los entrenadores comunes puedan utilizar Pokémon legendarios en sus equipos.", "Prevents regular trainers from using legendary Pokémon on their teams.");
        Add("Loc_TrainersBlockEarlyWonderGuardDesc", "Bloquea la habilidad Superguarda en entrenadores antes del nivel 35 para evitar bloqueos insuperables.", "Blocks Wonder Guard on trainers before level 35 to prevent unbeatable early walls.");
        Add("Loc_TrainerAllowAltFormesDesc", "Permite que los entrenadores utilicen formas regionales (Alola, Galar) y alternativas.", "Allows trainers to use regional (Alola, Galar) and alternate forms.");
        Add("Loc_SwapTrainerMegasDesc", "Permite que entrenadores con megaevoluciones reciban otras especies capaces de megaevolucionar.", "Allows trainers with mega evolutions to receive other mega-capable species.");
        Add("Loc_TrainerRandomShinyDesc", "Otorga una pequeña probabilidad de que cualquier Pokémon de un entrenador sea variocolor (Shiny).", "Gives a small chance for any trainer Pokémon to be shiny.");
        Add("Loc_RandomizeTrainerNamesDesc", "Aleatoriza los nombres propios de los entrenadores.", "Randomizes trainer proper names.");
        Add("Loc_RandomizeTrainerClassNamesDesc", "Aleatoriza las clases de los entrenadores (ej. Pescador, Médium, Karateka).", "Randomizes trainer class titles (e.g. Fisherman, Psychic, Black Belt).");
        Add("Loc_TrainersForceFullyEvolvedDesc", "Fuerza a que todos los Pokémon de entrenadores sean evoluciones finales a partir del nivel indicado.", "Forces all trainer Pokémon to be fully evolved past the specified level.");
        Add("Loc_ForceFullyEvolvedDesc", "Nivel umbral a partir del cual todos los Pokémon de entrenadores deben estar totalmente evolucionados.", "Level threshold past which all trainer Pokémon must be fully evolved.");
        Add("Loc_TrainersLevelModifiedDesc", "Aplica un incremento o reducción porcentual al nivel de todos los Pokémon de entrenadores.", "Applies a percentage level increase or decrease to all trainer Pokémon.");
        Add("Loc_TrainerLevelModifierDesc", "Porcentaje de modificación de nivel para combates contra entrenadores.", "Level modifier percentage for trainer battles.");
        Add("Loc_PokemonLeagueUniqueDesc", "Garantiza que los miembros del Alto Mando no repitan especies entre sí.", "Guarantees that Elite Four members do not share identical species.");
        Add("Loc_E4UniqueNumberDesc", "Número de especies únicas garantizadas por miembro del Alto Mando (1 a 6).", "Number of guaranteed unique species per Elite Four member (1 to 6).");
        Add("Loc_TotemUnchangedDesc", "Conserva los Pokémon Dominantes originales de las Pruebas de Alola (Gen 7).", "Keeps official Totem Pokémon in Alola Trials (Gen 7).");
        Add("Loc_TotemRandomDesc", "Aleatoriza los Pokémon Dominantes de las Pruebas de Alola.", "Randomizes Totem Pokémon in Alola Trials.");
        Add("Loc_TotemSimilarStrengthDesc", "Reemplaza cada Pokémon Dominante por una especie de fuerza semejante.", "Replaces each Totem Pokémon with a species of similar strength.");
        Add("Loc_AllyUnchangedDesc", "Conserva los Pokémon aliados convocados por el Dominante.", "Keeps official ally Pokémon called by the Totem.");
        Add("Loc_AllyRandomDesc", "Aleatoriza los Pokémon aliados que acuden a la llamada de auxilio del Dominante.", "Randomizes ally Pokémon called by the Totem.");
        Add("Loc_AllySimilarStrengthDesc", "Los aliados convocados tendrán estadísticas equivalentes a los originales.", "Called allies will have stats comparable to the original species.");
        Add("Loc_AuraUnchangedDesc", "Conserva el aura de aumento de estadísticas original de cada combate de Dominante.", "Keeps the original stat-boost aura for each Totem battle.");
        Add("Loc_AuraRandomDesc", "Aleatoriza qué estadística incrementa el aura del Dominante al iniciar el combate.", "Randomizes which stat the Totem's aura boosts at the start of battle.");
        Add("Loc_AuraSameStrengthDesc", "Asigna auras aleatorias que otorgan la misma cantidad de niveles de aumento que la original.", "Assigns random auras that grant the same tier of stat boosts as the original.");
        Add("Loc_RandomizeTotemHeldItemsDesc", "Aleatoriza los objetos que llevan equipados los Pokémon Dominantes.", "Randomizes items held by Totem Pokémon.");
        Add("Loc_TotemAllowAltFormesDesc", "Permite que los Dominantes y aliados sean formas regionales o alternativas.", "Allows Totems and allies to be regional or alternate forms.");
        Add("Loc_TotemLevelsModifiedDesc", "Aplica un modificador porcentual al nivel de los combates de Dominantes.", "Applies a percentage level modifier to Totem battles.");
        Add("Loc_TotemLevelModifierDesc", "Porcentaje de modificación de nivel para combates de Dominantes.", "Level modifier percentage for Totem battles.");
        Add("Loc_WildUnchangedDesc", "Conserva los encuentros salvajes oficiales de cada zona de hierba, agua y pesca.", "Keeps official wild encounters for each grass, water, and fishing zone.");
        Add("Loc_WildRandomDesc", "Aleatoriza libremente cada ranura de Pokémon salvaje en todas las rutas y cuevas.", "Freely randomizes every wild Pokémon slot across all routes and caves.");
        Add("Loc_WildAreaMappingDesc", "Mapeo 1 a 1 por área: cada especie original de una zona se sustituye por otra única en esa misma ruta.", "Area 1-to-1 mapping: each original species in an area becomes a unique substitute in that area.");
        Add("Loc_WildGlobalMappingDesc", "Mapeo 1 a 1 global: una especie original (ej. Zubat) se convierte en la misma nueva especie en todo el mapa.", "Global 1-to-1 mapping: an original species (e.g. Zubat) becomes the same new species game-wide.");
        Add("Loc_WildRestrNoneDesc", "Sin restricciones adicionales de fuerza o tipo en Pokémon salvajes.", "No extra strength or type restrictions on wild encounters.");
        Add("Loc_WildRestrSimilarStrengthDesc", "Reemplaza cada Pokémon salvaje por otro con estadísticas base (BST) semejantes.", "Replaces each wild Pokémon with another of similar base stats (BST).");
        Add("Loc_WildRestrCatchEmAllDesc", "Distribuye los encuentros para que sea posible capturar a todos los Pokémon existentes en la partida.", "Distributes encounters so it is possible to catch all existing Pokémon in a single playthrough.");
        Add("Loc_WildRestrTypeThemeDesc", "Asigna una temática elemental a cada ruta salvaje (ej. rutas de tipo Agua, Fuego, Eléctrico).", "Assigns an elemental theme to each wild route (e.g. Water, Fire, Electric routes).");
        Add("Loc_UseTimeBasedEncountersDesc", "Varía los Pokémon salvajes que aparecen según sea mañana, tarde o noche.", "Varies wild Pokémon spawns depending on morning, day, or night.");
        Add("Loc_BlockWildLegendariesDesc", "Impide que aparezcan Pokémon legendarios en la hierba alta común.", "Prevents legendary Pokémon from appearing in common tall grass.");
        Add("Loc_UseMinimumCatchRateDesc", "Garantiza un ratio de captura mínimo para que ningún Pokémon salvaje sea casi imposible de atrapar.", "Guarantees a minimum catch rate so no wild encounter is frustratingly hard to capture.");
        Add("Loc_CatchRateDesc", "Ratio de captura mínimo garantizado (de 1 a 255; valores mayores facilitan la captura).", "Minimum guaranteed catch rate (from 1 to 255; higher values make catching easier).");
        Add("Loc_RandomizeWildHeldItemsDesc", "Aleatoriza los objetos raros que los Pokémon salvajes pueden llevar equipados al capturarlos.", "Randomizes rare held items that wild Pokémon may carry upon capture.");
        Add("Loc_BanBadWildHeldItemsDesc", "Elimina objetos inútiles o basura de la tabla de objetos salvajes equipados.", "Removes useless or trash items from the wild held item table.");
        Add("Loc_BalanceShakingGrassDesc", "Equilibra los encuentros especiales en sombras de hierba y remolinos de agua (Gen 5).", "Balances special encounters in shaking grass and water ripples (Gen 5).");
        Add("Loc_WildLevelsModifiedDesc", "Aplica un modificador porcentual al nivel de todos los Pokémon salvajes del juego.", "Applies a percentage level modifier to all wild Pokémon in the game.");
        Add("Loc_WildLevelsModifierDesc", "Porcentaje de modificación de nivel para encuentros salvajes.", "Level modifier percentage for wild encounters.");
        Add("Loc_WildAllowAltFormesDesc", "Permite que aparezcan formas regionales de Alola y Galar en estado salvaje.", "Allows regional forms from Alola and Galar to appear in the wild.");
        Add("Loc_TmsUnchangedDesc", "Conserva los movimientos oficiales que enseña cada MT y MO.", "Keeps official moves taught by each TM and HM.");
        Add("Loc_TmsRandomDesc", "Aleatoriza los movimientos contenidos en cada una de las MTs del juego.", "Randomizes the moves contained within each TM in the game.");
        Add("Loc_KeepFieldMoveTMsDesc", "Garantiza que las MTs que enseñan movimientos útiles fuera de combate (Destello, Golpe Roca) no se pierdan.", "Ensures TMs teaching field moves (Flash, Rock Smash) are preserved.");
        Add("Loc_TmLevelUpSanityDesc", "Asegura que las MTs solo contengan ataques que al menos un Pokémon aprenda de forma natural.", "Ensures TMs only contain attacks that at least one Pokémon naturally learns by leveling up.");
        Add("Loc_TmsForceGoodDamagingDesc", "Garantiza que un porcentaje mínimo de MTs enseñe ataques dañinos directos de alta calidad.", "Guarantees a minimum percentage of TMs teach high-quality damaging attacks.");
        Add("Loc_TmsGoodDamagingDesc", "Porcentaje de MTs que obligatoriamente deben enseñar ataques de daño directo de calidad.", "Percentage of TMs required to teach quality damaging attacks.");
        Add("Loc_BlockBrokenTMMovesDesc", "Bloquea ataques de muerte súbita (Fisura, Perforador) o movimientos rotos en las MTs.", "Blocks one-hit KO moves (Fissure, Horn Drill) or game-breaking attacks in TMs.");
        Add("Loc_TmsCompatUnchangedDesc", "Mantiene la compatibilidad oficial de qué Pokémon pueden aprender cada MT.", "Keeps official compatibility for which Pokémon can learn each TM.");
        Add("Loc_TmsCompatPreferTypeDesc", "Favorece que los Pokémon puedan aprender MTs que coincidan con sus tipos elementales.", "Favors Pokémon being compatible with TMs matching their elemental types.");
        Add("Loc_TmsCompatCompletelyRandomDesc", "Compatibilidad de MTs totalmente aleatoria para cada Pokémon.", "Completely random TM compatibility for each Pokémon.");
        Add("Loc_TmsCompatFullDesc", "Compatibilidad universal: Cualquier Pokémon puede aprender cualquier MT del juego (100%).", "Universal compatibility: Every Pokémon can learn every single TM in the game (100%).");
        Add("Loc_FullHMCompatDesc", "Permite que cualquier Pokémon pueda aprender cualquier MO (Surf, Vuelo, Fuerza, Cascada).", "Allows any Pokémon to learn any HM (Surf, Fly, Strength, Waterfall).");
        Add("Loc_TmsCompatFollowEvosDesc", "Si una pre-evolución puede aprender una MT, sus evoluciones también podrán aprenderla.", "If a pre-evolution can learn a TM, its evolutions will also be able to learn it.");
        Add("Loc_TutorsUnchangedDesc", "Conserva los movimientos oficiales que enseñan los tutores de movimientos.", "Keeps official moves taught by move tutors.");
        Add("Loc_TutorsRandomDesc", "Aleatoriza los movimientos que enseñan los tutores en el juego.", "Randomizes the moves taught by move tutors.");
        Add("Loc_KeepFieldMoveTutorsDesc", "Conserva los movimientos de campo enseñados por tutores para no entorpecer el avance.", "Preserves field moves taught by tutors so progress isn't hindered.");
        Add("Loc_TutorLevelUpSanityDesc", "Asegura que los tutores solo enseñen ataques que al menos un Pokémon aprenda por nivel.", "Ensures tutors only teach attacks that at least one Pokémon learns by leveling up.");
        Add("Loc_TutorsForceGoodDamagingDesc", "Garantiza que un porcentaje mínimo de tutores enseñe ataques dañinos directos de alta calidad.", "Guarantees a minimum percentage of tutors teach high-quality damaging attacks.");
        Add("Loc_TutorsGoodDamagingDesc", "Porcentaje de tutores que deben enseñar ataques de daño directo de calidad.", "Percentage of tutors required to teach quality damaging attacks.");
        Add("Loc_BlockBrokenTutorMovesDesc", "Bloquea ataques de muerte súbita o movimientos rotos en los tutores.", "Blocks one-hit KO or game-breaking moves on tutors.");
        Add("Loc_TutorsCompatUnchangedDesc", "Conserva la compatibilidad oficial de qué Pokémon pueden aprender de los tutores.", "Keeps official compatibility for which Pokémon can learn from tutors.");
        Add("Loc_TutorsCompatPreferTypeDesc", "Favorece que los Pokémon puedan aprender movimientos de tutor de su mismo tipo elemental.", "Favors Pokémon being compatible with tutor moves of their own elemental type.");
        Add("Loc_TutorsCompatFullDesc", "Compatibilidad universal de tutores: Todo Pokémon puede aprender cualquier ataque de tutor (100%).", "Universal tutor compatibility: Every Pokémon can learn any tutor move (100%).");
        Add("Loc_TutorsCompatFollowEvosDesc", "Si una pre-evolución puede aprender un movimiento de tutor, sus evoluciones también podrán.", "If a pre-evolution can learn a tutor move, its evolutions will also be compatible.");
        Add("Loc_FieldItemsUnchangedDesc", "Conserva los objetos colocados en el suelo y pokéballs de rutas y cuevas.", "Keeps field items and Poké Balls found across routes and caves unchanged.");
        Add("Loc_FieldItemsShuffleDesc", "Baraja los objetos del suelo entre sí, manteniendo el inventario global del juego.", "Shuffles field items among each other, maintaining the global item pool.");
        Add("Loc_FieldItemsRandomDesc", "Aleatoriza cada objeto del suelo por cualquier ítem del juego al azar.", "Randomizes each field item to any item in the game completely at random.");
        Add("Loc_FieldItemsRandomEvenDesc", "Aleatorización uniforme: asegura una distribución balanceada de curaciones, pokéballs y mejoras.", "Even distribution: ensures a balanced mix of healing items, Poké Balls, and buffs.");
        Add("Loc_BanBadFieldItemsDesc", "Prohíbe que aparezcan objetos inútiles como Cartas o basura en las pokéballs del suelo.", "Bans useless items like Mail or trash from appearing in field Poké Balls.");
        Add("Loc_PickupUnchangedDesc", "Mantiene la tabla de objetos que encuentra la habilidad Recogida sin cambios.", "Keeps the item table found by the Pickup ability unchanged.");
        Add("Loc_PickupRandomDesc", "Aleatoriza los objetos que un Pokémon con Recogida puede encontrar tras el combate.", "Randomizes the items a Pokémon with Pickup can obtain after battle.");
        Add("Loc_BanBadPickupItemsDesc", "Impide que la habilidad Recogida obtenga objetos inútiles o de baja calidad.", "Prevents the Pickup ability from gathering useless or low-tier items.");
        Add("Loc_ShopItemsUnchangedDesc", "Conserva los artículos a la venta en las Tiendas Pokémon (Poké Mart).", "Keeps items for sale in Poké Marts unchanged.");
        Add("Loc_ShopItemsShuffleDesc", "Baraja las mercancías entre las distintas tiendas del juego.", "Shuffles shop inventories among the different marts in the game.");
        Add("Loc_ShopItemsRandomDesc", "Aleatoriza los objetos a la venta en todas las tiendas Pokémon.", "Randomizes items for sale across all Poké Marts.");
        Add("Loc_BanOPShopItemsDesc", "Bloquea la venta de objetos excesivamente poderosos como Master Balls o Caramelos Raros infinitos.", "Bans overpowered items like Master Balls or unlimited Rare Candies from shops.");
        Add("Loc_BanBadShopItemsDesc", "Elimina objetos inútiles o sin utilidad en combate de los inventarios de las tiendas.", "Removes useless or non-battle items from shop inventories.");
        Add("Loc_BanRegularShopItemsDesc", "Elimina consumibles comunes garantizados para fomentar el uso de objetos variados.", "Bans regular guaranteed items to encourage using varied resources.");
        Add("Loc_BalanceShopPricesDesc", "Ajusta los precios de compra y venta para que coincidan con la utilidad real del objeto.", "Adjusts buying and selling prices to match the true utility of the item.");
        Add("Loc_GuaranteeEvoItemsDesc", "Garantiza que todas las piedras y objetos de evolución estén disponibles en al menos una tienda.", "Guarantees all evolution stones and items are available in at least one shop.");
        Add("Loc_GuaranteeXItemsDesc", "Asegura la disponibilidad de objetos de combate como Ataque X o Defensa X en las tiendas.", "Ensures battle items like X Attack or X Defend are available in marts.");
        Loc_MakeLogDesc_Add();
        RegisterEggLockeTranslations();
    }

    private void Loc_MakeLogDesc_Add()
    {
        Add("Loc_MakeLogDesc", "Genera un archivo de registro detallado (.log) con el resumen y spoiler de todas las cosas aleatorizadas.", "Generates a detailed log file (.log) summarizing all randomized changes and spoilers.");
    }

    private void RegisterEggLockeTranslations()
    {
        Add("Loc_EggLockeTitle", "Generador de Huevos Aleatorios (Egglocke)", "Egglocke Random Egg Generator");
        Add("Loc_EggLockeBtn", "🥚 Huevos", "🥚 Eggs");
        Add("Loc_EggLockeTooltip", "Generador de Cajas de Huevos Aleatorios para retos de Egglocke / Dualocke", "Random Egg Boxes Generator for Egglocke / Dualocke challenges");
        Add("Loc_EggLockeHeaderDesc", "Rellena cajas del PC con huevos aleatorios al nivel 1 para retos de Dualocke / Egglocke.", "Fills PC boxes with random level 1 eggs for Dualocke / Egglocke challenges.");
        Add("Loc_EggLockeWarning", "⚠️ Las cajas seleccionadas serán sobreescritas con 30 huevos cada una. Asegúrate de que estén vacías.", "⚠️ Selected boxes will be overwritten with 30 eggs each. Ensure they are empty.");
        Add("Loc_EggLockeTargetBoxes", "Cajas del PC a rellenar:", "PC Boxes to fill:");
        Add("Loc_EggLockeSelectEmpty", "Seleccionar Vacías", "Select Empty");
        Add("Loc_EggLockeDeselectAll", "Deseleccionar", "Deselect All");
        Add("Loc_EggLockeOnlyBase", "Solo primera fase evolutiva (Bebés / Básico)", "Only base / first evolutionary stage");
        Add("Loc_EggLockeExcludeMajor", "Excluir Legendarios Mayores (Mewtwo, Xerneas, Lugia...)", "Exclude Major Legendaries (Mewtwo, Xerneas, Lugia...)");
        Add("Loc_EggLockeExcludeMinor", "Excluir Legendarios Menores y Míticos (Aves, Regis, Jirachi...)", "Exclude Minor Legendaries & Mythicals (Birds, Regis...)");
        Add("Loc_EggLockeAbilitySection", "Mecánica de Habilidad (Gen 6 / 7 / 5):", "Ability Mechanic (Gen 6 / 7 / 5):");
        Add("Loc_EggLockeAbilityTruant", "Habilidad Ausente (Truant) + Cápsulas Habilidad en la mochila", "Truant Ability + Ability Capsules injected into bag");
        Add("Loc_EggLockeCapsulesCount", "Cápsulas Habilidad a inyectar:", "Ability Capsules to inject:");
        Add("Loc_EggLockeAbilityRandom", "Habilidad aleatoria de la Pokédex", "Random ability from Pokédex");
        Add("Loc_EggLockeAbilityBase", "Habilidad original de fábrica", "Vanilla / original species ability");
        Add("Loc_EggLockeMovesSection", "Movimientos al nacer:", "Hatched Moveset:");
        Add("Loc_EggLockeMovesTackle", "Solo movimiento Placaje (Tackle) - Recomendado", "Tackle only (Recommended for Lockes)");
        Add("Loc_EggLockeMovesRandom", "Movimientos aleatorios (1-4 ataques)", "Random moves (1-4 attacks)");
        Add("Loc_EggLockeMovesDefault", "Movimientos por defecto de cría", "Default egg moves");
        Add("Loc_EggLockeExtraSection", "Opciones Adicionales:", "Additional Options:");
        Add("Loc_EggLockeShinyRate", "Probabilidad de Shiny:", "Shiny Rate:");
        Add("Loc_EggLockePerfectIvs", "Estadísticas perfectas (31 IVs en todo)", "Perfect stats (31 IVs across all stats)");
        Add("Loc_EggLockeHeldItem", "Equipar objeto aleatorio a los huevos (50% prob.)", "Hold random item on eggs (50% chance)");
        Add("Loc_EggLockeSeed", "Semilla (Seed opcional):", "Seed (optional):");
        Add("Loc_EggLockeBtnGenerate", "🥚 Generar Cajas de Huevos en la Partida", "🥚 Generate Egg Boxes into Save");
    }
}
