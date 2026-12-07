import com.dabomstew.pkrandom.Randomizer;
import com.dabomstew.pkrandom.Settings;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import com.dabomstew.pkrandom.romhandlers.AbstractRomHandler;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.pokemon.TotemPokemon;
import java.nio.charset.StandardCharsets;
import java.io.*;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.lang.reflect.Modifier;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.text.SimpleDateFormat;
import java.util.*;
import java.util.regex.*;

public class PokeOmniRandomizerBridge {
    public static void main(String[] args) {
        if (args.length < 1) {
            System.err.println("Usage: java -cp PokeRandoZX.jar;. PokeOmniRandomizerBridge <action> [args...]");
            System.exit(1);
        }

        String action = args[0];
        try {
            if ("default-settings".equals(action)) {
                Settings s = new Settings();
                initSettingsDefaults(s);
                System.out.println("DEFAULT_SETTINGS:" + s.toString());
                System.exit(0);
            } else if ("dump-settings".equals(action)) {
                // args: dump-settings <settings_file_or_string>
                if (args.length < 2) {
                    System.err.println("Usage: dump-settings <settings_file_or_string>");
                    System.exit(1);
                }
                Settings s = loadSettings(args[1]);
                Properties props = settingsToProperties(s);
                for (String key : new TreeSet<String>(props.stringPropertyNames())) {
                    System.out.println(key + "=" + props.getProperty(key));
                }
                System.exit(0);
            } else if ("build-settings".equals(action)) {
                // args: build-settings <properties_file> [output_rnqs_file]
                if (args.length < 2) {
                    System.err.println("Usage: build-settings <properties_file> [output_rnqs_file]");
                    System.exit(1);
                }
                Properties p = new Properties();
                try (FileInputStream fis = new FileInputStream(args[1])) {
                    p.load(fis);
                }
                Settings s = new Settings();
                initSettingsDefaults(s);
                applyProperties(s, p);
                String str = s.toString();
                System.out.println("SETTINGS_STRING:" + str);
                if (args.length > 2) {
                    try (FileOutputStream fos = new FileOutputStream(args[2])) {
                        s.write(fos);
                    }
                    System.out.println("FILE_WRITTEN:" + args[2]);
                }
                System.exit(0);
            } else if ("export-settings".equals(action)) {
                // args: export-settings <settings_string> <output_file.rnqs>
                if (args.length < 3) {
                    System.err.println("Usage: export-settings <settings_string> <output_path>");
                    System.exit(1);
                }
                String settingsString = args[1];
                String outputPath = args[2];
                Settings s = loadSettings(settingsString);
                try (FileOutputStream fos = new FileOutputStream(outputPath)) {
                    s.write(fos);
                }
                System.out.println("SETTINGS_EXPORTED");
                System.exit(0);
            } else if ("randomize".equals(action)) {
                // args: randomize <source_rom> <target_rom> <settings_file_or_string> [seed] [make_log: true/false] [make_nuzlocke_guide: true/false] [make_evo_guide: true/false]
                if (args.length < 4) {
                    System.err.println("Usage: randomize <source_rom> <target_rom> <settings_file_or_string> [seed] [make_log] [make_nuzlocke_guide] [make_evo_guide]");
                    System.exit(1);
                }

                String sourceRom = args[1];
                String targetRom = args[2];
                String settingsInput = args[3];
                long seed = args.length > 4 && !args[4].equalsIgnoreCase("auto") ? Long.parseLong(args[4]) : new Random().nextLong();
                boolean makeLog = args.length > 5 && Boolean.parseBoolean(args[5]);
                boolean makeNuzlockeGuide = args.length > 6 && Boolean.parseBoolean(args[6]);
                boolean makeEvoGuide = args.length > 7 && Boolean.parseBoolean(args[7]);

                File srcFile = new File(sourceRom);
                if (!srcFile.exists()) {
                    System.err.println("ERROR: Source ROM does not exist: " + sourceRom);
                    System.exit(2);
                }

                Settings settings = loadSettings(settingsInput);

                com.dabomstew.pkrandom.RandomSource.seed(seed);
                Random seededRng = new Random(seed);
                RomHandler handler = PokeOmniInspector.getHandlerForRom(sourceRom, seededRng);
                if (handler == null) {
                    System.err.println("ERROR: No handler found for ROM: " + sourceRom);
                    System.exit(3);
                }

                boolean loaded = handler.loadRom(sourceRom);

                if (loaded) PokeOmniItemLocator.ensureGen6ShopOffset(handler);
                if (!loaded) {
                    System.err.println("ERROR: Failed to load ROM: " + sourceRom);
                    System.exit(4);
                }

                ResourceBundle bundle = ResourceBundle.getBundle("com/dabomstew/pkrandom/newgui/Bundle");
                boolean is3dsDir = false;

                PrintStream logStream = null;
                File logFile = null;
                if (makeLog) {
                    String baseName = targetRom.contains(".") ? targetRom.substring(0, targetRom.lastIndexOf('.')) : targetRom;
                    logFile = new File(baseName + "_log.txt");
                    logStream = new PrintStream(new FileOutputStream(logFile), true, "UTF-8");
                } else {
                    logStream = new PrintStream(new OutputStream() {
                        public void write(int b) {}
                        public void write(byte[] b, int off, int len) {}
                    });
                }

                boolean isLogicalMovesetScaling = false;
                boolean isAnyTradePokemon = false;
                int stabPercent = 40;
                boolean scaleWild = false;
                boolean scaleTrainers = false;
                boolean earlyGameProtection = false;
                boolean banZAndMaxMoves = true;
                boolean banHMsFromLearnset = true;
                boolean reorderDamagingMoves = false;
                boolean fixTMDescriptions = false;
                boolean isCustomStarters = false;
                String customStartersStr = null;
                String staticMod = "UNCHANGED";

                if (settingsInput.endsWith(".properties") || new File(settingsInput).exists()) {
                    try {
                        Properties p = new Properties();
                        try (FileInputStream fis = new FileInputStream(settingsInput)) { p.load(fis); }
                        if ("LOGICAL_SCALED".equalsIgnoreCase(p.getProperty("movesetsMod"))) {
                            isLogicalMovesetScaling = true;
                            try {
                                String spStr = p.getProperty("movesetsStabPercent");
                                if (spStr != null && !spStr.trim().isEmpty()) {
                                    stabPercent = Math.max(0, Math.min(100, Integer.parseInt(spStr.trim())));
                                }
                            } catch (Exception ignored) {}
                        }
                        String sMod = p.getProperty("startersMod");
                        if ("CUSTOM".equalsIgnoreCase(sMod)) {
                            isCustomStarters = true;
                            customStartersStr = p.getProperty("customStarters");
                        }
                        scaleWild = Boolean.parseBoolean(p.getProperty("wildSmartLevelScaling", p.getProperty("smartLevelScalingWild", "false")));
                        scaleTrainers = Boolean.parseBoolean(p.getProperty("trainersSmartLevelScaling", p.getProperty("smartLevelScalingTrainers", "false")));
                        earlyGameProtection = Boolean.parseBoolean(p.getProperty("trainersEarlyGameProtection", "true"));
                        banZAndMaxMoves = Boolean.parseBoolean(p.getProperty("movesetsBanZAndMaxMoves", "true"));
                        banHMsFromLearnset = Boolean.parseBoolean(p.getProperty("movesetsBanHMs", "true"));
                        reorderDamagingMoves = Boolean.parseBoolean(p.getProperty("reorderDamagingMoves", "false"));
                        fixTMDescriptions = "RANDOM".equalsIgnoreCase(p.getProperty("tmsMod", "UNCHANGED"));
                        String tMod = p.getProperty("inGameTradesMod");
                        if ("RANDOMIZE_GIVEN_ANY_REQUESTED".equalsIgnoreCase(tMod) || "ANY_POKEMON".equalsIgnoreCase(tMod)) {
                            isAnyTradePokemon = true;
                        }
                        staticMod = p.getProperty("staticPokemonMod", "UNCHANGED");
                    } catch (Exception ignored) {}
                }

                List<com.dabomstew.pkrandom.pokemon.Pokemon> chosenStarters = null;
                if (isCustomStarters) {
                    chosenStarters = parseCustomStartersAsPokemon(handler, customStartersStr);
                }

                int[] chosenStartersDex = null;
                if (chosenStarters != null && !chosenStarters.isEmpty()) {
                    boolean applied = handler.setStarters(chosenStarters);
                    System.out.println("STATUS: Aplicados iniciales seleccionados (etapa basica unevolved): " + chosenStarters + " (exito: " + applied + ")");
                    try {
                        Field f = AbstractRomHandler.class.getDeclaredField("pickedStarters");
                        f.setAccessible(true);
                        f.set(handler, chosenStarters);
                    } catch (Exception ignored) {}

                    if (settings.isRandomizeStartersHeldItems()) {
                        try {
                            handler.randomizeStarterHeldItems(settings);
                        } catch (Exception ignored) {}
                    }
                    if (settings.isRivalCarriesStarterThroughout()) {
                        try {
                            handler.rivalCarriesStarter();
                        } catch (Exception ignored) {}
                    }

                    try {
                        Field f = Settings.class.getDeclaredField("startersMod");
                        f.setAccessible(true);
                        f.set(settings, com.dabomstew.pkrandom.Settings.StartersMod.UNCHANGED);
                    } catch (Exception ignored) {}

                    chosenStartersDex = new int[chosenStarters.size()];
                    for (int i = 0; i < chosenStarters.size(); i++) {
                        chosenStartersDex[i] = chosenStarters.get(i).number;
                    }

                    if (logStream != null) {
                        logStream.println();
                        logStream.println("--Starters (Primera Etapa Evolutiva / Base Forms)--");
                        for (int i = 0; i < chosenStarters.size(); i++) {
                            logStream.println("Set starter " + (i + 1) + " to " + chosenStarters.get(i).fullName());
                        }
                        logStream.println();
                    }
                }

                if (settings.isCorrectStaticMusic() && (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen4RomHandler || handler instanceof com.dabomstew.pkrandom.romhandlers.Gen5RomHandler)) {
                    String romCode = handler.getROMCode();
                    if (romCode != null && !romCode.endsWith("E")) {
                        System.out.println("STATUS: Desactivando 'Corregir música de estáticos' en ROM NDS (" + romCode + ") para evitar incompatibilidad nativa en ARM9.");
                        settings.setCorrectStaticMusic(false);
                    }
                }

                List<StaticEncounter> vanillaStatics = null;
                List<TotemPokemon> vanillaTotems = null;
                try {
                    vanillaStatics = cloneStaticEncounters(handler.getStaticPokemon());
                } catch (Throwable t) {
                    System.err.println("WARN: Could not snapshot vanilla statics: " + t.getMessage());
                }
                try {
                    vanillaTotems = cloneTotemEncounters(handler.getTotemPokemon());
                } catch (Throwable ignored) {}

                Randomizer randomizer = new Randomizer(settings, handler, bundle, is3dsDir);
                System.out.println("STATUS: Randomizing with seed " + seed + "...");
                randomizer.randomize(targetRom, logStream, seed);

                if (logStream != null) {
                    try { logStream.close(); } catch (Throwable ignored) {}
                    logStream = null;
                }

                Set<com.dabomstew.pkrandom.pokemon.EvolutionUpdate> savedImpUpdates = handler != null ? handler.getImpossibleEvoUpdates() : null;
                Set<com.dabomstew.pkrandom.pokemon.EvolutionUpdate> savedEasyUpdates = handler != null ? handler.getEasierEvoUpdates() : null;
                Set<com.dabomstew.pkrandom.pokemon.EvolutionUpdate> savedTimeUpdates = handler != null ? handler.getTimeBasedEvoUpdates() : null;

                try {
                    if (handler instanceof com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler) {
                        ((com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler) handler).closeInnerRom();
                    }
                } catch (Throwable ignored) {}
                handler = null;
                System.gc();

                evoRareToLevel = settings.isChangeImpossibleEvolutions();
                evoHappinessToo = settings.isMakeEvolutionsEasier();
                evoCapAt40 = settings.isMakeEvolutionsEasier();
                boolean balanceStatics = vanillaStatics != null && !"UNCHANGED".equalsIgnoreCase(staticMod);
                boolean needPostProcess = scaleWild || scaleTrainers || earlyGameProtection || isLogicalMovesetScaling || banZAndMaxMoves || banHMsFromLearnset || fixTMDescriptions || balanceStatics || isAnyTradePokemon || evoRareToLevel || evoHappinessToo;
                if (needPostProcess) {
                    System.out.println("STATUS: Aplicando optimizaciones avanzadas post-randomización...");
                    applyCombinedPostProcessing(targetRom, scaleWild, scaleTrainers, earlyGameProtection, 4, isLogicalMovesetScaling, stabPercent, banZAndMaxMoves, banHMsFromLearnset, reorderDamagingMoves, fixTMDescriptions, chosenStartersDex, balanceStatics, vanillaStatics, vanillaTotems, isAnyTradePokemon, logFile, seed);
                }

                if (settings.isUpdateMoves()) {
                    applyEnhancedMoveUpdates(targetRom, settings, logFile, seed);
                }

                fix3DSRomNcchHeaders(new File(targetRom));

                File nuzlockeFile = null;
                File evoFile = null;
                if (makeNuzlockeGuide || makeEvoGuide) {
                    try {
                        System.out.println("STATUS: Generando guías Nuzlocke y de Evoluciones...");
                        String baseName = targetRom.contains(".") ? targetRom.substring(0, targetRom.lastIndexOf('.')) : targetRom;
                        RomHandler guideHandler = PokeOmniInspector.getHandlerForRom(targetRom, new Random(seed));
                        if (guideHandler != null && guideHandler.loadRom(targetRom)) {
                            if (makeNuzlockeGuide) {
                                nuzlockeFile = new File(baseName + "_nuzlocke.txt");
                                generateNuzlockeGuide(guideHandler, targetRom, nuzlockeFile, seed);
                            }
                            if (makeEvoGuide) {
                                evoFile = new File(baseName + "_evoluciones.txt");
                                generateEvolutionGuide(guideHandler, targetRom, evoFile, seed, savedImpUpdates, savedEasyUpdates, savedTimeUpdates);
                            }
                            try {
                                if (guideHandler instanceof com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler) {
                                    ((com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler) guideHandler).closeInnerRom();
                                }
                            } catch (Throwable ignored) {}
                        }
                    } catch (Throwable ex) {
                        System.err.println("WARN: Error generando guías: " + ex.getMessage());
                        ex.printStackTrace();
                    }
                }

                if (logStream != null) {
                    logStream.close();
                }

                System.out.println("RANDOMIZE_SUCCESS:" + targetRom);
                if (logFile != null && logFile.exists()) {
                    System.out.println("LOG_FILE:" + logFile.getAbsolutePath());
                }
                if (nuzlockeFile != null && nuzlockeFile.exists()) {
                    System.out.println("NUZLOCKE_GUIDE:" + nuzlockeFile.getAbsolutePath());
                }
                if (evoFile != null && evoFile.exists()) {
                    System.out.println("EVO_GUIDE:" + evoFile.getAbsolutePath());
                }
                System.exit(0);
            } else {
                System.err.println("Unknown action: " + action);
                System.exit(5);
            }
        } catch (Exception ex) {
            ex.printStackTrace();
            System.exit(10);
        }
    }

    public static void initSettingsDefaults(Settings s) {
        s.setRomName("");
        s.setSelectedEXPCurve(com.dabomstew.pkrandom.pokemon.ExpCurve.MEDIUM_FAST);
        s.setCurrentRestrictions(new com.dabomstew.pkrandom.pokemon.GenRestrictions());
        s.setCustomNames(new com.dabomstew.pkrandom.CustomNamesSet());
    }

    public static Settings loadSettings(String input) throws Exception {
        File f = new File(input);
        if (f.exists()) {
            if (input.toLowerCase().endsWith(".properties")) {
                Properties p = new Properties();
                try (FileInputStream fis = new FileInputStream(f)) {
                    p.load(fis);
                }
                Settings s = new Settings();
                initSettingsDefaults(s);
                applyProperties(s, p);
                return s;
            } else {
                try (FileInputStream fis = new FileInputStream(f)) {
                    return Settings.read(fis);
                }
            }
        } else {
            return Settings.fromString(input);
        }
    }

    public static void applyProperties(Settings s, Properties props) {
        for (String rawKey : props.stringPropertyNames()) {
            String key = rawKey.replace("\uFEFF", "").trim();
            String val = props.getProperty(rawKey);
            if (val == null || val.trim().isEmpty()) continue;
            val = val.trim();

            if ("inGameTradesMod".equals(key) && ("RANDOMIZE_GIVEN_ANY_REQUESTED".equalsIgnoreCase(val) || "ANY_POKEMON".equalsIgnoreCase(val))) {
                try {
                    Field f = Settings.class.getDeclaredField("inGameTradesMod");
                    f.setAccessible(true);
                    f.set(s, com.dabomstew.pkrandom.Settings.InGameTradesMod.RANDOMIZE_GIVEN);
                } catch (Exception ignored) {}
                continue;
            }

            // La pantalla dice ALL_POKEMON (igual que el puente de Switch); en PokeRandoZX se llama ALL.
            if ("expCurveMod".equals(key) && "ALL_POKEMON".equalsIgnoreCase(val)) val = "ALL";

            if ("movesetsMod".equals(key) && "LOGICAL_SCALED".equalsIgnoreCase(val)) {
                try {
                    Field f = Settings.class.getDeclaredField("movesetsMod");
                    f.setAccessible(true);
                    f.set(s, com.dabomstew.pkrandom.Settings.MovesetsMod.UNCHANGED);
                } catch (Exception ignored) {}
                continue;
            }


            try {
                Field f = Settings.class.getDeclaredField(key);
                f.setAccessible(true);
                Class<?> type = f.getType();
                if (type == boolean.class) {
                    f.setBoolean(s, Boolean.parseBoolean(val));
                } else if (type == int.class) {
                    f.setInt(s, Integer.parseInt(val));
                } else if (type == String.class) {
                    f.set(s, val);
                } else if (type == int[].class) {
                    String[] parts = val.split(",");
                    int[] arr = new int[parts.length];
                    for (int i = 0; i < parts.length; i++) {
                        arr[i] = Integer.parseInt(parts[i].trim());
                    }
                    f.set(s, arr);
                } else if (type.isEnum()) {
                    @SuppressWarnings("unchecked")
                    Class<Enum> enumClass = (Class<Enum>) type;
                    Enum enumVal = null;
                    try {
                        enumVal = Enum.valueOf(enumClass, val);
                    } catch (IllegalArgumentException ex) {
                        String normalized = val.toUpperCase().replace(" ", "_");
                        for (Enum c : enumClass.getEnumConstants()) {
                            if (c.name().equalsIgnoreCase(normalized) || c.name().equalsIgnoreCase(val)) {
                                enumVal = c;
                                break;
                            }
                        }
                        if (enumVal == null) throw ex;
                    }
                    f.set(s, enumVal);
                }
            } catch (NoSuchFieldException e) {
                // Not a direct field, skip
            } catch (Exception e) {
                System.err.println("Error setting property " + key + "=" + val + ": " + e.getMessage());
            }
        }
    }

    public static void safeSaveRomFile(RomHandler handler, String targetRom, long seed) throws Exception {
        File targetFile = new File(targetRom);
        File tmpFile = new File(targetFile.getParentFile(), "safe_tmp_" + System.currentTimeMillis() + "_" + targetFile.getName());
        try {
            boolean ok = handler.saveRomFile(tmpFile.getAbsolutePath(), seed);
            if (!ok) {
                System.err.println("WARN: saveRomFile returned false for " + tmpFile.getAbsolutePath());
            }
            try {
                if (handler instanceof com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler) {
                    ((com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler) handler).closeInnerRom();
                }
            } catch (Throwable ignored) {}
            System.gc();

            boolean moved = false;
            Exception lastEx = null;
            for (int attempt = 1; attempt <= 15; attempt++) {
                try {
                    Files.move(tmpFile.toPath(), targetFile.toPath(), StandardCopyOption.REPLACE_EXISTING);
                    moved = true;
                    break;
                } catch (Exception ex) {
                    lastEx = ex;
                    System.gc();
                    try {
                        Thread.sleep(150 + (attempt * 30));
                    } catch (InterruptedException ignored) {}
                }
            }
            if (!moved) {
                throw new IOException("Failed to replace target ROM file after 15 attempts: " + targetFile.getAbsolutePath(), lastEx);
            }
            fix3DSRomNcchHeaders(targetFile);
        } catch (Exception e) {
            if (tmpFile.exists()) {
                tmpFile.delete();
            }
            throw e;
        }
    }

    public static void fix3DSRomNcchHeaders(File file) {
        if (file == null || !file.exists() || file.length() < 0x2000) {
            return;
        }
        try (RandomAccessFile raf = new RandomAccessFile(file, "rw")) {
            long fileSize = raf.length();
            long ncchOffset = 0;

            raf.seek(0x100);
            byte[] magic = new byte[4];
            raf.readFully(magic);
            String mStr = new String(magic, 0, 4);

            if ("NCSD".equals(mStr)) {
                raf.seek(0x120);
                byte[] b = new byte[4];
                raf.readFully(b);
                long part0MU = (b[0] & 0xFFL) | ((b[1] & 0xFFL) << 8) | ((b[2] & 0xFFL) << 16) | ((b[3] & 0xFFL) << 24);
                ncchOffset = part0MU * 512L;
                if (ncchOffset + 0x200 > fileSize) return;
                raf.seek(ncchOffset + 0x100);
                raf.readFully(magic);
                mStr = new String(magic, 0, 4);
            }

            if (!"NCCH".equals(mStr)) {
                return;
            }

            raf.seek(ncchOffset + 0x1B0);
            byte[] buf = new byte[8];
            raf.readFully(buf);
            long romfsOffsetMU = (buf[0] & 0xFFL) | ((buf[1] & 0xFFL) << 8) | ((buf[2] & 0xFFL) << 16) | ((buf[3] & 0xFFL) << 24);
            long romfsSizeMU = (buf[4] & 0xFFL) | ((buf[5] & 0xFFL) << 8) | ((buf[6] & 0xFFL) << 16) | ((buf[7] & 0xFFL) << 24);

            if (romfsOffsetMU <= 0) return;

            long romfsByteOffset = ncchOffset + (romfsOffsetMU * 512L);
            if (romfsByteOffset + 96 > fileSize) return;

            raf.seek(romfsByteOffset);
            byte[] ivfcMagic = new byte[4];
            raf.readFully(ivfcMagic);
            if (!"IVFC".equals(new String(ivfcMagic, 0, 4))) return;

            long rem = fileSize % 512L;
            if (rem != 0) {
                raf.setLength(fileSize + (512L - rem));
                fileSize = raf.length();
            }

            if (ncchOffset == 0) {
                long trueRomfsBytes = fileSize - romfsByteOffset;
                if (trueRomfsBytes > 0) {
                    long trueRomfsMU = trueRomfsBytes / 512L;
                    if (trueRomfsMU != romfsSizeMU) {
                        System.out.println("STATUS: Corrigiendo discrepancia NCCH RomFS Size (" + romfsSizeMU + " -> " + trueRomfsMU + " media units) para emuladores.");
                        raf.seek(ncchOffset + 0x1B4);
                        raf.write((int)(trueRomfsMU & 0xFF));
                        raf.write((int)((trueRomfsMU >> 8) & 0xFF));
                        raf.write((int)((trueRomfsMU >> 16) & 0xFF));
                        raf.write((int)((trueRomfsMU >> 24) & 0xFF));
                    }
                }
            } else {
                long expectedFileEnd = romfsByteOffset + (romfsSizeMU * 512L);
                if (fileSize < expectedFileEnd) {
                    System.out.println("STATUS: Alineando archivo 3DS (" + fileSize + " -> " + expectedFileEnd + " bytes)");
                    raf.setLength(expectedFileEnd);
                }
            }
        } catch (Throwable t) {
            System.err.println("WARN: fix3DSRomNcchHeaders failed: " + t.getMessage());
        }
    }

    public static void applyCombinedPostProcessing(String targetRom, boolean scaleWild, boolean scaleTrainers,
            boolean earlyGameProtection, int maxEarlyPokemon, boolean isLogicalMovesetScaling,
            int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, boolean reorderDamagingMoves, boolean fixTMDescriptions, int[] starterDexNums,
            boolean balanceStatics, List<StaticEncounter> vanillaStatics, List<TotemPokemon> vanillaTotems, File logFile, long seed) {
        applyCombinedPostProcessing(targetRom, scaleWild, scaleTrainers, earlyGameProtection, maxEarlyPokemon,
                isLogicalMovesetScaling, stabPercent, banZAndMaxMoves, banHMsFromLearnset, reorderDamagingMoves,
                fixTMDescriptions, starterDexNums, balanceStatics, vanillaStatics, vanillaTotems, false, logFile, seed);
    }

    public static void applyCombinedPostProcessing(String targetRom, boolean scaleWild, boolean scaleTrainers,
            boolean earlyGameProtection, int maxEarlyPokemon, boolean isLogicalMovesetScaling,
            int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, boolean reorderDamagingMoves, boolean fixTMDescriptions, int[] starterDexNums,
            boolean balanceStatics, List<StaticEncounter> vanillaStatics, List<TotemPokemon> vanillaTotems, boolean isAnyTradePokemon, File logFile, long seed) {
        try {
            com.dabomstew.pkrandom.RandomSource.seed(seed);
            Random seededRng = new Random(seed ^ 0xA5A5A5A5L);
            RomHandler handler = PokeOmniInspector.getHandlerForRom(targetRom, seededRng);
            if (handler == null) {
                throw new IllegalStateException("Could not get handler for combined post-processing for: " + targetRom);
            }
            if (!handler.loadRom(targetRom)) {
                throw new IllegalStateException("Could not load target ROM for combined post-processing: " + targetRom);
            }
            PokeOmniItemLocator.ensureGen6ShopOffset(handler);

            if (starterDexNums != null && starterDexNums.length > 0) {
                List<com.dabomstew.pkrandom.pokemon.Pokemon> postStarters = new ArrayList<>();
                for (int num : starterDexNums) {
                    com.dabomstew.pkrandom.pokemon.Pokemon p = getBasePokemonByNumber(handler, num);
                    if (p != null) postStarters.add(p);
                }
                if (!postStarters.isEmpty()) {
                    handler.setStarters(postStarters);
                }
            }

            if (scaleWild || scaleTrainers) {
                applySmartLevelScalingInternal(handler, scaleWild, scaleTrainers, seed);
            }
            if (earlyGameProtection) {
                applyEarlyGameProtectionInternal(handler, maxEarlyPokemon, seed);
            }
            if (isLogicalMovesetScaling) {
                applyLogicalMovesetScalingInternal(handler, stabPercent, banZAndMaxMoves, banHMsFromLearnset, reorderDamagingMoves, seed);
            } else if (banZAndMaxMoves || banHMsFromLearnset) {
                sanitizeLearnsetsInternal(handler, banZAndMaxMoves, banHMsFromLearnset, seed);
            }

            if (fixTMDescriptions) {
                fixTMDescriptionsForAllLanguages(handler);
            }

            if (balanceStatics) {
                applyStaticBalancingAndCapInternal(handler, vanillaStatics, vanillaTotems, logFile, seed);
            }

            if (isAnyTradePokemon) {
                System.out.println("STATUS: Aplicando parche de Intercambio Prodigioso (el NPC acepta cualquier Pokemon de tu equipo)...");
                applyAnyPokemonTradesInternal(handler, targetRom, logFile, seed);
            }

            List<String> evoLog = applyExtraEvolutionChangesInternal(handler);

            safeSaveRomFile(handler, targetRom, seed);
            System.out.println("STATUS: Optimizaciones avanzadas guardadas con exito en " + targetRom);
            appendToLog(logFile, "Evoluciones simplificadas (PokeOmniverse)", evoLog);
        } catch (Exception e) {
            System.err.println("FATAL ERROR in applyCombinedPostProcessing: " + e.getMessage());
            e.printStackTrace();
            System.exit(12);
        }
    }

    public static void applyCombinedPostProcessing(String targetRom, boolean scaleWild, boolean scaleTrainers,
            boolean earlyGameProtection, int maxEarlyPokemon, boolean isLogicalMovesetScaling,
            int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, boolean reorderDamagingMoves, boolean fixTMDescriptions, int[] starterDexNums, long seed) {
        applyCombinedPostProcessing(targetRom, scaleWild, scaleTrainers, earlyGameProtection, maxEarlyPokemon,
                isLogicalMovesetScaling, stabPercent, banZAndMaxMoves, banHMsFromLearnset, reorderDamagingMoves,
                fixTMDescriptions, starterDexNums, false, null, null, null, seed);
    }

    public static List<StaticEncounter> cloneStaticEncounters(List<StaticEncounter> orig) {
        if (orig == null) return null;
        List<StaticEncounter> list = new ArrayList<>(orig.size());
        for (StaticEncounter se : orig) {
            if (se == null) {
                list.add(null);
                continue;
            }
            StaticEncounter clone = new StaticEncounter();
            clone.pkmn = se.pkmn;
            clone.forme = se.forme;
            clone.level = se.level;
            clone.maxLevel = se.maxLevel;
            clone.heldItem = se.heldItem;
            clone.isEgg = se.isEgg;
            clone.resetMoves = se.resetMoves;
            clone.restrictedPool = se.restrictedPool;
            list.add(clone);
        }
        return list;
    }

    public static List<TotemPokemon> cloneTotemEncounters(List<TotemPokemon> orig) {
        if (orig == null) return null;
        List<TotemPokemon> list = new ArrayList<>(orig.size());
        for (TotemPokemon tp : orig) {
            if (tp == null) {
                list.add(null);
                continue;
            }
            TotemPokemon clone = new TotemPokemon();
            clone.pkmn = tp.pkmn;
            clone.forme = tp.forme;
            clone.level = tp.level;
            clone.maxLevel = tp.maxLevel;
            clone.heldItem = tp.heldItem;
            clone.isEgg = tp.isEgg;
            clone.resetMoves = tp.resetMoves;
            clone.restrictedPool = tp.restrictedPool;
            clone.aura = tp.aura;
            clone.allies = tp.allies;
            list.add(clone);
        }
        return list;
    }

    public static void setPokemonAndForme(RomHandler handler, StaticEncounter enc, com.dabomstew.pkrandom.pokemon.Pokemon pkmn) {
        if (enc == null || pkmn == null) return;
        if (pkmn.formeNumber > 0) {
            enc.forme = pkmn.formeNumber;
            enc.pkmn = pkmn.baseForme != null ? pkmn.baseForme : pkmn;
        } else {
            enc.forme = 0;
            enc.pkmn = pkmn;
        }
        enc.resetMoves = true;
        if (enc.linkedEncounters != null) {
            for (StaticEncounter linked : enc.linkedEncounters) {
                if (linked != null) {
                    linked.pkmn = enc.pkmn;
                    linked.forme = enc.forme;
                    linked.resetMoves = true;
                }
            }
        }
    }

    private static com.dabomstew.pkrandom.pokemon.Pokemon pickCandidate(
            List<com.dabomstew.pkrandom.pokemon.Pokemon> pool, Random rand, Set<Integer> usedSpecies) {
        if (pool == null || pool.isEmpty()) return null;
        List<com.dabomstew.pkrandom.pokemon.Pokemon> unused = new ArrayList<>();
        for (com.dabomstew.pkrandom.pokemon.Pokemon p : pool) {
            if (!usedSpecies.contains(p.number)) {
                unused.add(p);
            }
        }
        if (!unused.isEmpty()) {
            return unused.get(rand.nextInt(unused.size()));
        }
        return pool.get(rand.nextInt(pool.size()));
    }

    private static void updateStaticEncounterLog(File logFile, List<String> updatedLogLines) {
        if (logFile == null || !logFile.exists() || updatedLogLines == null || updatedLogLines.isEmpty()) return;
        try {
            List<String> lines = Files.readAllLines(logFile.toPath(), StandardCharsets.UTF_8);
            List<String> newLines = new ArrayList<>(lines.size() + updatedLogLines.size());
            boolean inStatics = false;
            boolean replaced = false;

            for (int i = 0; i < lines.size(); i++) {
                String line = lines.get(i);
                if (line.trim().startsWith("--Static Pokemon--")) {
                    inStatics = true;
                    replaced = true;
                    newLines.add(line);
                    for (String entry : updatedLogLines) {
                        newLines.add(entry);
                    }
                    continue;
                }
                if (inStatics) {
                    if (line.trim().startsWith("--") || (line.trim().isEmpty() && i + 1 < lines.size() && lines.get(i + 1).trim().startsWith("--"))) {
                        inStatics = false;
                        newLines.add(line);
                    }
                    continue;
                }
                newLines.add(line);
            }

            if (!replaced) {
                newLines.add("");
                newLines.add("--Static Pokemon (Balanced & Capped)--");
                for (String entry : updatedLogLines) {
                    newLines.add(entry);
                }
                newLines.add("");
            }

            Files.write(logFile.toPath(), newLines, StandardCharsets.UTF_8);
        } catch (Throwable t) {
            System.err.println("WARN: Could not update log file for statics: " + t.getMessage());
        }
    }

    public static void applyStaticBalancingAndCapInternal(RomHandler handler,
            List<StaticEncounter> vanillaStatics, List<TotemPokemon> vanillaTotems,
            File logFile, long seed) {
        if (handler == null) return;
        try {
            Random rand = new Random(seed ^ 0x57A71C5L);
            List<StaticEncounter> statics = handler.getStaticPokemon();
            if (statics == null || statics.isEmpty()) return;

            List<com.dabomstew.pkrandom.pokemon.Pokemon> allPokes = handler.getPokemon();
            if (allPokes == null || allPokes.isEmpty()) return;

            Set<Integer> bannedDex = new HashSet<>();
            try {
                List<com.dabomstew.pkrandom.pokemon.Pokemon> banned = handler.bannedForStaticPokemon();
                if (banned != null) {
                    for (com.dabomstew.pkrandom.pokemon.Pokemon bp : banned) {
                        if (bp != null) bannedDex.add(bp.number);
                    }
                }
            } catch (Throwable ignored) {}

            List<com.dabomstew.pkrandom.pokemon.Pokemon> uberReplacementPool = new ArrayList<>();
            List<com.dabomstew.pkrandom.pokemon.Pokemon> subLegendaryPool = new ArrayList<>();
            List<com.dabomstew.pkrandom.pokemon.Pokemon> earlyBasicPool = new ArrayList<>();
            List<com.dabomstew.pkrandom.pokemon.Pokemon> generalPool = new ArrayList<>();

            for (com.dabomstew.pkrandom.pokemon.Pokemon p : allPokes) {
                if (p == null || p.name == null || p.name.trim().isEmpty() || p.number <= 0) continue;
                if (bannedDex.contains(p.number)) continue;
                if (p.formeNumber > 0) continue;

                int bst = p.bstForPowerLevels();
                boolean isUber = p.isStrongLegendary() || bst > 600;

                if (!isUber) {
                    generalPool.add(p);
                    if (bst >= 550 && bst <= 600) {
                        subLegendaryPool.add(p);
                        if (bst >= 570) {
                            uberReplacementPool.add(p);
                        }
                    }

                    boolean isBasic = (p.evolutionsTo == null || p.evolutionsTo.isEmpty());
                    if (isBasic && !p.isLegendary() && !p.isUltraBeast() && bst >= 180 && bst <= 340) {
                        earlyBasicPool.add(p);
                    }
                }
            }

            if (uberReplacementPool.isEmpty()) uberReplacementPool.addAll(subLegendaryPool);
            if (subLegendaryPool.isEmpty()) subLegendaryPool.addAll(generalPool);
            if (earlyBasicPool.isEmpty()) earlyBasicPool.addAll(generalPool);

            List<String> updatedLogLines = new ArrayList<>();
            Set<Integer> usedSpecies = new HashSet<>();
            int count = (vanillaStatics != null) ? Math.min(vanillaStatics.size(), statics.size()) : statics.size();

            boolean modifiedAny = false;
            for (int i = 0; i < count; i++) {
                StaticEncounter curr = statics.get(i);
                if (curr == null || curr.pkmn == null) continue;

                StaticEncounter van = (vanillaStatics != null && i < vanillaStatics.size()) ? vanillaStatics.get(i) : null;
                int vanBst = (van != null && van.pkmn != null) ? van.pkmn.bstForPowerLevels() : curr.pkmn.bstForPowerLevels();
                int vanLvl = (van != null && van.level > 0) ? van.level : (curr.level > 0 ? curr.level : 1);
                boolean vanIsStrong = (van != null && van.pkmn != null) && (van.pkmn.isStrongLegendary() || vanBst > 600);
                boolean vanIsBasic = (van != null && van.pkmn != null) && (van.pkmn.evolutionsTo == null || van.pkmn.evolutionsTo.isEmpty()) && !van.pkmn.isLegendary();

                int curBst = curr.pkmn.bstForPowerLevels();
                boolean curIsStrong = curr.pkmn.isStrongLegendary() || curBst > 600;

                boolean needsAdjustment = false;
                List<com.dabomstew.pkrandom.pokemon.Pokemon> candidatePool = null;

                if (vanIsStrong || vanBst > 600 || curIsStrong || curBst > 600) {
                    if (curIsStrong || curBst > 600 || curBst < 570) {
                        needsAdjustment = true;
                        candidatePool = uberReplacementPool;
                    }
                } else if (vanBst >= 570 && vanBst <= 600) {
                    if (curBst < 550 || curBst > 600 || curIsStrong) {
                        needsAdjustment = true;
                        candidatePool = subLegendaryPool;
                    }
                } else if (vanLvl <= 15 && vanIsBasic) {
                    boolean curIsBasic = (curr.pkmn.evolutionsTo == null || curr.pkmn.evolutionsTo.isEmpty()) && !curr.pkmn.isLegendary();
                    if (!curIsBasic || curBst > 340) {
                        needsAdjustment = true;
                        candidatePool = earlyBasicPool;
                    }
                } else if (vanBst < 570) {
                    if (curIsStrong || curBst > 600 || Math.abs(curBst - vanBst) > 60) {
                        needsAdjustment = true;
                        List<com.dabomstew.pkrandom.pokemon.Pokemon> rangePool = new ArrayList<>();
                        int minRange = Math.max(180, vanBst - 45);
                        int maxRange = Math.min(600, vanBst + 45);
                        boolean vanFullyEvolved = (van != null && van.pkmn != null) && (van.pkmn.evolutionsFrom == null || van.pkmn.evolutionsFrom.isEmpty());
                        for (com.dabomstew.pkrandom.pokemon.Pokemon gp : generalPool) {
                            int gBst = gp.bstForPowerLevels();
                            if (gBst >= minRange && gBst <= maxRange) {
                                if (vanFullyEvolved) {
                                    boolean gFe = (gp.evolutionsFrom == null || gp.evolutionsFrom.isEmpty());
                                    if (!gFe) continue;
                                }
                                rangePool.add(gp);
                            }
                        }
                        candidatePool = !rangePool.isEmpty() ? rangePool : generalPool;
                    }
                }

                if (needsAdjustment && candidatePool != null && !candidatePool.isEmpty()) {
                    com.dabomstew.pkrandom.pokemon.Pokemon chosen = pickCandidate(candidatePool, rand, usedSpecies);
                    if (chosen != null) {
                        setPokemonAndForme(handler, curr, chosen);
                        usedSpecies.add(chosen.number);
                        modifiedAny = true;
                    }
                }

                if (van != null && van.pkmn != null) {
                    updatedLogLines.add(van.pkmn.fullName() + " => " + curr.pkmn.fullName());
                }
            }

            if (modifiedAny) {
                handler.setStaticPokemon(statics);
                System.out.println("STATUS: Encuentros estáticos balanceados exitosamente (cap 600 BST estricto y piso 550 para sub-legendarios).");
            }

            try {
                List<TotemPokemon> totems = handler.getTotemPokemon();
                if (totems != null && !totems.isEmpty()) {
                    boolean modifiedTotems = false;
                    int tCount = (vanillaTotems != null) ? Math.min(vanillaTotems.size(), totems.size()) : totems.size();
                    for (int i = 0; i < tCount; i++) {
                        TotemPokemon currT = totems.get(i);
                        if (currT == null || currT.pkmn == null) continue;
                        TotemPokemon vanT = (vanillaTotems != null && i < vanillaTotems.size()) ? vanillaTotems.get(i) : null;
                        int vLvl = (vanT != null && vanT.level > 0) ? vanT.level : (currT.level > 0 ? currT.level : 1);
                        int cBst = currT.pkmn.bstForPowerLevels();

                        if (vLvl <= 15) {
                            boolean cBasic = (currT.pkmn.evolutionsTo == null || currT.pkmn.evolutionsTo.isEmpty()) && !currT.pkmn.isLegendary();
                            if (!cBasic || cBst > 350) {
                                com.dabomstew.pkrandom.pokemon.Pokemon ch = pickCandidate(earlyBasicPool, rand, usedSpecies);
                                if (ch != null) {
                                    setPokemonAndForme(handler, currT, ch);
                                    modifiedTotems = true;
                                }
                            }
                        } else if (cBst > 600 || currT.pkmn.isStrongLegendary()) {
                            com.dabomstew.pkrandom.pokemon.Pokemon ch = pickCandidate(uberReplacementPool, rand, usedSpecies);
                            if (ch != null) {
                                setPokemonAndForme(handler, currT, ch);
                                modifiedTotems = true;
                            }
                        }
                    }
                    if (modifiedTotems) {
                        handler.setTotemPokemon(totems);
                        System.out.println("STATUS: Totems de pruebas balanceados exitosamente.");
                    }
                }
            } catch (Throwable ignored) {}

            if (logFile != null && logFile.exists() && !updatedLogLines.isEmpty()) {
                updateStaticEncounterLog(logFile, updatedLogLines);
            }

        } catch (Throwable t) {
            System.err.println("WARN: Could not complete static balancing: " + t.getMessage());
            t.printStackTrace();
        }
    }

    public static void fixTMDescriptionsForAllLanguages(RomHandler handler) {
        if (handler == null) return;
        if (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen6RomHandler) {
            try {
                com.dabomstew.pkrandom.romhandlers.Gen6RomHandler g6 = (com.dabomstew.pkrandom.romhandlers.Gen6RomHandler) handler;
                List<Integer> tmMoves = g6.getTMMoves();
                if (tmMoves == null || tmMoves.isEmpty()) return;

                Field rf = com.dabomstew.pkrandom.romhandlers.Gen6RomHandler.class.getDeclaredField("romEntry");
                rf.setAccessible(true);
                Object rentry = rf.get(g6);
                if (rentry == null) return;

                Method getIntM = rentry.getClass().getDeclaredMethod("getInt", String.class);
                getIntM.setAccessible(true);
                int itemDescOffset = (Integer) getIntM.invoke(rentry, "ItemDescriptionsTextOffset");
                int moveDescOffset = (Integer) getIntM.invoke(rentry, "MoveDescriptionsTextOffset");

                Method getFileM = rentry.getClass().getDeclaredMethod("getFile", String.class);
                getFileM.setAccessible(true);

                Method readGarcM = com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler.class.getDeclaredMethod("readGARC", String.class, boolean.class);
                readGarcM.setAccessible(true);

                Method writeGarcM = com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler.class.getDeclaredMethod("writeGARC", String.class, com.dabomstew.pkrandom.ctr.GARCArchive.class);
                writeGarcM.setAccessible(true);

                Method getStringsM = com.dabomstew.pkrandom.romhandlers.Gen6RomHandler.class.getDeclaredMethod("getStrings", com.dabomstew.pkrandom.ctr.GARCArchive.class, int.class);
                getStringsM.setAccessible(true);

                Method setStringsM = com.dabomstew.pkrandom.romhandlers.Gen6RomHandler.class.getDeclaredMethod("setStrings", com.dabomstew.pkrandom.ctr.GARCArchive.class, int.class, List.class);
                setStringsM.setAccessible(true);

                String[] langs = new String[] { "JaKana", "JaKanji", "Fr", "It", "De", "Es", "Ko" };
                for (String lang : langs) {
                    try {
                        String garcPath = (String) getFileM.invoke(rentry, "TextStrings" + lang);
                        if (garcPath == null || garcPath.isEmpty()) continue;

                        com.dabomstew.pkrandom.ctr.GARCArchive garc = (com.dabomstew.pkrandom.ctr.GARCArchive) readGarcM.invoke(g6, garcPath, false);
                        if (garc == null) continue;

                        @SuppressWarnings("unchecked")
                        List<String> itemDescs = (List<String>) getStringsM.invoke(g6, garc, itemDescOffset);
                        @SuppressWarnings("unchecked")
                        List<String> moveDescs = (List<String>) getStringsM.invoke(g6, garc, moveDescOffset);

                        if (itemDescs == null || moveDescs == null) continue;

                        for (int i = 0; i < 92 && i < tmMoves.size(); i++) {
                            int mv = tmMoves.get(i);
                            if (mv >= 0 && mv < moveDescs.size() && (i + 328) < itemDescs.size()) {
                                itemDescs.set(i + 328, moveDescs.get(mv));
                            }
                        }
                        for (int i = 0; i < 3 && (92 + i) < tmMoves.size(); i++) {
                            int mv = tmMoves.get(92 + i);
                            if (mv >= 0 && mv < moveDescs.size() && (i + 618) < itemDescs.size()) {
                                itemDescs.set(i + 618, moveDescs.get(mv));
                            }
                        }
                        for (int i = 0; i < 5 && (95 + i) < tmMoves.size(); i++) {
                            int mv = tmMoves.get(95 + i);
                            if (mv >= 0 && mv < moveDescs.size() && (i + 690) < itemDescs.size()) {
                                itemDescs.set(i + 690, moveDescs.get(mv));
                            }
                        }

                        setStringsM.invoke(g6, garc, itemDescOffset, itemDescs);
                        writeGarcM.invoke(g6, garcPath, garc);
                    } catch (Exception ignored) {}
                }
                System.out.println("STATUS: Descripciones de MTs sincronizadas con exito para todos los idiomas (Gen 6).");
            } catch (Throwable e) {
                System.err.println("WARN: Could not fix TM descriptions for Gen 6: " + e.getMessage());
            }
        } else if (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen7RomHandler) {
            try {
                com.dabomstew.pkrandom.romhandlers.Gen7RomHandler g7 = (com.dabomstew.pkrandom.romhandlers.Gen7RomHandler) handler;
                List<Integer> tmMoves = g7.getTMMoves();
                if (tmMoves == null || tmMoves.isEmpty()) return;

                Field rf = com.dabomstew.pkrandom.romhandlers.Gen7RomHandler.class.getDeclaredField("romEntry");
                rf.setAccessible(true);
                Object rentry = rf.get(g7);
                if (rentry == null) return;

                Method getIntM = rentry.getClass().getDeclaredMethod("getInt", String.class);
                getIntM.setAccessible(true);
                int itemDescOffset = (Integer) getIntM.invoke(rentry, "ItemDescriptionsTextOffset");
                int moveDescOffset = (Integer) getIntM.invoke(rentry, "MoveDescriptionsTextOffset");

                Method getFileM = rentry.getClass().getDeclaredMethod("getFile", String.class);
                getFileM.setAccessible(true);

                Method readGarcM = com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler.class.getDeclaredMethod("readGARC", String.class, boolean.class);
                readGarcM.setAccessible(true);

                Method writeGarcM = com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler.class.getDeclaredMethod("writeGARC", String.class, com.dabomstew.pkrandom.ctr.GARCArchive.class);
                writeGarcM.setAccessible(true);

                Method getStringsM = com.dabomstew.pkrandom.romhandlers.Gen7RomHandler.class.getDeclaredMethod("getStrings", com.dabomstew.pkrandom.ctr.GARCArchive.class, int.class);
                getStringsM.setAccessible(true);

                Method setStringsM = com.dabomstew.pkrandom.romhandlers.Gen7RomHandler.class.getDeclaredMethod("setStrings", com.dabomstew.pkrandom.ctr.GARCArchive.class, int.class, List.class);
                setStringsM.setAccessible(true);

                String[] langs = new String[] { "JaKana", "JaKanji", "Fr", "It", "De", "Es", "Ko", "ZhHans", "ZhHant" };
                for (String lang : langs) {
                    try {
                        String garcPath = (String) getFileM.invoke(rentry, "TextStrings" + lang);
                        if (garcPath == null || garcPath.isEmpty()) continue;

                        com.dabomstew.pkrandom.ctr.GARCArchive garc = (com.dabomstew.pkrandom.ctr.GARCArchive) readGarcM.invoke(g7, garcPath, false);
                        if (garc == null) continue;

                        @SuppressWarnings("unchecked")
                        List<String> itemDescs = (List<String>) getStringsM.invoke(g7, garc, itemDescOffset);
                        @SuppressWarnings("unchecked")
                        List<String> moveDescs = (List<String>) getStringsM.invoke(g7, garc, moveDescOffset);

                        if (itemDescs == null || moveDescs == null) continue;

                        for (int i = 0; i < 92 && i < tmMoves.size(); i++) {
                            int mv = tmMoves.get(i);
                            if (mv >= 0 && mv < moveDescs.size() && (i + 328) < itemDescs.size()) {
                                itemDescs.set(i + 328, moveDescs.get(mv));
                            }
                        }
                        for (int i = 0; i < 3 && (92 + i) < tmMoves.size(); i++) {
                            int mv = tmMoves.get(92 + i);
                            if (mv >= 0 && mv < moveDescs.size() && (i + 618) < itemDescs.size()) {
                                itemDescs.set(i + 618, moveDescs.get(mv));
                            }
                        }
                        for (int i = 0; i < 5 && (95 + i) < tmMoves.size(); i++) {
                            int mv = tmMoves.get(95 + i);
                            if (mv >= 0 && mv < moveDescs.size() && (i + 690) < itemDescs.size()) {
                                itemDescs.set(i + 690, moveDescs.get(mv));
                            }
                        }

                        setStringsM.invoke(g7, garc, itemDescOffset, itemDescs);
                        writeGarcM.invoke(g7, garcPath, garc);
                    } catch (Exception ignored) {}
                }
                System.out.println("STATUS: Descripciones de MTs sincronizadas con exito para todos los idiomas (Gen 7).");
            } catch (Throwable e) {
                System.err.println("WARN: Could not fix TM descriptions for Gen 7: " + e.getMessage());
            }
        }
    }

    public static void applyCombinedPostProcessing(String targetRom, boolean scaleWild, boolean scaleTrainers,
            boolean earlyGameProtection, int maxEarlyPokemon, boolean isLogicalMovesetScaling,
            int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, boolean reorderDamagingMoves, int[] starterDexNums, long seed) {
        applyCombinedPostProcessing(targetRom, scaleWild, scaleTrainers, earlyGameProtection, maxEarlyPokemon, isLogicalMovesetScaling, stabPercent, banZAndMaxMoves, banHMsFromLearnset, reorderDamagingMoves, false, starterDexNums, seed);
    }

    public static void applyCombinedPostProcessing(String targetRom, boolean scaleWild, boolean scaleTrainers,
            boolean earlyGameProtection, int maxEarlyPokemon, boolean isLogicalMovesetScaling,
            int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, int[] starterDexNums, long seed) {
        applyCombinedPostProcessing(targetRom, scaleWild, scaleTrainers, earlyGameProtection, maxEarlyPokemon, isLogicalMovesetScaling, stabPercent, banZAndMaxMoves, banHMsFromLearnset, false, false, starterDexNums, seed);
    }

    public static void applyCombinedPostProcessing(String targetRom, boolean scaleWild, boolean scaleTrainers,
            boolean earlyGameProtection, int maxEarlyPokemon, boolean isLogicalMovesetScaling,
            int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, long seed) {
        applyCombinedPostProcessing(targetRom, scaleWild, scaleTrainers, earlyGameProtection, maxEarlyPokemon, isLogicalMovesetScaling, stabPercent, banZAndMaxMoves, banHMsFromLearnset, false, false, null, seed);
    }

    // ---- Evoluciones extra (PokeOmniverse) ----
    // evoRareToLevel: con "Cambiar evoluciones imposibles", las que piden un movimiento, otro Pokemon, un objeto
    //   equipado, un lugar o una condicion rara pasan a evolucionar por nivel (o por piedra si chocan con otra rama).
    // evoHappinessToo: con "Simplificar evoluciones", las de amistad ademas evolucionan por nivel (siguen valiendo por amistad).
    static boolean evoRareToLevel = false;
    static boolean evoHappinessToo = false;
    static boolean evoCapAt40 = false;
    static final Map<String, String> extraEvoGuide = new LinkedHashMap<>();

    static final int ITEM_SUN_STONE = 80, ITEM_MOON_STONE = 81, ITEM_FIRE_STONE = 82, ITEM_THUNDER_STONE = 83,
            ITEM_WATER_STONE = 84, ITEM_LEAF_STONE = 85, ITEM_SHINY_STONE = 107, ITEM_DUSK_STONE = 108,
            ITEM_DAWN_STONE = 109, ITEM_ICE_STONE = 849;

    static boolean isRareEvolution(com.dabomstew.pkrandom.pokemon.EvolutionType t) {
        switch (t) {
            case TRADE: case TRADE_ITEM: case TRADE_SPECIAL:
            case LEVEL_WITH_MOVE: case LEVEL_WITH_OTHER: case LEVEL_WITH_DARK:
            case LEVEL_ITEM_DAY: case LEVEL_ITEM_NIGHT:
            case LEVEL_HIGH_BEAUTY: case FAIRY_AFFECTION:
            case LEVEL_UPSIDE_DOWN: case LEVEL_RAIN:
            case LEVEL_ELECTRIFIED_AREA: case LEVEL_MOSS_ROCK: case LEVEL_ICY_ROCK: case LEVEL_SNOWY:
                return true;
            default:
                return false;
        }
    }

    static boolean isHappinessEvolution(com.dabomstew.pkrandom.pokemon.EvolutionType t) {
        return t == com.dabomstew.pkrandom.pokemon.EvolutionType.HAPPINESS
            || t == com.dabomstew.pkrandom.pokemon.EvolutionType.HAPPINESS_DAY
            || t == com.dabomstew.pkrandom.pokemon.EvolutionType.HAPPINESS_NIGHT;
    }

    // Evoluciones que ocurren solas al subir de nivel (las que chocarian con una nueva evolucion por nivel).
    static boolean isPlainLevelEvolution(com.dabomstew.pkrandom.pokemon.EvolutionType t) {
        switch (t) {
            case LEVEL: case LEVEL_ATTACK_HIGHER: case LEVEL_DEFENSE_HIGHER: case LEVEL_ATK_DEF_SAME:
            case LEVEL_LOW_PV: case LEVEL_HIGH_PV: case LEVEL_CREATE_EXTRA: case LEVEL_MALE_ONLY:
            case LEVEL_FEMALE_ONLY: case LEVEL_FEMALE_ESPURR:
                return true;
            default:
                return false;
        }
    }

    static int baseStatTotal(com.dabomstew.pkrandom.pokemon.Pokemon p) {
        return p.hp + p.attack + p.defense + p.spatk + p.spdef + p.speed;
    }

    // Nivel "con sentido": un bebe evoluciona pronto; el resto segun lo fuerte que sea la evolucion
    // (Budew ~15, Chingling ~24, Lopunny ~31, Lucario ~38, Crobat/Snorlax ~40).
    static int sensibleEvolutionLevel(com.dabomstew.pkrandom.pokemon.Pokemon from, com.dabomstew.pkrandom.pokemon.Pokemon to,
            com.dabomstew.pkrandom.pokemon.Evolution original) {
        com.dabomstew.pkrandom.pokemon.EvolutionType t = original != null ? original.type : null;
        int cap = evoCapAt40 ? 40 : 50;
        int lvl;
        if ((t == com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL_WITH_DARK
                || t == com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL_UPSIDE_DOWN
                || t == com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL_RAIN)
                && original.extraInfo > 0 && original.extraInfo <= 100) {
            lvl = original.extraInfo; // ya pedian un nivel concreto
        } else {
            boolean fromIsBasic = from.evolutionsTo == null || from.evolutionsTo.isEmpty();
            boolean toEvolvesAgain = to.evolutionsFrom != null && !to.evolutionsFrom.isEmpty();
            // Bebes de verdad (Pichu, Budew, Happiny...): debiles y con mas evoluciones por delante.
            if (fromIsBasic && toEvolvesAgain && baseStatTotal(from) <= 320) {
                lvl = 15;
            } else {
                lvl = (int) Math.round(20 + (baseStatTotal(to) - 400) / 7.0);
                lvl = Math.max(16, lvl);
            }
        }
        // Nunca antes del nivel al que aparece la etapa anterior.
        if (from.evolutionsTo != null) {
            for (com.dabomstew.pkrandom.pokemon.Evolution pre : from.evolutionsTo) {
                if (pre != null && pre.type == com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL && pre.extraInfo > 0 && pre.extraInfo < 100) {
                    lvl = Math.max(lvl, pre.extraInfo + 1);
                }
            }
        }
        return Math.max(2, Math.min(lvl, Math.max(cap, 2)));
    }

    static int pickFreeStone(RomHandler handler, com.dabomstew.pkrandom.pokemon.Pokemon from, com.dabomstew.pkrandom.pokemon.Pokemon to) {
        Set<Integer> used = new HashSet<>();
        for (com.dabomstew.pkrandom.pokemon.Evolution e : from.evolutionsFrom) {
            if (e.type == com.dabomstew.pkrandom.pokemon.EvolutionType.STONE
                    || e.type == com.dabomstew.pkrandom.pokemon.EvolutionType.STONE_MALE_ONLY
                    || e.type == com.dabomstew.pkrandom.pokemon.EvolutionType.STONE_FEMALE_ONLY) used.add(e.extraInfo);
        }
        List<Integer> prefs = new ArrayList<>();
        String n = to.name == null ? "" : to.name.toLowerCase();
        if (n.equals("leafeon")) prefs.add(ITEM_LEAF_STONE);
        if (n.equals("glaceon")) prefs.add(handler instanceof com.dabomstew.pkrandom.romhandlers.Gen7RomHandler ? ITEM_ICE_STONE : ITEM_DAWN_STONE);
        if (n.equals("sylveon")) prefs.add(ITEM_SHINY_STONE);
        prefs.addAll(Arrays.asList(ITEM_SHINY_STONE, ITEM_DAWN_STONE, ITEM_DUSK_STONE, ITEM_MOON_STONE, ITEM_SUN_STONE,
                ITEM_LEAF_STONE, ITEM_FIRE_STONE, ITEM_WATER_STONE, ITEM_THUNDER_STONE));
        for (int s : prefs) if (!used.contains(s)) return s;
        return -1;
    }

    static String stoneName(int id) {
        switch (id) {
            case ITEM_SUN_STONE: return "Piedra Solar";
            case ITEM_MOON_STONE: return "Piedra Lunar";
            case ITEM_FIRE_STONE: return "Piedra Fuego";
            case ITEM_THUNDER_STONE: return "Piedra Trueno";
            case ITEM_WATER_STONE: return "Piedra Agua";
            case ITEM_LEAF_STONE: return "Piedra Hoja";
            case ITEM_SHINY_STONE: return "Piedra Dia";
            case ITEM_DUSK_STONE: return "Piedra Noche";
            case ITEM_DAWN_STONE: return "Piedra Alba";
            case ITEM_ICE_STONE: return "Piedra Hielo";
            default: return "Objeto #" + id;
        }
    }

    static String describeOldCondition(com.dabomstew.pkrandom.pokemon.Evolution e) {
        switch (e.type) {
            case LEVEL_WITH_MOVE: return "conocer un movimiento";
            case LEVEL_WITH_OTHER: return "llevar otro Pokemon en el equipo";
            case LEVEL_WITH_DARK: return "llevar un Pokemon Siniestro";
            case LEVEL_ITEM_DAY: case LEVEL_ITEM_NIGHT: return "llevar un objeto equipado";
            case LEVEL_HIGH_BEAUTY: return "tener mucha belleza";
            case FAIRY_AFFECTION: return "afecto y movimiento Hada";
            case LEVEL_UPSIDE_DOWN: return "consola boca abajo";
            case LEVEL_RAIN: return "lluvia en el mapa";
            case LEVEL_ELECTRIFIED_AREA: case LEVEL_MOSS_ROCK: case LEVEL_ICY_ROCK: case LEVEL_SNOWY: return "subir de nivel en un lugar concreto";
            default: return "intercambio";
        }
    }

    static com.dabomstew.pkrandom.pokemon.Evolution newEvolution(com.dabomstew.pkrandom.pokemon.Evolution like,
            com.dabomstew.pkrandom.pokemon.EvolutionType type, int extra) {
        com.dabomstew.pkrandom.pokemon.Evolution e = new com.dabomstew.pkrandom.pokemon.Evolution(like.from, like.to, like.carryStats, type, extra);
        e.forme = like.forme;
        e.formeSuffix = like.formeSuffix;
        e.level = type == com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL ? extra : 0;
        return e;
    }

    public static List<String> applyExtraEvolutionChangesInternal(RomHandler handler) {
        List<String> log = new ArrayList<>();
        extraEvoGuide.clear();
        if (!evoRareToLevel && !evoHappinessToo) return log;
        int maxSlots = (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen6RomHandler
                || handler instanceof com.dabomstew.pkrandom.romhandlers.Gen7RomHandler) ? 8 : 7;
        List<com.dabomstew.pkrandom.pokemon.Pokemon> all = handler.getPokemonInclFormes();
        for (com.dabomstew.pkrandom.pokemon.Pokemon p : all) {
            if (p == null || p.evolutionsFrom == null || p.evolutionsFrom.isEmpty()) continue;

            if (evoRareToLevel) {
                Map<com.dabomstew.pkrandom.pokemon.Pokemon, List<com.dabomstew.pkrandom.pokemon.Evolution>> rare = new LinkedHashMap<>();
                for (com.dabomstew.pkrandom.pokemon.Evolution e : p.evolutionsFrom) {
                    if (e != null && e.to != null && isRareEvolution(e.type)) {
                        rare.computeIfAbsent(e.to, k -> new ArrayList<>()).add(e);
                    }
                }
                for (Map.Entry<com.dabomstew.pkrandom.pokemon.Pokemon, List<com.dabomstew.pkrandom.pokemon.Evolution>> en : rare.entrySet()) {
                    com.dabomstew.pkrandom.pokemon.Pokemon to = en.getKey();
                    com.dabomstew.pkrandom.pokemon.Evolution first = en.getValue().get(0);
                    Set<com.dabomstew.pkrandom.pokemon.Pokemon> targets = new HashSet<>();
                    boolean otherLevel = false;
                    for (com.dabomstew.pkrandom.pokemon.Evolution e : p.evolutionsFrom) {
                        if (e == null || e.to == null) continue;
                        targets.add(e.to);
                        if (e.to != to && isPlainLevelEvolution(e.type)) otherLevel = true;
                    }
                    // Con 3 o mas ramas (Eevee) o si ya hay otra rama por nivel, una nueva por nivel la taparia: piedra.
                    boolean useStone = otherLevel || targets.size() > 2;
                    com.dabomstew.pkrandom.pokemon.Evolution repl;
                    String how;
                    if (useStone) {
                        int stone = pickFreeStone(handler, p, to);
                        if (stone < 0) continue;
                        repl = newEvolution(first, com.dabomstew.pkrandom.pokemon.EvolutionType.STONE, stone);
                        how = "Usar " + stoneName(stone);
                    } else {
                        int lvl = sensibleEvolutionLevel(p, to, first);
                        repl = newEvolution(first, com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL, lvl);
                        how = "Subir al Nivel " + lvl;
                    }
                    for (com.dabomstew.pkrandom.pokemon.Evolution old : en.getValue()) {
                        p.evolutionsFrom.removeIf(x -> x == old);
                        if (to.evolutionsTo != null) to.evolutionsTo.removeIf(x -> x == old);
                    }
                    p.evolutionsFrom.add(repl);
                    if (to.evolutionsTo != null) to.evolutionsTo.add(repl);
                    String line = String.format("%-21s -->  %-20s %s (antes: %s)", p.name, to.name, how, describeOldCondition(first));
                    extraEvoGuide.put(p.name + " -> " + to.name, line);
                    log.add(p.name + " ahora evoluciona a " + to.name + ": " + how.toLowerCase() + " (antes: " + describeOldCondition(first) + ")");
                }
            }

            if (evoHappinessToo) {
                Set<com.dabomstew.pkrandom.pokemon.Pokemon> targets = new HashSet<>();
                com.dabomstew.pkrandom.pokemon.Evolution happy = null;
                boolean hasLevel = false;
                for (com.dabomstew.pkrandom.pokemon.Evolution e : p.evolutionsFrom) {
                    if (e == null || e.to == null) continue;
                    targets.add(e.to);
                    if (isHappinessEvolution(e.type) && happy == null) happy = e;
                    if (isPlainLevelEvolution(e.type)) hasLevel = true;
                }
                // Solo con un unico destino: en Eevee un nivel taparia el resto de ramas.
                if (happy != null && targets.size() == 1 && !hasLevel && p.evolutionsFrom.size() < maxSlots) {
                    int lvl = sensibleEvolutionLevel(p, happy.to, happy);
                    com.dabomstew.pkrandom.pokemon.Evolution lv = newEvolution(happy, com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL, lvl);
                    p.evolutionsFrom.add(lv);
                    if (happy.to.evolutionsTo != null) happy.to.evolutionsTo.add(lv);
                    extraEvoGuide.put(p.name + " -> " + happy.to.name,
                            String.format("%-21s -->  %-20s Amistad alta o Nivel %d", p.name, happy.to.name, lvl));
                    log.add(p.name + " ahora evoluciona a " + happy.to.name + " por amistad o al nivel " + lvl);
                }
            }
        }
        if (!log.isEmpty()) {
            System.out.println("STATUS: Evoluciones extra simplificadas: " + log.size() + ".");
        }
        return log;
    }

    static void appendToLog(File logFile, String title, List<String> lines) {
        if (logFile == null || !logFile.exists() || lines == null || lines.isEmpty()) return;
        try (PrintWriter pw = new PrintWriter(new OutputStreamWriter(new FileOutputStream(logFile, true), StandardCharsets.UTF_8))) {
            pw.println();
            pw.println("--" + title + "--");
            for (String l : lines) pw.println(l);
            pw.println();
        } catch (Exception ignored) {}
    }

    // Cambios de efecto (no de potencia/precision/PP, que ya hace PokeRandoZX) que trajeron las generaciones 5 a 8.
    // ZX guarda en memoria su propia copia de la tabla de movimientos (moveNarc / moveGarc) y la reescribe al guardar,
    // asi que los parches se hacen sobre esa copia; en Gen 4 el indice de efecto ademas sale del objeto Move.
    public static void applyEnhancedMoveUpdates(String targetRom, Settings settings, File logFile, long seed) {
        if (settings == null || !settings.isUpdateMoves()) {
            return;
        }
        int targetGen = settings.getUpdateMovesToGeneration();
        try {
            RomHandler handler = PokeOmniInspector.getHandlerForRom(targetRom, new Random(seed));
            if (handler == null || !handler.loadRom(targetRom)) {
                System.err.println("WARN: No se pudo cargar la ROM para mejoras de movimientos: " + targetRom);
                return;
            }
            PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            List<String> changes = applyMoveEffectUpdatesInternal(handler, targetGen);
            if (changes.isEmpty()) {
                return;
            }
            safeSaveRomFile(handler, targetRom, seed);
            System.out.println("STATUS: Efectos de movimientos actualizados a Gen " + targetGen + ": " + changes.size() + " cambios.");
            if (logFile != null && logFile.exists()) {
                try (PrintWriter pw = new PrintWriter(new OutputStreamWriter(new FileOutputStream(logFile, true), StandardCharsets.UTF_8))) {
                    pw.println();
                    pw.println("--Efectos de movimientos actualizados a Gen " + targetGen + " (PokeOmniverse)--");
                    for (String c : changes) pw.println(c);
                    pw.println();
                } catch (Exception ignored) {}
            }
        } catch (Throwable t) {
            System.err.println("WARN: Error aplicando mejoras avanzadas de movimientos: " + t.getMessage());
            t.printStackTrace();
        }
    }

    // Numeros de movimiento (iguales en todas las generaciones).
    static final int MV_PSYBEAM = 60, MV_STRING_SHOT = 81, MV_MINIMIZE = 107, MV_PROTECT = 182, MV_DETECT = 197,
            MV_ENDURE = 203, MV_SWEET_SCENT = 230, MV_RAPID_SPIN = 229, MV_EXTREME_SPEED = 245, MV_FAKE_OUT = 252,
            MV_FOLLOW_ME = 266, MV_TAIL_GLOW = 294, MV_POISON_FANG = 305, MV_CHATTER = 448, MV_WONDER_ROOM = 472,
            MV_RAGE_POWDER = 476, MV_MAGIC_ROOM = 478, MV_FLAME_CHARGE = 488, MV_ALLY_SWITCH = 502, MV_DIAMOND_STORM = 591;

    public static List<String> applyMoveEffectUpdatesInternal(RomHandler handler, int targetGen) throws Exception {
        List<String> out = new ArrayList<>();
        List<com.dabomstew.pkrandom.pokemon.Move> moves = handler.getMoves();
        if (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen4RomHandler) {
            com.dabomstew.pkrandom.newnds.NARCArchive narc = (com.dabomstew.pkrandom.newnds.NARCArchive) getPrivateField(handler, "moveNarc");
            if (narc == null) return out;
            // Formato Gen 4: 0-1 efecto, 7 probabilidad del efecto, 10 prioridad.
            if (targetGen >= 5) {
                g4Priority(narc, MV_EXTREME_SPEED, 2, "Velocidad Extrema", out);
                g4Priority(narc, MV_FAKE_OUT, 3, "Sorpresa", out);
                g4Priority(narc, MV_PROTECT, 4, "Proteccion", out);
                g4Priority(narc, MV_DETECT, 4, "Deteccion", out);
                g4Priority(narc, MV_ENDURE, 4, "Aguante", out);
            }
            if (targetGen >= 6) {
                g4Priority(narc, MV_FOLLOW_ME, 2, "Senuelo", out);
                // Efectos genericos de Gen 4: 60 = Velocidad -2, 64 = Evasion -2.
                g4Effect(handler, moves, narc, MV_STRING_SHOT, 60, -1, "Disparo Demora baja la Velocidad 2 niveles", out);
                g4Effect(handler, moves, narc, MV_SWEET_SCENT, 64, -1, "Dulce Aroma baja la Evasion 2 niveles", out);
                g4Effect(handler, moves, narc, MV_POISON_FANG, -1, 50, "Colmillo Veneno envenena gravemente el 50% de las veces", out);
                int psybeamEffect = readWord(narc.files.get(MV_PSYBEAM), 0);
                g4Effect(handler, moves, narc, MV_CHATTER, psybeamEffect, 100, "Chachara confunde siempre", out);
            }
            return out;
        }

        // Gen 5, 6 y 7 comparten la estructura de cada movimiento.
        MoveTable table = MoveTable.open(handler);
        if (table == null) return out;
        int gen = table.gen;
        if (gen <= 5 && targetGen >= 6) {
            table.setStage(MV_STRING_SHOT, 0, -2, "Disparo Demora baja la Velocidad 2 niveles", out);
            table.setStage(MV_SWEET_SCENT, 0, -2, "Dulce Aroma baja la Evasion 2 niveles", out);
            table.setByte(MV_POISON_FANG, 10, 50, "Colmillo Veneno envenena gravemente el 50% de las veces", out);
            byte[] psybeam = table.get(MV_PSYBEAM);
            byte[] chatter = table.get(MV_CHATTER);
            if (psybeam != null && chatter != null && (chatter[10] & 0xFF) != 100) {
                chatter[1] = psybeam[1];
                chatter[16] = psybeam[16];
                chatter[17] = psybeam[17];
                chatter[10] = (byte) 100;
                out.add("Chachara confunde siempre");
            }
            table.setByte(MV_FOLLOW_ME, 6, 2, "Senuelo pasa a prioridad +2", out);
            table.setByte(MV_RAGE_POWDER, 6, 2, "Polvo Ira pasa a prioridad +2", out);
            table.setByte(MV_WONDER_ROOM, 6, 0, "Zona Extrana pasa a prioridad 0", out);
            table.setByte(MV_MAGIC_ROOM, 6, 0, "Zona Magica pasa a prioridad 0", out);
        }
        if (gen <= 6 && targetGen >= 7) {
            table.setByte(MV_ALLY_SWITCH, 6, 2, "Cambio Banda pasa a prioridad +2", out);
            table.setStage(MV_DIAMOND_STORM, 0, 2, "Torm. Diamantes sube la Defensa 2 niveles", out);
        }
        if (gen <= 7 && targetGen >= 8) {
            byte[] spin = table.get(MV_RAPID_SPIN);
            byte[] flameCharge = table.get(MV_FLAME_CHARGE);
            if (spin != null && flameCharge != null && spin[21] == 0) {
                // Mismo tipo de efecto que Nitrocarga: dano + sube una estadistica propia.
                spin[1] = flameCharge[1];
                spin[21] = 5;            // Velocidad
                spin[24] = 1;            // +1
                spin[27] = (byte) 100;   // siempre
                out.add("Giro Rapido sube la Velocidad 1 nivel");
            }
        }
        table.save();
        return out;
    }

    private static void g4Priority(com.dabomstew.pkrandom.newnds.NARCArchive narc, int move, int priority, String name, List<String> out) {
        if (move >= narc.files.size()) return;
        byte[] d = narc.files.get(move);
        if (d == null || d.length < 11 || d[10] == (byte) priority) return;
        d[10] = (byte) priority;
        out.add(name + " pasa a prioridad +" + priority);
    }

    private static void g4Effect(RomHandler handler, List<com.dabomstew.pkrandom.pokemon.Move> moves,
            com.dabomstew.pkrandom.newnds.NARCArchive narc, int move, int effect, int chance, String text, List<String> out) {
        if (move >= narc.files.size()) return;
        byte[] d = narc.files.get(move);
        if (d == null || d.length < 8) return;
        boolean changed = false;
        if (effect >= 0 && readWord(d, 0) != effect) {
            d[0] = (byte) (effect & 0xFF);
            d[1] = (byte) ((effect >> 8) & 0xFF);
            // saveMoves de Gen 4 vuelve a escribir el efecto desde el objeto Move.
            if (moves != null && move < moves.size() && moves.get(move) != null) moves.get(move).effectIndex = effect;
            changed = true;
        }
        if (chance >= 0 && (d[7] & 0xFF) != chance) {
            d[7] = (byte) chance;
            changed = true;
        }
        if (changed) out.add(text);
    }

    private static int readWord(byte[] d, int off) {
        return (d[off] & 0xFF) | ((d[off + 1] & 0xFF) << 8);
    }

    static Object getPrivateField(Object target, String name) {
        Class<?> c = target.getClass();
        while (c != null) {
            try {
                Field f = c.getDeclaredField(name);
                f.setAccessible(true);
                return f.get(target);
            } catch (NoSuchFieldException e) {
                c = c.getSuperclass();
            } catch (Exception e) {
                return null;
            }
        }
        return null;
    }

    // Tabla de movimientos de Gen 5-7 sobre la copia en memoria de ZX.
    // Estructura: 1 calidad, 6 prioridad, 10 prob. de estado, 16-17 efecto, 21-23 estadisticas, 24-26 niveles, 27-29 prob.
    static class MoveTable {
        int gen;
        com.dabomstew.pkrandom.newnds.NARCArchive narc;
        com.dabomstew.pkrandom.ctr.GARCArchive garc;
        byte[][] mini;

        static MoveTable open(RomHandler handler) throws Exception {
            MoveTable t = new MoveTable();
            if (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen5RomHandler) {
                t.gen = 5;
                t.narc = (com.dabomstew.pkrandom.newnds.NARCArchive) getPrivateField(handler, "moveNarc");
                return t.narc == null ? null : t;
            }
            if (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen6RomHandler) t.gen = 6;
            else if (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen7RomHandler) t.gen = 7;
            else return null;
            t.garc = (com.dabomstew.pkrandom.ctr.GARCArchive) getPrivateField(handler, "moveGarc");
            if (t.garc == null || t.garc.files.isEmpty()) return null;
            byte[] first = t.garc.files.get(0).get(0);
            if (first != null && first.length > 2 && first[0] == 'W' && first[1] == 'D') {
                t.mini = com.dabomstew.pkrandom.ctr.Mini.UnpackMini(first, "WD");
            }
            return t;
        }

        byte[] get(int move) {
            byte[] d;
            if (narc != null) d = move < narc.files.size() ? narc.files.get(move) : null;
            else if (mini != null) d = move < mini.length ? mini[move] : null;
            else d = move < garc.files.size() ? garc.files.get(move).get(0) : null;
            return d != null && d.length >= 30 ? d : null;
        }

        void setByte(int move, int offset, int value, String text, List<String> out) {
            byte[] d = get(move);
            if (d == null || d[offset] == (byte) value) return;
            d[offset] = (byte) value;
            out.add(text);
        }

        void setStage(int move, int slot, int stage, String text, List<String> out) {
            byte[] d = get(move);
            if (d == null || d[21 + slot] == 0 || d[24 + slot] == (byte) stage) return;
            d[24 + slot] = (byte) stage;
            out.add(text);
        }

        void save() throws Exception {
            if (mini != null) {
                garc.setFile(0, com.dabomstew.pkrandom.ctr.Mini.PackMini(mini, "WD"));
            }
        }
    }

public static void applyLogicalMovesetScaling(String targetRom, int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, boolean reorderDamagingMoves, long seed) {
        try {
            RomHandler handler = PokeOmniInspector.getHandlerForRom(targetRom);
            if (handler == null || !handler.loadRom(targetRom)) return;
            PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            applyLogicalMovesetScalingInternal(handler, stabPercent, banZAndMaxMoves, banHMsFromLearnset, reorderDamagingMoves, seed);
            safeSaveRomFile(handler, targetRom, seed);
        } catch (Exception e) {
            e.printStackTrace();
        }
    }

    public static void applyLogicalMovesetScaling(String targetRom, int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, long seed) {
        applyLogicalMovesetScaling(targetRom, stabPercent, banZAndMaxMoves, banHMsFromLearnset, false, seed);
    }

    public static void applyLogicalMovesetScalingInternal(RomHandler handler, int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, long seed) {
        applyLogicalMovesetScalingInternal(handler, stabPercent, banZAndMaxMoves, banHMsFromLearnset, false, seed);
    }

    public static void applyLogicalMovesetScalingInternal(RomHandler handler, int stabPercent, boolean banZAndMaxMoves, boolean banHMsFromLearnset, boolean reorderDamagingMoves, long seed) {
        try {
            List<com.dabomstew.pkrandom.pokemon.Move> allMoves = handler.getMoves();
            if (allMoves == null || allMoves.isEmpty()) {
                System.err.println("WARN: No moves found in ROM.");
                return;
            }

            List<com.dabomstew.pkrandom.pokemon.Move> tier1Damaging = new ArrayList<>();
            List<com.dabomstew.pkrandom.pokemon.Move> tier2Damaging = new ArrayList<>();
            List<com.dabomstew.pkrandom.pokemon.Move> tier3Damaging = new ArrayList<>();
            List<com.dabomstew.pkrandom.pokemon.Move> tier4Damaging = new ArrayList<>();
            List<com.dabomstew.pkrandom.pokemon.Move> statusMoves = new ArrayList<>();

            List<Integer> bannedMoves = handler.getGameBreakingMoves();
            Set<Integer> bannedSet = new HashSet<>();
            if (bannedMoves != null) {
                bannedSet.addAll(bannedMoves);
            }
            if (banHMsFromLearnset) {
                List<Integer> hmMoves = handler.getHMMoves();
                if (hmMoves != null) {
                    bannedSet.addAll(hmMoves);
                }
            }
            if (banZAndMaxMoves) {
                if (com.dabomstew.pkrandom.constants.GlobalConstants.zMoves != null) {
                    bannedSet.addAll(com.dabomstew.pkrandom.constants.GlobalConstants.zMoves);
                }
            }

            for (com.dabomstew.pkrandom.pokemon.Move m : allMoves) {
                if (m == null || m.name == null || m.name.trim().isEmpty() || m.number <= 0) continue;
                if (bannedSet.contains(m.number)) continue;

                if (banZAndMaxMoves) {
                    if (m.pp <= 0) continue;
                    if (com.dabomstew.pkrandom.constants.GlobalConstants.bannedRandomMoves != null &&
                        m.number < com.dabomstew.pkrandom.constants.GlobalConstants.bannedRandomMoves.length &&
                        com.dabomstew.pkrandom.constants.GlobalConstants.bannedRandomMoves[m.number]) {
                        continue;
                    }
                    String mUpper = m.name.trim().toUpperCase();
                    if (mUpper.startsWith("Z-") || mUpper.startsWith("MAX ") || mUpper.startsWith("G-MAX ") || mUpper.endsWith(" Z")) {
                        continue;
                    }
                }

                int p = m.power;
                boolean isOhko = (m.name != null && (m.name.equalsIgnoreCase("Guillotine") || m.name.equalsIgnoreCase("Fissure") || 
                                                     m.name.equalsIgnoreCase("Horn Drill") || m.name.equalsIgnoreCase("Sheer Cold")));
                boolean isBannedDamaging = false;
                if (com.dabomstew.pkrandom.constants.GlobalConstants.bannedForDamagingMove != null &&
                    m.number < com.dabomstew.pkrandom.constants.GlobalConstants.bannedForDamagingMove.length &&
                    com.dabomstew.pkrandom.constants.GlobalConstants.bannedForDamagingMove[m.number]) {
                    isBannedDamaging = true;
                }
                if (isOhko) continue;

                if (p <= 0) {
                    statusMoves.add(m);
                } else {
                    tier4Damaging.add(m);
                    if (p <= 100) tier3Damaging.add(m);
                    if (p <= 80 && !isBannedDamaging) tier2Damaging.add(m);
                    if (p <= 40 && !isBannedDamaging) tier1Damaging.add(m);
                }
            }

            if (tier1Damaging.isEmpty()) tier1Damaging = tier4Damaging;
            if (tier2Damaging.isEmpty()) tier2Damaging = tier4Damaging;
            if (tier3Damaging.isEmpty()) tier3Damaging = tier4Damaging;

            Map rawMap = handler.getMovesLearnt();
            if (rawMap == null || rawMap.isEmpty()) {
                System.err.println("WARN: No learnsets found in ROM.");
                return;
            }

            List<com.dabomstew.pkrandom.pokemon.Pokemon> allPokes = handler.getPokemon();
            Map<Integer, com.dabomstew.pkrandom.pokemon.Pokemon> pokeMap = new HashMap<>();
            if (allPokes != null) {
                for (com.dabomstew.pkrandom.pokemon.Pokemon p : allPokes) {
                    if (p != null) pokeMap.put(p.number, p);
                }
            }

            Random rand = new Random(seed ^ 0x5C411EDL);

            for (Object key : rawMap.keySet()) {
                List<com.dabomstew.pkrandom.pokemon.MoveLearnt> learnset = (List<com.dabomstew.pkrandom.pokemon.MoveLearnt>) rawMap.get(key);
                if (learnset == null || learnset.isEmpty()) continue;

                int pokeNum = -1;
                if (key instanceof Integer) {
                    pokeNum = (Integer) key;
                } else if (key instanceof com.dabomstew.pkrandom.pokemon.Pokemon) {
                    pokeNum = ((com.dabomstew.pkrandom.pokemon.Pokemon) key).number;
                }
                com.dabomstew.pkrandom.pokemon.Pokemon pk = pokeMap.get(pokeNum);

                Set<Integer> assignedMoves = new HashSet<>();
                boolean hasDamagingMoveAtLvl1 = false;

                for (int i = 0; i < learnset.size(); i++) {
                    com.dabomstew.pkrandom.pokemon.MoveLearnt ml = learnset.get(i);
                    int lvl = ml.level;

                    List<com.dabomstew.pkrandom.pokemon.Move> damagingPool;
                    if (lvl <= 16) {
                        damagingPool = tier1Damaging;
                    } else if (lvl <= 32) {
                        damagingPool = tier2Damaging;
                    } else if (lvl <= 46) {
                        damagingPool = tier3Damaging;
                    } else {
                        damagingPool = tier4Damaging;
                    }

                    boolean pickDamaging = true;
                    if (lvl == 1 && !hasDamagingMoveAtLvl1) {
                        pickDamaging = true;
                    } else if (!statusMoves.isEmpty() && !damagingPool.isEmpty()) {
                        pickDamaging = rand.nextInt(100) < 75;
                    } else if (damagingPool.isEmpty()) {
                        pickDamaging = false;
                    } else {
                        pickDamaging = true;
                    }

                    List<com.dabomstew.pkrandom.pokemon.Move> candidatePool = pickDamaging ? damagingPool : statusMoves;

                    com.dabomstew.pkrandom.pokemon.Move chosen = null;
                    if (stabPercent > 0 && pickDamaging && pk != null) {
                        List<com.dabomstew.pkrandom.pokemon.Move> stabPool = new ArrayList<>();
                        for (com.dabomstew.pkrandom.pokemon.Move m : candidatePool) {
                            if (m.type != null && (m.type.equals(pk.primaryType) || m.type.equals(pk.secondaryType))) {
                                if (!assignedMoves.contains(m.number)) {
                                    stabPool.add(m);
                                }
                            }
                        }
                        if (!stabPool.isEmpty() && rand.nextInt(100) < stabPercent) {
                            chosen = stabPool.get(rand.nextInt(stabPool.size()));
                        }
                    }

                    if (chosen == null) {
                        List<com.dabomstew.pkrandom.pokemon.Move> unassigned = new ArrayList<>();
                        for (com.dabomstew.pkrandom.pokemon.Move m : candidatePool) {
                            if (!assignedMoves.contains(m.number)) {
                                unassigned.add(m);
                            }
                        }
                        if (!unassigned.isEmpty()) {
                            chosen = unassigned.get(rand.nextInt(unassigned.size()));
                        } else if (!candidatePool.isEmpty()) {
                            chosen = candidatePool.get(rand.nextInt(candidatePool.size()));
                        } else {
                            chosen = tier4Damaging.get(rand.nextInt(tier4Damaging.size()));
                        }
                    }

                    ml.move = chosen.number;
                    assignedMoves.add(chosen.number);
                    if (chosen.power > 0) {
                        hasDamagingMoveAtLvl1 = true;
                    }
                }
            }

            handler.setMovesLearnt(rawMap);
            if (reorderDamagingMoves) {
                try {
                    handler.orderDamagingMovesByDamage();
                } catch (Throwable ignored) {}
            }
            System.out.println("STATUS: Escala logica de movimientos calculada en memoria.");

            updateTrainersWithScaledLearnsets(handler, rawMap);
        } catch (Exception e) {
            System.err.println("Error applying logical moveset scaling: " + e.getMessage());
            e.printStackTrace();
        }
    }

    public static void updateTrainersWithScaledLearnsets(RomHandler handler, Map rawMap) {
        if (handler == null || rawMap == null || rawMap.isEmpty()) return;
        try {
            List<com.dabomstew.pkrandom.pokemon.Trainer> trainers = handler.getTrainers();
            if (trainers == null || trainers.isEmpty()) return;

            Map<Integer, List<com.dabomstew.pkrandom.pokemon.MoveLearnt>> normalizedMap = new HashMap<Integer, List<com.dabomstew.pkrandom.pokemon.MoveLearnt>>();
            for (Object entryObj : rawMap.entrySet()) {
                Map.Entry<?, ?> entry = (Map.Entry<?, ?>) entryObj;
                int pNum = (entry.getKey() instanceof Integer) ? (Integer) entry.getKey() : ((com.dabomstew.pkrandom.pokemon.Pokemon) entry.getKey()).number;
                normalizedMap.put(pNum, (List<com.dabomstew.pkrandom.pokemon.MoveLearnt>) entry.getValue());
            }

            boolean trainersModified = false;
            for (com.dabomstew.pkrandom.pokemon.Trainer t : trainers) {
                if (t != null && t.pokemonHaveCustomMoves() && t.pokemon != null) {
                    for (com.dabomstew.pkrandom.pokemon.TrainerPokemon tp : t.pokemon) {
                        if (tp != null && tp.pokemon != null) {
                            int pNum = tp.pokemon.number;
                            if (tp.forme > 0 && handler instanceof com.dabomstew.pkrandom.romhandlers.Gen6RomHandler) {
                                try {
                                    com.dabomstew.pkrandom.pokemon.Pokemon alt = ((com.dabomstew.pkrandom.romhandlers.Gen6RomHandler) handler).getAltFormeOfPokemon(tp.pokemon, tp.forme);
                                    if (alt != null) pNum = alt.number;
                                } catch (Exception ignored) {}
                            }
                            int[] newMoves = com.dabomstew.pkrandom.RomFunctions.getMovesAtLevel(pNum, normalizedMap, tp.level);
                            if (newMoves != null && newMoves.length > 0) {
                                tp.moves = newMoves;
                                tp.resetMoves = false;
                                trainersModified = true;
                            }
                        }
                    }
                }
            }
            if (trainersModified) {
                handler.setTrainers(trainers, false);
                System.out.println("STATUS: Movimientos escalados aplicados con éxito a Líderes y entrenadores con movimientos personalizados.");
            }
        } catch (Exception e) {
            System.err.println("WARN: Could not update trainers with scaled learnsets: " + e.getMessage());
        }
    }

    public static void sanitizeLearnsets(String targetRom, boolean banZAndMaxMoves, boolean banHMsFromLearnset, long seed) {
        try {
            RomHandler handler = PokeOmniInspector.getHandlerForRom(targetRom);
            if (handler == null || !handler.loadRom(targetRom)) return;
            PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            sanitizeLearnsetsInternal(handler, banZAndMaxMoves, banHMsFromLearnset, seed);
            safeSaveRomFile(handler, targetRom, seed);
        } catch (Exception e) {
            e.printStackTrace();
        }
    }

    public static void sanitizeLearnsetsInternal(RomHandler handler, boolean banZAndMaxMoves, boolean banHMsFromLearnset, long seed) {
        try {
            List<com.dabomstew.pkrandom.pokemon.Move> allMoves = handler.getMoves();
            if (allMoves == null || allMoves.isEmpty()) {
                return;
            }

            Set<Integer> bannedSet = new HashSet<>();
            if (banHMsFromLearnset) {
                List<Integer> hmMoves = handler.getHMMoves();
                if (hmMoves != null) {
                    bannedSet.addAll(hmMoves);
                }
            }
            if (banZAndMaxMoves) {
                if (com.dabomstew.pkrandom.constants.GlobalConstants.zMoves != null) {
                    bannedSet.addAll(com.dabomstew.pkrandom.constants.GlobalConstants.zMoves);
                }
                for (com.dabomstew.pkrandom.pokemon.Move m : allMoves) {
                    if (m == null || m.number <= 0) continue;
                    if (m.pp <= 0) {
                        bannedSet.add(m.number);
                    } else if (com.dabomstew.pkrandom.constants.GlobalConstants.bannedRandomMoves != null &&
                               m.number < com.dabomstew.pkrandom.constants.GlobalConstants.bannedRandomMoves.length &&
                               com.dabomstew.pkrandom.constants.GlobalConstants.bannedRandomMoves[m.number]) {
                        bannedSet.add(m.number);
                    } else if (m.name != null) {
                        String mUpper = m.name.trim().toUpperCase();
                        if (mUpper.startsWith("Z-") || mUpper.startsWith("MAX ") || mUpper.startsWith("G-MAX ") || mUpper.endsWith(" Z")) {
                            bannedSet.add(m.number);
                        }
                    }
                }
            }

            if (bannedSet.isEmpty()) {
                return;
            }

            Map rawMap = handler.getMovesLearnt();
            if (rawMap == null || rawMap.isEmpty()) {
                return;
            }

            List<com.dabomstew.pkrandom.pokemon.Move> validMoves = new ArrayList<>();
            for (com.dabomstew.pkrandom.pokemon.Move m : allMoves) {
                if (m != null && m.number > 0 && !bannedSet.contains(m.number)) {
                    validMoves.add(m);
                }
            }
            if (validMoves.isEmpty()) {
                return;
            }

            Random rand = new Random(seed ^ 0x42414E4DL);
            int replacedCount = 0;

            for (Object key : rawMap.keySet()) {
                List<com.dabomstew.pkrandom.pokemon.MoveLearnt> learnset = (List<com.dabomstew.pkrandom.pokemon.MoveLearnt>) rawMap.get(key);
                if (learnset == null || learnset.isEmpty()) continue;

                Set<Integer> currentMoves = new HashSet<>();
                for (com.dabomstew.pkrandom.pokemon.MoveLearnt ml : learnset) {
                    currentMoves.add(ml.move);
                }

                for (com.dabomstew.pkrandom.pokemon.MoveLearnt ml : learnset) {
                    if (bannedSet.contains(ml.move)) {
                        List<com.dabomstew.pkrandom.pokemon.Move> pool = new ArrayList<>();
                        for (com.dabomstew.pkrandom.pokemon.Move vm : validMoves) {
                            if (!currentMoves.contains(vm.number)) {
                                pool.add(vm);
                            }
                        }
                        com.dabomstew.pkrandom.pokemon.Move rep = !pool.isEmpty() ? pool.get(rand.nextInt(pool.size())) : validMoves.get(rand.nextInt(validMoves.size()));
                        ml.move = rep.number;
                        currentMoves.add(rep.number);
                        replacedCount++;
                    }
                }
            }

            if (replacedCount > 0) {
                handler.setMovesLearnt(rawMap);
                try {
                    handler.orderDamagingMovesByDamage();
                } catch (Throwable ignored) {}
                System.out.println("STATUS: Saneados " + replacedCount + " movimientos prohibidos en memoria.");
                updateTrainersWithScaledLearnsets(handler, rawMap);
            }
        } catch (Exception e) {
            System.err.println("Error sanitizing learnsets: " + e.getMessage());
            e.printStackTrace();
        }
    }

    public static void applyEarlyGameProtection(String targetRom, int maxEarlyPokemon, long seed) {
        try {
            RomHandler handler = PokeOmniInspector.getHandlerForRom(targetRom);
            if (handler == null || !handler.loadRom(targetRom)) return;
            PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            applyEarlyGameProtectionInternal(handler, maxEarlyPokemon, seed);
            safeSaveRomFile(handler, targetRom, seed);
        } catch (Exception e) {
            e.printStackTrace();
        }
    }

    public static void applyEarlyGameProtectionInternal(RomHandler handler, int maxEarlyPokemon, long seed) {
        try {
            List trainers = handler.getTrainers();
            if (trainers == null || trainers.isEmpty()) {
                return;
            }

            int gym1MaxLevel = -1;
            for (Object oTr : trainers) {
                if (oTr instanceof com.dabomstew.pkrandom.pokemon.Trainer) {
                    com.dabomstew.pkrandom.pokemon.Trainer tr = (com.dabomstew.pkrandom.pokemon.Trainer) oTr;
                    if (tr.tag != null && tr.tag.toUpperCase().contains("GYM1")) {
                        if (tr.pokemon != null) {
                            for (Object oTp : tr.pokemon) {
                                if (oTp instanceof com.dabomstew.pkrandom.pokemon.TrainerPokemon) {
                                    com.dabomstew.pkrandom.pokemon.TrainerPokemon tp = (com.dabomstew.pkrandom.pokemon.TrainerPokemon) oTp;
                                    if (tp.level > gym1MaxLevel) {
                                        gym1MaxLevel = tp.level;
                                    }
                                }
                            }
                        }
                    }
                }
            }

            int cutoffLevel = (gym1MaxLevel > 0) ? gym1MaxLevel : 18;
            if (handler instanceof com.dabomstew.pkrandom.romhandlers.Gen7RomHandler || cutoffLevel > 22) {
                cutoffLevel = 18;
            }

            int modifiedCount = 0;
            for (Object oTr : trainers) {
                if (oTr instanceof com.dabomstew.pkrandom.pokemon.Trainer) {
                    com.dabomstew.pkrandom.pokemon.Trainer tr = (com.dabomstew.pkrandom.pokemon.Trainer) oTr;
                    if (tr.pokemon == null || tr.pokemon.size() <= 1) {
                        continue;
                    }

                    if (tr.tag != null) {
                        String upperTag = tr.tag.toUpperCase();
                        if (upperTag.contains("GYM2") || upperTag.contains("GYM3") || upperTag.contains("GYM4") ||
                            upperTag.contains("GYM5") || upperTag.contains("GYM6") || upperTag.contains("GYM7") ||
                            upperTag.contains("GYM8") || upperTag.contains("GYM9") || upperTag.contains("ELITE") ||
                            upperTag.contains("CHAMPION")) {
                            continue;
                        }
                    }

                    int trainerMaxLevel = 0;
                    for (Object oTp : tr.pokemon) {
                        if (oTp instanceof com.dabomstew.pkrandom.pokemon.TrainerPokemon) {
                            com.dabomstew.pkrandom.pokemon.TrainerPokemon tp = (com.dabomstew.pkrandom.pokemon.TrainerPokemon) oTp;
                            if (tp.level > trainerMaxLevel) {
                                trainerMaxLevel = tp.level;
                            }
                        }
                    }

                    if (trainerMaxLevel > 0 && trainerMaxLevel <= cutoffLevel) {
                        int maxAllowed;
                        if (trainerMaxLevel <= 8) {
                            maxAllowed = Math.min(2, maxEarlyPokemon);
                        } else if (trainerMaxLevel <= 13) {
                            maxAllowed = Math.min(3, maxEarlyPokemon);
                        } else {
                            maxAllowed = maxEarlyPokemon;
                        }

                        if (tr.pokemon.size() > maxAllowed) {
                            while (tr.pokemon.size() > maxAllowed) {
                                tr.pokemon.remove(tr.pokemon.size() - 1);
                            }
                            modifiedCount++;
                        }
                    }
                }
            }

            if (modifiedCount > 0) {
                handler.setTrainers(trainers, false);
                System.out.println("STATUS: Proteccion early game aplicada a " + modifiedCount + " entrenadores iniciales (nivel corte: " + cutoffLevel + ").");
            }
        } catch (Exception e) {
            System.err.println("Error applying early game protection: " + e.getMessage());
            e.printStackTrace();
        }
    }

    public static void applySmartLevelScaling(String targetRom, boolean scaleWild, boolean scaleTrainers, long seed) {
        try {
            RomHandler handler = PokeOmniInspector.getHandlerForRom(targetRom);
            if (handler == null || !handler.loadRom(targetRom)) return;
            PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            applySmartLevelScalingInternal(handler, scaleWild, scaleTrainers, seed);
            safeSaveRomFile(handler, targetRom, seed);
        } catch (Exception e) {
            e.printStackTrace();
        }
    }

    public static void applySmartLevelScalingInternal(RomHandler handler, boolean scaleWild, boolean scaleTrainers, long seed) {
        try {
            List<com.dabomstew.pkrandom.pokemon.Pokemon> all = handler.getPokemon();
            if (all == null || all.isEmpty()) return;

            Random rand = new Random(seed ^ 0x987654321L);

            if (scaleWild) {
                boolean timeBased = handler.hasTimeBasedEncounters();
                List encSets = handler.getEncounters(timeBased);
                if (encSets != null && !encSets.isEmpty()) {
                    for (Object oSet : encSets) {
                        if (oSet instanceof com.dabomstew.pkrandom.pokemon.EncounterSet) {
                            com.dabomstew.pkrandom.pokemon.EncounterSet es = (com.dabomstew.pkrandom.pokemon.EncounterSet) oSet;
                            if (es.encounters != null) {
                                for (Object oEnc : es.encounters) {
                                    if (oEnc instanceof com.dabomstew.pkrandom.pokemon.Encounter) {
                                        com.dabomstew.pkrandom.pokemon.Encounter enc = (com.dabomstew.pkrandom.pokemon.Encounter) oEnc;
                                        int lvl = Math.max(enc.level, enc.maxLevel);
                                        if (enc.pokemon != null) {
                                            com.dabomstew.pkrandom.pokemon.Pokemon rep = getAppropriatePokemonForLevel(enc.pokemon, lvl, handler, all, rand);
                                            if (rep != null && rep != enc.pokemon) {
                                                enc.pokemon = rep;
                                                enc.formeNumber = rep.formeNumber;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    handler.setEncounters(timeBased, encSets);
                }
            }

            if (scaleTrainers) {
                List trainers = handler.getTrainers();
                if (trainers != null && !trainers.isEmpty()) {
                    for (Object oTr : trainers) {
                        if (oTr instanceof com.dabomstew.pkrandom.pokemon.Trainer) {
                            com.dabomstew.pkrandom.pokemon.Trainer tr = (com.dabomstew.pkrandom.pokemon.Trainer) oTr;
                            if (tr.pokemon != null) {
                                for (Object oTp : tr.pokemon) {
                                    if (oTp instanceof com.dabomstew.pkrandom.pokemon.TrainerPokemon) {
                                        com.dabomstew.pkrandom.pokemon.TrainerPokemon tp = (com.dabomstew.pkrandom.pokemon.TrainerPokemon) oTp;
                                        int lvl = tp.level;
                                        if (tp.pokemon != null) {
                                            com.dabomstew.pkrandom.pokemon.Pokemon rep = getAppropriatePokemonForLevel(tp.pokemon, lvl, handler, all, rand);
                                            if (rep != null && rep != tp.pokemon) {
                                                tp.pokemon = rep;
                                                tp.forme = rep.formeNumber;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    handler.setTrainers(trainers, false);
                }
            }

            System.out.println("STATUS: Escala inteligente de nivel aplicada en memoria.");
        } catch (Exception e) {
            System.err.println("Error applying smart level scaling: " + e.getMessage());
            e.printStackTrace();
        }
    }

    public static com.dabomstew.pkrandom.pokemon.Pokemon getEvolutionaryBase(com.dabomstew.pkrandom.pokemon.Pokemon p) {
        if (p == null) return null;
        com.dabomstew.pkrandom.pokemon.Pokemon curr = p;
        int safety = 0;
        while (curr.evolutionsTo != null && !curr.evolutionsTo.isEmpty() && safety++ < 10) {
            com.dabomstew.pkrandom.pokemon.Evolution evo = curr.evolutionsTo.get(0);
            if (evo.from != null && evo.from != curr) {
                curr = evo.from;
            } else {
                break;
            }
        }
        return curr;
    }

    public static int countStages(com.dabomstew.pkrandom.pokemon.Pokemon base) {
        if (base == null) return 1;
        if (base.evolutionsFrom == null || base.evolutionsFrom.isEmpty()) return 1;
        for (com.dabomstew.pkrandom.pokemon.Evolution ev1 : base.evolutionsFrom) {
            if (ev1.to != null && ev1.to.evolutionsFrom != null && !ev1.to.evolutionsFrom.isEmpty()) {
                return 3;
            }
        }
        return 2;
    }

    public static com.dabomstew.pkrandom.pokemon.Pokemon getStage2(com.dabomstew.pkrandom.pokemon.Pokemon base, Random rand) {
        if (base == null || base.evolutionsFrom == null || base.evolutionsFrom.isEmpty()) return base;
        if (base.evolutionsFrom.size() == 1) return base.evolutionsFrom.get(0).to;
        return base.evolutionsFrom.get(rand.nextInt(base.evolutionsFrom.size())).to;
    }

    public static com.dabomstew.pkrandom.pokemon.Pokemon getFinalStage(com.dabomstew.pkrandom.pokemon.Pokemon base, Random rand) {
        if (base == null) return null;
        com.dabomstew.pkrandom.pokemon.Pokemon s2 = getStage2(base, rand);
        if (s2 == null || s2 == base) return base;
        if (s2.evolutionsFrom != null && !s2.evolutionsFrom.isEmpty()) {
            if (s2.evolutionsFrom.size() == 1) return s2.evolutionsFrom.get(0).to;
            return s2.evolutionsFrom.get(rand.nextInt(s2.evolutionsFrom.size())).to;
        }
        return s2;
    }

    public static boolean isPseudoLegendary(com.dabomstew.pkrandom.pokemon.Pokemon p) {
        com.dabomstew.pkrandom.pokemon.Pokemon base = getEvolutionaryBase(p);
        if (base == null) return false;
        int num = base.number;
        return num == 147 || num == 246 || num == 371 || num == 374 || num == 443 
            || num == 633 || num == 704 || num == 782 || num == 885 || num == 996;
    }

    public static com.dabomstew.pkrandom.pokemon.Pokemon pickReplacement(
            com.dabomstew.pkrandom.pokemon.Pokemon orig, int minBst, int maxBst,
            List<com.dabomstew.pkrandom.pokemon.Pokemon> all, Random rand) {
        List<com.dabomstew.pkrandom.pokemon.Pokemon> pool = new ArrayList<>();
        List<com.dabomstew.pkrandom.pokemon.Pokemon> sameType = new ArrayList<>();
        for (com.dabomstew.pkrandom.pokemon.Pokemon p : all) {
            if (p == null || p.name == null || p.name.trim().isEmpty() || p.formeNumber > 0) continue;
            if (p.isLegendary()) continue;
            if (p.megaEvolutionsTo != null && !p.megaEvolutionsTo.isEmpty()) continue;
            int bst = p.bstForPowerLevels();
            if (bst >= minBst && bst <= maxBst) {
                pool.add(p);
                if (p.primaryType != null && orig != null && p.primaryType.equals(orig.primaryType)) {
                    sameType.add(p);
                }
            }
        }
        if (!sameType.isEmpty()) return sameType.get(rand.nextInt(sameType.size()));
        if (!pool.isEmpty()) return pool.get(rand.nextInt(pool.size()));
        return orig;
    }

    public static com.dabomstew.pkrandom.pokemon.Pokemon getAppropriatePokemonForLevel(
            com.dabomstew.pkrandom.pokemon.Pokemon p, int level, RomHandler handler,
            List<com.dabomstew.pkrandom.pokemon.Pokemon> all, Random rand) {
        if (p == null) return p;
        if (p.isLegendary() && level >= 35) {
            return p;
        }
        com.dabomstew.pkrandom.pokemon.Pokemon base = getEvolutionaryBase(p);
        int stages = countStages(base);
        boolean isPseudo = isPseudoLegendary(base);

        com.dabomstew.pkrandom.pokemon.Pokemon res = p;

        if (level < 20) {
            // Early game: only stage 1, or early weak stage 2 (BST <= 420, level >= 15)
            if (stages == 3) {
                res = base;
            } else if (stages == 2) {
                com.dabomstew.pkrandom.pokemon.Pokemon s2 = getStage2(base, rand);
                if (s2 != null && s2.bstForPowerLevels() <= 420 && level >= 15) {
                    res = (p == s2) ? s2 : base;
                } else {
                    res = base;
                }
            } else {
                // Single-stage
                if (res.bstForPowerLevels() > 420) {
                    res = pickReplacement(res, 180, 400, all, rand);
                }
            }
            if (res.bstForPowerLevels() > 420) {
                res = pickReplacement(res, 180, 400, all, rand);
            }
            return res;
        } else if (level < 33) {
            // Early-mid game (e.g. Route 10, lv 20-32):
            // 3-stage lines MUST be stage 2 (Dragonair, Sliggoo, Dewott, Haunter, Herdier, etc.)
            if (stages == 3) {
                res = getStage2(base, rand);
            } else if (stages == 2) {
                com.dabomstew.pkrandom.pokemon.Pokemon s2 = getStage2(base, rand);
                // If stage 2 has high BST (> 460, like Excadrill 508, Gyarados 540, Lucario 525), keep base
                if (s2 != null && s2.bstForPowerLevels() > 460) {
                    res = base;
                } else if (s2 != null) {
                    res = s2;
                }
            } else {
                // Single stage: cap BST at 460
                if (res.bstForPowerLevels() > 460) {
                    res = pickReplacement(res, 300, 450, all, rand);
                }
            }
            // Anti-weak: ensure at least 280 BST at level 20+
            if (res.bstForPowerLevels() < 280) {
                com.dabomstew.pkrandom.pokemon.Pokemon s2 = getStage2(base, rand);
                if (s2 != null && s2.bstForPowerLevels() >= 280 && s2.bstForPowerLevels() <= 460) {
                    res = s2;
                } else {
                    res = pickReplacement(res, 300, 450, all, rand);
                }
            }
            // Strict BST ceiling: never exceed 460 at level 20-32
            if (res.bstForPowerLevels() > 460) {
                res = pickReplacement(res, 300, 450, all, rand);
            }
            return res;
        } else if (level < 48) {
            // Mid-late game (level 33-47):
            // Pseudo-legendaries must still be stage 2!
            if (isPseudo && stages == 3) {
                res = getStage2(base, rand);
            } else if (stages >= 2) {
                res = getFinalStage(base, rand);
            }
            // Anti-weak: at least 380 BST
            if (res.bstForPowerLevels() < 380) {
                res = pickReplacement(res, 400, 540, all, rand);
            }
            // Cap BST at 540 (no pseudos/600 BST before level 48)
            if (res.bstForPowerLevels() > 540) {
                if (isPseudo) {
                    res = getStage2(base, rand);
                } else {
                    res = pickReplacement(res, 440, 540, all, rand);
                }
            }
            return res;
        } else {
            // Endgame / Postgame (level 48+):
            // Everything fully evolved, including pseudo-legendaries
            if (stages >= 2) {
                res = getFinalStage(base, rand);
            }
            // Anti-weak: at least 450 BST
            if (res.bstForPowerLevels() < 450) {
                res = pickReplacement(res, 460, 600, all, rand);
            }
            return res;
        }
    }
    public static com.dabomstew.pkrandom.pokemon.Pokemon getBasePokemonByNumber(RomHandler handler, int dexNum) {
        List<com.dabomstew.pkrandom.pokemon.Pokemon> all = handler.getPokemon();
        if (all != null) {
            for (com.dabomstew.pkrandom.pokemon.Pokemon p : all) {
                if (p != null && p.number == dexNum && p.formeNumber == 0) {
                    if (p.evolutionsFrom == null || p.evolutionsFrom.isEmpty()) {
                        return p;
                    }
                }
            }
            for (com.dabomstew.pkrandom.pokemon.Pokemon p : all) {
                if (p != null && p.number == dexNum && p.formeNumber == 0) {
                    return p;
                }
            }
        }
        return null;
    }

    public static List<com.dabomstew.pkrandom.pokemon.Pokemon> parseCustomStartersAsPokemon(RomHandler handler, String customStartersStr) {
        if (customStartersStr == null || customStartersStr.trim().isEmpty()) return null;
        String[] parts = customStartersStr.split(",");
        List<com.dabomstew.pkrandom.pokemon.Pokemon> list = new ArrayList<>();
        List<com.dabomstew.pkrandom.pokemon.Pokemon> all = handler.getPokemon();
        for (String part : parts) {
            try {
                int num = Integer.parseInt(part.trim());
                com.dabomstew.pkrandom.pokemon.Pokemon match = null;
                if (all != null) {
                    for (com.dabomstew.pkrandom.pokemon.Pokemon p : all) {
                        if (p != null && p.number == num && p.formeNumber == 0) {
                            match = p;
                            break;
                        }
                    }
                }
                if (match != null) list.add(match);
            } catch (Exception ignored) {}
        }
        return list.isEmpty() ? null : list;
    }


    public static Properties settingsToProperties(Settings s) throws Exception {
        Properties props = new Properties();
        for (Field f : Settings.class.getDeclaredFields()) {
            f.setAccessible(true);
            if (Modifier.isStatic(f.getModifiers())) continue;
            Object val = f.get(s);
            if (val != null) {
                if (val instanceof com.dabomstew.pkrandom.pokemon.GenRestrictions || val instanceof com.dabomstew.pkrandom.CustomNamesSet) continue;
                if (val instanceof int[]) {
                    int[] arr = (int[]) val;
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < arr.length; i++) {
                        if (i > 0) sb.append(",");
                        sb.append(arr[i]);
                    }
                    props.setProperty(f.getName(), sb.toString());
                } else {
                    props.setProperty(f.getName(), val.toString());
                }
            }
        }
        return props;
    }

    public static void generateNuzlockeGuide(RomHandler handler, String targetRomPath, File outFile, long seed) throws Exception {
        try (PrintWriter pw = new PrintWriter(new OutputStreamWriter(new FileOutputStream(outFile), "UTF-8"))) {
            String romName = handler.getROMName() != null ? handler.getROMName() : "Pokemon Game";
            String romCode = handler.getROMCode() != null ? handler.getROMCode() : "";
            String timeStr = new SimpleDateFormat("yyyy-MM-dd HH:mm:ss").format(new Date());

            pw.println("================================================================================");
            pw.println("             POKEOMNIVERSE - GUIA DE NUZLOCKE / TRACKER DE AVANCE");
            pw.println("================================================================================");
            pw.println("  Juego: " + romName + (romCode.isEmpty() ? "" : " (" + romCode + ")"));
            pw.println("  Archivo ROM: " + new File(targetRomPath).getName());
            pw.println("  Fecha de Generacion: " + timeStr);
            pw.println("  Semilla (Seed): " + seed);
            pw.println();
            pw.println("--------------------------------------------------------------------------------");
            pw.println("                     1. LEVEL CAPS (LIDERES Y LIGA POKEMON)");
            pw.println("--------------------------------------------------------------------------------");
            pw.println("  Regla Nuzlocke: El nivel de tu equipo no deberia sobrepasar el nivel maximo");
            pw.println("  del siguiente lider de gimnasio o de la Liga antes de entrar al combate.");
            pw.println("  * NOTA: Los niveles mostrados ya tienen aplicado el porcentaje de aumento.");
            pw.println();
            pw.println("  #   Lider / Enfrentamiento                   Nivel Max.   Equipo");
            pw.println("  ------------------------------------------------------------------------------");

            List<com.dabomstew.pkrandom.pokemon.Trainer> allTrainers = handler.getTrainers();
            List<GymLeaderEntry> leaders = new ArrayList<>();
            List<GymLeaderEntry> eliteFour = new ArrayList<>();
            List<GymLeaderEntry> champions = new ArrayList<>();

            if (allTrainers != null) {
                Pattern gymPat = Pattern.compile("(?i)GYM(\\d+)-LEADER");
                Pattern elitePat = Pattern.compile("(?i)ELITE(\\d+)");

                for (com.dabomstew.pkrandom.pokemon.Trainer t : allTrainers) {
                    if (t == null || t.pokemon == null || t.pokemon.isEmpty()) continue;
                    int maxLvl = 0;
                    for (com.dabomstew.pkrandom.pokemon.TrainerPokemon tp : t.pokemon) {
                        if (tp.level > maxLvl) maxLvl = tp.level;
                    }
                    if (maxLvl <= 0) continue;

                    String tag = t.tag != null ? t.tag : "";
                    String name = t.fullDisplayName != null && !t.fullDisplayName.trim().isEmpty() 
                        ? t.fullDisplayName 
                        : (t.name != null ? t.name : "Entrenador");

                    Matcher mGym = gymPat.matcher(tag);
                    if (mGym.find()) {
                        int gNum = Integer.parseInt(mGym.group(1));
                        leaders.add(new GymLeaderEntry(gNum, name, maxLvl, t.pokemon.size(), "GYM"));
                        continue;
                    }

                    Matcher mElite = elitePat.matcher(tag);
                    if (mElite.find()) {
                        int eNum = Integer.parseInt(mElite.group(1));
                        eliteFour.add(new GymLeaderEntry(eNum, name, maxLvl, t.pokemon.size(), "ELITE"));
                        continue;
                    }

                    if (tag.toUpperCase().contains("CHAMPION")) {
                        champions.add(new GymLeaderEntry(1, name, maxLvl, t.pokemon.size(), "CHAMPION"));
                        continue;
                    }

                    // Fallback for Alola (Gen 7) trial captains & kahunas
                    if (tag.contains("-STRONG") || tag.contains("-LEADER") || t.isBoss()) {
                        if (!tag.contains("RIVAL") && !tag.contains("FRIEND")) {
                            leaders.add(new GymLeaderEntry(leaders.size() + 1, name, maxLvl, t.pokemon.size(), "BOSS"));
                        }
                    }
                }
            }

            // Sort Gym Leaders by gym number
            Collections.sort(leaders, new Comparator<GymLeaderEntry>() {
                public int compare(GymLeaderEntry a, GymLeaderEntry b) {
                    return Integer.compare(a.order, b.order);
                }
            });

            // Deduplicate gym leaders if duplicate tags exist
            Map<Integer, GymLeaderEntry> uniqueGyms = new LinkedHashMap<>();
            for (GymLeaderEntry gle : leaders) {
                if (!uniqueGyms.containsKey(gle.order) || gle.maxLevel > uniqueGyms.get(gle.order).maxLevel) {
                    uniqueGyms.put(gle.order, gle);
                }
            }

            for (GymLeaderEntry gle : uniqueGyms.values()) {
                String prefix = String.format("%02d", gle.order);
                pw.println(String.format("  %-4s %-40s Nivel %-4d (%d Pokemon)", prefix, gle.name, gle.maxLevel, gle.teamSize));
            }

            if (!eliteFour.isEmpty() || !champions.isEmpty()) {
                pw.println("  ------------------------------------------------------------------------------");
            }

            // Sort Elite Four
            Collections.sort(eliteFour, new Comparator<GymLeaderEntry>() {
                public int compare(GymLeaderEntry a, GymLeaderEntry b) {
                    return Integer.compare(a.order, b.order);
                }
            });

            Map<Integer, GymLeaderEntry> uniqueElite = new LinkedHashMap<>();
            for (GymLeaderEntry ele : eliteFour) {
                if (!uniqueElite.containsKey(ele.order) || ele.maxLevel > uniqueElite.get(ele.order).maxLevel) {
                    uniqueElite.put(ele.order, ele);
                }
            }

            for (GymLeaderEntry ele : uniqueElite.values()) {
                String prefix = "E" + ele.order;
                pw.println(String.format("  %-4s %-40s Nivel %-4d (%d Pokemon)", prefix, ele.name, ele.maxLevel, ele.teamSize));
            }

            if (!champions.isEmpty()) {
                pw.println("  ------------------------------------------------------------------------------");
                for (GymLeaderEntry cle : champions) {
                    pw.println(String.format("  %-4s %-40s Nivel %-4d (%d Pokemon)", "CH", cle.name, cle.maxLevel, cle.teamSize));
                }
            }

            pw.println("  ==============================================================================");
            pw.println();
            pw.println("--------------------------------------------------------------------------------");
            pw.println("                  2. TRACKER DE RUTAS Y AREAS ATRAPABLES (1er Encuentro)");
            pw.println("--------------------------------------------------------------------------------");
            pw.println("  Instrucciones: Marca con [X] en cada casilla cuando hayas capturado tu primer");
            pw.println("  encuentro valido de la zona. Si el Pokemon huye o muere, anotalo como [F] (Fallo).");
            pw.println();

            boolean timeBased = handler.hasTimeBasedEncounters();
            List<com.dabomstew.pkrandom.pokemon.EncounterSet> encSets = handler.getEncounters(timeBased);
            Set<String> uniqueRoutes = new LinkedHashSet<String>();
            if (encSets != null) {
                for (com.dabomstew.pkrandom.pokemon.EncounterSet es : encSets) {
                    if (es != null && es.displayName != null && !es.displayName.trim().isEmpty()) {
                        if (es.encounters != null && !es.encounters.isEmpty()) {
                            String cleaned = cleanRouteName(es.displayName);
                            if (!cleaned.isEmpty()) {
                                uniqueRoutes.add(cleaned);
                            }
                        }
                    }
                }
            }

            pw.println(String.format("  [00] [ ] %-38s Capturado: ________________________", "Pokemon Inicial (Starter)"));

            int routeIndex = 1;
            for (String rName : uniqueRoutes) {
                pw.println(String.format("  [%02d] [ ] %-38s Capturado: ________________________", routeIndex++, rName));
            }

            pw.println();
            pw.println("================================================================================");
            pw.println("               FIN DE LA GUIA - ¡BUENA SUERTE EN TU LOCKELAND!");
            pw.println("================================================================================");
        }
    }

    public static void generateEvolutionGuide(RomHandler handler, String targetRomPath, File outFile, long seed,
            Set<com.dabomstew.pkrandom.pokemon.EvolutionUpdate> impUpdates,
            Set<com.dabomstew.pkrandom.pokemon.EvolutionUpdate> easyUpdates,
            Set<com.dabomstew.pkrandom.pokemon.EvolutionUpdate> timeUpdates) throws Exception {
        try (PrintWriter pw = new PrintWriter(new OutputStreamWriter(new FileOutputStream(outFile), "UTF-8"))) {
            String romName = handler.getROMName() != null ? handler.getROMName() : "Pokemon Game";
            String romCode = handler.getROMCode() != null ? handler.getROMCode() : "";
            String timeStr = new SimpleDateFormat("yyyy-MM-dd HH:mm:ss").format(new Date());

            pw.println("================================================================================");
            pw.println("          POKEOMNIVERSE - GUIA DE EVOLUCIONES MODIFICADAS Y REGLAS");
            pw.println("================================================================================");
            pw.println("  Juego: " + romName + (romCode.isEmpty() ? "" : " (" + romCode + ")"));
            pw.println("  Archivo ROM: " + new File(targetRomPath).getName());
            pw.println("  Fecha de Generacion: " + timeStr);
            pw.println();
            pw.println("  Esta guia detalla todos los metodos de evolucion modificados en esta partida");
            pw.println("  para permitirte evolucionar cualquier Pokemon en solitario sin depender de");
            pw.println("  intercambios externos ni de condiciones imposibles.");
            pw.println();
            pw.println("--------------------------------------------------------------------------------");
            pw.println("                   1. RESUMEN DE REGLAS GENERALES APLICADAS");
            pw.println("--------------------------------------------------------------------------------");
            pw.println("  * Intercambio Simple (Haunter, Kadabra, Machoke, Graveler, Boldore, etc.):");
            pw.println("    -> Ahora evolucionan al alcanzar el Nivel 36-37.");
            pw.println();
            pw.println("  * Intercambio con Objeto (Onix, Scyther, Seadra, Slowpoke, Poliwhirl, etc.):");
            pw.println("    -> Se evoluciona equipando el objeto y subiendo 1 nivel (a cualquier hora)");
            pw.println("       o utilizando el objeto directamente como piedra evolutiva segun la edicion.");
            pw.println();
            pw.println("  * Intercambio Especial (Karrablast <-> Shelmet):");
            pw.println("    -> Ahora evolucionan subiendo de nivel con el otro en el equipo (o nivel 36+).");
            pw.println();
            pw.println("  * Evoluciones por Momento del Dia (Eevee, etc.):");
            pw.println("    -> Si las evoluciones faciles estan activadas, Piedra Solar -> Espeon,");
            pw.println("       Piedra Lunar -> Umbreon.");
            pw.println();
            pw.println("  * Niveles Altos Condensados (Hydreigon, Volcarona, Rufflet, Vullaby, etc.):");
            pw.println("    -> Si estan activadas las evoluciones faciles, los niveles superiores a 40");
            pw.println("       se han reducido a un nivel accesible (~Nivel 40).");
            pw.println();
            if (evoRareToLevel) {
                pw.println("  * Condiciones raras (movimiento, otro Pokemon, objeto equipado, lugar, belleza...):");
                pw.println("    -> Ahora evolucionan por nivel. Si eso taparia otra rama (Eevee, Slowpoke...),");
                pw.println("       se usa una piedra evolutiva libre.");
                pw.println();
            }
            if (evoHappinessToo) {
                pw.println("  * Amistad (Golbat, Riolu, Budew, Chansey...):");
                pw.println("    -> Siguen evolucionando por amistad y ademas por nivel, segun su fuerza.");
                pw.println();
            }
            pw.println("--------------------------------------------------------------------------------");
            pw.println("                   2. LISTADO DETALLADO DE POKEMON Y METODOS");
            pw.println("--------------------------------------------------------------------------------");
            pw.println("  Pokemon Base          -->  Evolucion             Nuevo Metodo / Requisito");
            pw.println("  ------------------------------------------------------------------------------");

            Map<String, String> evoMap = new TreeMap<>(String.CASE_INSENSITIVE_ORDER);

            if (impUpdates != null) {
                for (com.dabomstew.pkrandom.pokemon.EvolutionUpdate eu : impUpdates) {
                    if (eu != null) evoMap.put(eu.toString(), eu.toString());
                }
            }
            if (easyUpdates != null) {
                for (com.dabomstew.pkrandom.pokemon.EvolutionUpdate eu : easyUpdates) {
                    if (eu != null) evoMap.put(eu.toString(), eu.toString());
                }
            }
            if (timeUpdates != null) {
                for (com.dabomstew.pkrandom.pokemon.EvolutionUpdate eu : timeUpdates) {
                    if (eu != null) evoMap.put(eu.toString(), eu.toString());
                }
            }

            List<com.dabomstew.pkrandom.pokemon.Pokemon> pokes = handler.getPokemon();
            String[] itemNames = handler.getItemNames();

            if (pokes != null) {
                for (com.dabomstew.pkrandom.pokemon.Pokemon p : pokes) {
                    if (p == null || p.evolutionsFrom == null) continue;
                    for (com.dabomstew.pkrandom.pokemon.Evolution ev : p.evolutionsFrom) {
                        if (ev == null || ev.to == null) continue;
                        String desc = describeEvolution(p, ev, itemNames);
                        if (desc != null && !desc.isEmpty()) {
                            String key = p.name + " -> " + ev.to.name;
                            if (!evoMap.containsKey(key)) {
                                evoMap.put(key, desc);
                            }
                        }
                    }
                }
            }

            for (Map.Entry<String, String> extra : extraEvoGuide.entrySet()) {
                // Quita la linea anterior de ZX para la misma pareja, que ya no es valida.
                String[] pair = extra.getKey().toLowerCase().split(" -> ");
                if (pair.length == 2) {
                    evoMap.values().removeIf(v -> {
                        String lv = v.toLowerCase();
                        return lv.contains(pair[0]) && lv.contains(pair[1]);
                    });
                }
                evoMap.put(extra.getKey(), extra.getValue());
            }

            for (String line : evoMap.values()) {
                pw.println("  " + line);
            }

            pw.println();
            pw.println("================================================================================");
            pw.println("                          FIN DE LA GUIA DE EVOLUCIONES");
            pw.println("================================================================================");
        }
    }

    private static String describeEvolution(com.dabomstew.pkrandom.pokemon.Pokemon p, com.dabomstew.pkrandom.pokemon.Evolution ev, String[] itemNames) {
        if (ev == null || ev.to == null) return null;
        String fromName = p.name;
        String toName = ev.to.name;

        if (isFormerTradePokemon(fromName) && ev.type == com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL) {
            int lvl = ev.extraInfo > 0 ? ev.extraInfo : (ev.level > 0 ? ev.level : 37);
            return String.format("%-21s -->  %-20s Subir al Nivel %d", fromName, toName, lvl);
        }

        if (ev.type == com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL_ITEM_DAY || ev.type == com.dabomstew.pkrandom.pokemon.EvolutionType.LEVEL_ITEM_NIGHT) {
            String iName = getItemFriendlyName(ev.extraInfo, itemNames);
            if (isTradeItemEvolution(fromName, toName)) {
                return String.format("%-21s -->  %-20s Subir 1 nivel llevando %s", fromName, toName, iName);
            }
        }

        if (ev.type == com.dabomstew.pkrandom.pokemon.EvolutionType.STONE || ev.type == com.dabomstew.pkrandom.pokemon.EvolutionType.TRADE_ITEM) {
            if (isTradeItemEvolution(fromName, toName)) {
                String iName = getItemFriendlyName(ev.extraInfo, itemNames);
                return String.format("%-21s -->  %-20s Usar %s como piedra evolutiva", fromName, toName, iName);
            }
            if (fromName.equalsIgnoreCase("Eevee") && (toName.equalsIgnoreCase("Espeon") || toName.equalsIgnoreCase("Umbreon"))) {
                String iName = getItemFriendlyName(ev.extraInfo, itemNames);
                return String.format("%-21s -->  %-20s Usar %s", fromName, toName, iName);
            }
        }

        if (fromName.equalsIgnoreCase("Karrablast") || fromName.equalsIgnoreCase("Shelmet")) {
            return String.format("%-21s -->  %-20s Subir nivel con contraparte en equipo (o nivel 36+)", fromName, toName);
        }

        return null;
    }

    public static boolean isSpanishRom(RomHandler handler) {
        if (handler == null) return true;
        try {
            String code = handler.getROMCode();
            if (code != null && (code.endsWith("S") || code.endsWith("s"))) return true;
            String name = handler.getROMName();
            if (name != null) {
                String lower = name.toLowerCase();
                if (lower.contains("spa") || lower.contains("spanish") || lower.contains("edicion") || lower.contains("blanco") || lower.contains("negro")) return true;
            }
        } catch (Exception ignored) {}
        return true;
    }

    public static void applyAnyPokemonTradesInternal(RomHandler handler, String targetRom, File logFile, long seed) {
        if (handler == null) return;
        try {
            List<com.dabomstew.pkrandom.pokemon.IngameTrade> trades = handler.getIngameTrades();
            if (trades == null || trades.isEmpty()) {
                System.out.println("STATUS: No se encontraron intercambios in-game en la ROM.");
                return;
            }
            // Gen 4/5: parche de scripts. Gen 6: especie pedida 0 (comodin nativo). Gen 7: igual, experimental.
            int patched = PokeOmniTradePatcher.patch(handler);
            String summary;
            if (patched < 0) {
                summary = "Intercambio prodigioso no disponible para esta generacion: los intercambios se mantienen normales.";
                System.err.println("WARN: " + summary);
            } else {
                summary = "Intercambio prodigioso: " + patched + " de " + trades.size() + " intercambios aceptan cualquier Pokemon del equipo.";
                System.out.println("STATUS: " + summary);
            }
            if (logFile != null && logFile.exists()) {
                try (PrintWriter pw = new PrintWriter(new OutputStreamWriter(new FileOutputStream(logFile, true), StandardCharsets.UTF_8))) {
                    pw.println();
                    pw.println("--In-Game Trades (Intercambio Prodigioso: aceptan cualquier Pokemon)--");
                    pw.println(summary);
                    for (com.dabomstew.pkrandom.pokemon.IngameTrade t : trades) {
                        String nick = t.nickname != null ? t.nickname : "";
                        String given = t.givenPokemon != null ? t.givenPokemon.fullName() : "Desconocido";
                        String req = t.requestedPokemon != null ? t.requestedPokemon.fullName() : "?";
                        pw.println("  Intercambio: " + req + " (o cualquiera, si se ha parcheado) -> " + nick + " (" + given + ")");
                    }
                    pw.println();
                } catch (Exception ignored) {}
            }
        } catch (Exception e) {
            System.err.println("WARN: Error in applyAnyPokemonTradesInternal: " + e.getMessage());
            e.printStackTrace();
        }
    }

    private static boolean isFormerTradePokemon(String name) {
        if (name == null) return false;
        String n = name.toLowerCase();
        return n.equals("kadabra") || n.equals("machoke") || n.equals("graveler") || n.equals("haunter")
            || n.equals("boldore") || n.equals("gurdurr") || n.equals("phantump") || n.equals("pumpkaboo");
    }

    private static boolean isTradeItemEvolution(String from, String to) {
        String f = from.toLowerCase();
        String t = to.toLowerCase();
        return (f.equals("poliwhirl") && t.equals("politoed"))
            || (f.equals("slowpoke") && t.equals("slowking"))
            || (f.equals("onix") && t.equals("steelix"))
            || (f.equals("scyther") && t.equals("scizor"))
            || (f.equals("seadra") && t.equals("kingdra"))
            || (f.equals("porygon") && t.equals("porygon2"))
            || (f.equals("porygon2") && t.equals("porygon-z"))
            || (f.equals("feebas") && t.equals("milotic"))
            || (f.equals("dusclops") && t.equals("dusknoir"))
            || (f.equals("clamperl") && (t.equals("huntail") || t.equals("gorebyss")))
            || (f.equals("rhydon") && t.equals("rhyperior"))
            || (f.equals("electabuzz") && t.equals("electivire"))
            || (f.equals("magmar") && t.equals("magmortar"))
            || (f.equals("spritzee") && t.equals("aromatisse"))
            || (f.equals("swirlix") && t.equals("slurpuff"));
    }

    private static String getItemFriendlyName(int itemId, String[] itemNames) {
        switch (itemId) {
            case 80: return "Piedra Solar (Sun Stone)";
            case 81: return "Piedra Lunar (Moon Stone)";
            case 82: return "Piedra Fuego (Fire Stone)";
            case 83: return "Piedra Trueno (Thunder Stone)";
            case 84: return "Piedra Agua (Water Stone)";
            case 85: return "Piedra Hoja (Leaf Stone)";
            case 221: return "Roca del Rey (King's Rock)";
            case 226: return "Diente Marino (Deep Sea Tooth)";
            case 227: return "Escama Marina (Deep Sea Scale)";
            case 233: return "Revestimiento Metalico (Metal Coat)";
            case 235: return "Escama Dragon (Dragon Scale)";
            case 252: return "Mejora (Up-Grade)";
            case 321: return "Protector";
            case 322: return "Electrizador (Electirizer)";
            case 323: return "Magmatizador (Magmarizer)";
            case 324: return "Disco Extrano (Dubious Disc)";
            case 325: return "Tela Terrible (Reaper Cloth)";
            case 537: return "Escama Bella (Prism Scale)";
            case 646: return "Dulce de Nata (Whipped Dream)";
            case 647: return "Saquito Fragante (Sachet)";
            case 649: return "Saquito Fragante (Sachet)";
            case 650: return "Dulce de Nata (Whipped Dream)";
            default:
                if (itemNames != null && itemId >= 0 && itemId < itemNames.length && itemNames[itemId] != null) {
                    return itemNames[itemId];
                }
                return "Objeto #" + itemId;
        }
    }

    public static String cleanRouteName(String raw) {
        if (raw == null) return "";
        String s = raw.trim();
        s = s.replaceAll("(?i)\\s+(Ceiling Encounter.*|Sky Encounter.*|Inside.*Encounter.*|Outside.*Encounter.*|Rustling Bush.*|Trash Can.*|Bridge Shadows.*|Water Shadows.*|Ambush.*|Shaking Trees.*|Headbutt.*|Bug Catching.*|Underwater.*|Puddle.*|Swamp.*|Dark Grass.*|Normal Grass.*|Rough Terrain(/Tall Grass)?|Tall Grass|Grass/Cave|Yellow Flowers|Red Flowers|Purple Flowers|Pink Flowers|Flowers|Common Horde|Uncommon Horde|Rare Horde|Horde|Surf(ing)?|Rock Smash|Old Rod|Good Rod|Super Rod|Fish(ing)?).*$", "");
        s = s.replaceAll("(?i)\\s+(Outside|Inside)\\s*\\d+.*$", "");
        s = s.replaceAll("(?i)\\s*\\((Morning|Day|Night|Spring|Summer|Autumn|Fall|Winter|Standard|Special|Floor\\s*\\d+|B\\d+F?|\\d+F|Room\\s*\\d+|Area\\s*\\d+|Zone\\s*\\d+).*?\\)", "");
        s = s.replaceAll("[\\s\\-_]+$", "");
        return s.trim();
    }

    public static class GymLeaderEntry {
        public int order;
        public String name;
        public int maxLevel;
        public int teamSize;
        public String category;

        public GymLeaderEntry(int order, String name, int maxLevel, int teamSize, String category) {
            this.order = order;
            this.name = name;
            this.maxLevel = maxLevel;
            this.teamSize = teamSize;
            this.category = category;
        }
    }
}
