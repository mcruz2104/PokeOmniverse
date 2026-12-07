import com.dabomstew.pkrandom.romhandlers.*;
import com.dabomstew.pkrandom.pokemon.*;
import com.dabomstew.pkrandom.FileFunctions;

import java.io.*;
import java.lang.reflect.*;
import java.util.*;
import java.util.regex.*;

public class PokeOmniRomEditor {

    static class SpeciesPatch {
        int speciesId = 0;
        int ability1 = -1;
        int ability2 = -1;
        int abilityHidden = -1;
        List<MoveLearnt> learnset = null; // null if not modified
    }

    static class ShopPatch {
        int id;
        List<Integer> items = new ArrayList<Integer>();
    }

    static class PricePatch {
        int id;
        int buyPrice;
    }

    static class StaticPatch {
        int slotId;
        boolean isStarter;
        int starterIndex;
        int speciesId;
        int level;
        int forme;
    }

    static class FieldItemPatch {
        int slotId;
        int itemId;
    }

    public static void main(String[] args) {
        if (args.length < 1) {
            System.err.println("Usage: java -cp PokeRandoZX.jar;. PokeOmniRomEditor <patch-pokemon|patch-shops|patch-statics> <source_rom> <target_rom> <json_patches_file>");
            System.exit(1);
        }

        String action = args[0];
        if (!"patch-pokemon".equals(action) && !"patch-shops".equals(action) && !"patch-statics".equals(action) && !"patch-field-items".equals(action)) {
            System.err.println("{\"success\": false, \"error\": \"Unknown action: " + action + "\"}");
            System.exit(1);
        }

        if (args.length < 4) {
            System.err.println("{\"success\": false, \"error\": \"Missing arguments for " + action + "\"}");
            System.exit(1);
        }

        String sourceRom = args[1];
        String targetRom = args[2];
        String patchesFile = args[3];

        PrintStream originalOut = System.out;
        PrintStream originalErr = System.err;

        if ("patch-pokemon".equals(action)) {
            handlePatchPokemon(sourceRom, targetRom, patchesFile, originalOut, originalErr);
        } else if ("patch-shops".equals(action)) {
            handlePatchShops(sourceRom, targetRom, patchesFile, originalOut, originalErr);
        } else if ("patch-statics".equals(action)) {
            handlePatchStatics(sourceRom, targetRom, patchesFile, originalOut, originalErr);
        } else if ("patch-field-items".equals(action)) {
            handlePatchFieldItems(sourceRom, targetRom, patchesFile, originalOut, originalErr);
        }
    }

    private static void handlePatchPokemon(String sourceRom, String targetRom, String patchesFile, PrintStream originalOut, PrintStream originalErr) {
        try {
            File src = new File(sourceRom);
            if (!src.exists()) {
                System.out.println("{\"success\": false, \"error\": \"Source ROM not found: " + escapeJson(sourceRom) + "\"}");
                System.exit(2);
            }

            File patchF = new File(patchesFile);
            if (!patchF.exists()) {
                System.out.println("{\"success\": false, \"error\": \"Patches file not found: " + escapeJson(patchesFile) + "\"}");
                System.exit(3);
            }

            // Read patches
            String jsonContent = readFile(patchF);
            List<SpeciesPatch> patches = parsePatches(jsonContent);

            if (patches.isEmpty()) {
                System.out.println("{\"success\": false, \"error\": \"No valid patches found in payload\"}");
                System.exit(4);
            }

            // Temporarily suppress stdout/stderr noise from ROM unpackers
            PrintStream nullStream = new PrintStream(new OutputStream() {
                public void write(int b) {}
                public void write(byte[] b, int off, int len) {}
            });
            System.setOut(nullStream);
            System.setErr(nullStream);

            RomHandler handler = PokeOmniInspector.getHandlerForRom(sourceRom);
            if (handler == null) {
                System.setOut(originalOut);
                System.setErr(originalErr);
                System.out.println("{\"success\": false, \"error\": \"Could not find suitable handler for ROM\"}");
                System.exit(5);
            }

            boolean loaded = handler.loadRom(sourceRom);

            if (loaded) PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            System.setOut(originalOut);
            System.setErr(originalErr);

            if (!loaded) {
                System.out.println("{\"success\": false, \"error\": \"Failed to load ROM\"}");
                System.exit(6);
            }

            // Apply patches
            List<Pokemon> allPokemon = handler.getPokemon();
            Map<Integer, List<MoveLearnt>> movesLearnt = handler.getMovesLearnt();
            if (movesLearnt == null) {
                movesLearnt = new HashMap<Integer, List<MoveLearnt>>();
            }

            int patchedCount = 0;
            for (SpeciesPatch patch : patches) {
                boolean speciesFound = false;

                if (allPokemon != null) {
                    for (Pokemon p : allPokemon) {
                        if (p != null && p.number == patch.speciesId) {
                            speciesFound = true;
                            if (patch.ability1 >= 0) p.ability1 = patch.ability1;
                            if (patch.ability2 >= 0) p.ability2 = patch.ability2;
                            if (patch.abilityHidden >= 0) p.ability3 = patch.abilityHidden;
                        }
                    }
                }

                if (patch.learnset != null) {
                    movesLearnt.put(patch.speciesId, patch.learnset);
                    speciesFound = true;
                }

                if (speciesFound) {
                    patchedCount++;
                }
            }

            handler.setMovesLearnt(movesLearnt);

            // Temporarily suppress packing stdout/stderr noise
            System.setOut(nullStream);
            System.setErr(nullStream);

            // Save ROM
            boolean saved = handler.saveRomFile(targetRom, extractOriginalSeed(sourceRom));

            // Restore pure stdout
            System.setOut(originalOut);
            System.setErr(originalErr);

            if (saved && new File(targetRom).exists()) {
                System.out.println("{\"success\": true, \"patched_count\": " + patchedCount + ", \"target_rom\": \"" + escapeJson(targetRom) + "\"}");
                System.exit(0);
            } else {
                System.out.println("{\"success\": false, \"error\": \"RomHandler failed to save output ROM file\"}");
                System.exit(7);
            }

        } catch (Exception ex) {
            System.setOut(originalOut);
            System.setErr(originalErr);
            StringWriter sw = new StringWriter();
            ex.printStackTrace(new PrintWriter(sw));
            System.out.println("{\"success\": false, \"error\": \"" + escapeJson(ex.getMessage() != null ? ex.getMessage() : ex.toString()) + "\"}");
            System.exit(10);
        }
    }

    private static String readFile(File f) throws IOException {
        StringBuilder sb = new StringBuilder();
        try (BufferedReader br = new BufferedReader(new InputStreamReader(new FileInputStream(f), "UTF-8"))) {
            String line;
            while ((line = br.readLine()) != null) {
                sb.append(line).append("\n");
            }
        }
        return sb.toString();
    }

    private static List<SpeciesPatch> parsePatches(String json) {
        List<SpeciesPatch> list = new ArrayList<SpeciesPatch>();
        // Match each JSON object inside array: { ... }
        // We look for "species_id"\s*:\s*(\d+)
        Pattern objPattern = Pattern.compile("\\{[^\\{\\}]*(?:\"learnset\"\\s*:\\s*\\[[^\\]]*\\][^\\{\\}]*)?\\}", Pattern.DOTALL);
        Matcher m = objPattern.matcher(json);
        while (m.find()) {
            String objStr = m.group();
            SpeciesPatch p = new SpeciesPatch();

            Matcher idM = Pattern.compile("\"species_id\"\\s*:\\s*(\\d+)").matcher(objStr);
            if (!idM.find()) continue;
            p.speciesId = Integer.parseInt(idM.group(1));

            Matcher ab1M = Pattern.compile("\"ability1\"\\s*:\\s*(\\d+)").matcher(objStr);
            if (ab1M.find()) p.ability1 = Integer.parseInt(ab1M.group(1));

            Matcher ab2M = Pattern.compile("\"ability2\"\\s*:\\s*(\\d+)").matcher(objStr);
            if (ab2M.find()) p.ability2 = Integer.parseInt(ab2M.group(1));

            Matcher abHM = Pattern.compile("\"ability_hidden\"\\s*:\\s*(\\d+)").matcher(objStr);
            if (abHM.find()) p.abilityHidden = Integer.parseInt(abHM.group(1));

            Matcher lsM = Pattern.compile("\"learnset\"\\s*:\\s*\\[(.*?)\\]", Pattern.DOTALL).matcher(objStr);
            if (lsM.find()) {
                String movesStr = lsM.group(1);
                List<MoveLearnt> moves = new ArrayList<MoveLearnt>();
                Matcher moveM = Pattern.compile("\\{[^\\{\\}]*\"level\"\\s*:\\s*(\\d+)[^\\{\\}]*\"move_id\"\\s*:\\s*(\\d+)[^\\{\\}]*\\}").matcher(movesStr);
                while (moveM.find()) {
                    MoveLearnt ml = new MoveLearnt();
                    ml.level = Integer.parseInt(moveM.group(1));
                    ml.move = Integer.parseInt(moveM.group(2));
                    moves.add(ml);
                }
                // Also support reverse property order: "move_id": X, "level": Y
                if (moves.isEmpty()) {
                    Matcher moveM2 = Pattern.compile("\\{[^\\{\\}]*\"move_id\"\\s*:\\s*(\\d+)[^\\{\\}]*\"level\"\\s*:\\s*(\\d+)[^\\{\\}]*\\}").matcher(movesStr);
                    while (moveM2.find()) {
                        MoveLearnt ml = new MoveLearnt();
                        ml.move = Integer.parseInt(moveM2.group(1));
                        ml.level = Integer.parseInt(moveM2.group(2));
                        moves.add(ml);
                    }
                }
                p.learnset = moves;
            }

            list.add(p);
        }
        return list;
    }

    private static void handlePatchShops(String sourceRom, String targetRom, String patchesFile, PrintStream originalOut, PrintStream originalErr) {
        try {
            File src = new File(sourceRom);
            if (!src.exists()) {
                System.out.println("{\"success\": false, \"error\": \"Source ROM not found: " + escapeJson(sourceRom) + "\"}");
                System.exit(2);
            }

            File patchF = new File(patchesFile);
            if (!patchF.exists()) {
                System.out.println("{\"success\": false, \"error\": \"Patches file not found: " + escapeJson(patchesFile) + "\"}");
                System.exit(3);
            }

            String jsonContent = readFile(patchF);
            List<ShopPatch> shopPatches = parseShopPatches(jsonContent);
            List<PricePatch> pricePatches = parsePricePatches(jsonContent);
            boolean applyBalanced = jsonContent.contains("\"apply_balanced_prices\": true") || jsonContent.contains("\"apply_balanced_prices\":true");

            if (shopPatches.isEmpty() && pricePatches.isEmpty() && !applyBalanced) {
                System.out.println("{\"success\": false, \"error\": \"No valid shop or price patches found in payload\"}");
                System.exit(4);
            }

            // Suppress stdout/stderr
            PrintStream nullStream = new PrintStream(new OutputStream() {
                public void write(int b) {}
                public void write(byte[] b, int off, int len) {}
            });
            System.setOut(nullStream);
            System.setErr(nullStream);

            RomHandler handler = PokeOmniInspector.getHandlerForRom(sourceRom);
            if (handler == null) {
                System.setOut(originalOut);
                System.setErr(originalErr);
                System.out.println("{\"success\": false, \"error\": \"Could not find suitable handler for ROM\"}");
                System.exit(5);
            }

            boolean loaded = handler.loadRom(sourceRom);

            if (loaded) PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            System.setOut(originalOut);
            System.setErr(originalErr);

            if (!loaded) {
                System.out.println("{\"success\": false, \"error\": \"Failed to load ROM\"}");
                System.exit(6);
            }

            // 1. Update shop inventories
            int shopsUpdated = 0;
            if (!shopPatches.isEmpty()) {
                if (handler instanceof Gen6RomHandler) {
                    try {
                        Gen6RomHandler g6 = (Gen6RomHandler) handler;
                        Field reField = Gen6RomHandler.class.getDeclaredField("romEntry");
                        reField.setAccessible(true);
                        Object romEntry = reField.get(g6);

                        Field codeField = Gen6RomHandler.class.getDeclaredField("code");
                        codeField.setAccessible(true);
                        byte[] code = (byte[]) codeField.get(g6);

                        Method getShopItemsOffset = Gen6RomHandler.class.getDeclaredMethod("getShopItemsOffset");
                        getShopItemsOffset.setAccessible(true);
                        int baseOffset = (Integer) getShopItemsOffset.invoke(g6);

                        Class<?> reClass = romEntry.getClass();
                        Field arrayEntriesField = reClass.getDeclaredField("arrayEntries");
                        arrayEntriesField.setAccessible(true);
                        Map<String, int[]> arrayEntries = (Map<String, int[]>) arrayEntriesField.get(romEntry);
                        int[] shopItemSizes = arrayEntries.get("ShopItemSizes");

                        Map<Integer, ShopPatch> patchMap = new HashMap<Integer, ShopPatch>();
                        for (ShopPatch sp : shopPatches) {
                            patchMap.put(sp.id, sp);
                        }

                        int curOff = baseOffset;
                        for (int i = 0; i < shopItemSizes.length; i++) {
                            int size = shopItemSizes[i];
                            if (patchMap.containsKey(i)) {
                                ShopPatch sp = patchMap.get(i);
                                for (int j = 0; j < size; j++) {
                                    int itId = (j < sp.items.size()) ? sp.items.get(j) : 0;
                                    FileFunctions.write2ByteInt(code, curOff + j * 2, itId);
                                }
                                shopsUpdated++;
                            }
                            curOff += size * 2;
                        }
                    } catch (Exception ex) {
                        Map<Integer, Shop> currentShops = handler.getShopItems();
                        if (currentShops != null) {
                            for (ShopPatch sp : shopPatches) {
                                Shop s = currentShops.get(sp.id);
                                if (s != null) {
                                    s.items = new ArrayList<Integer>(sp.items);
                                    shopsUpdated++;
                                }
                            }
                            handler.setShopItems(currentShops);
                        }
                    }
                } else {
                    Map<Integer, Shop> currentShops = handler.getShopItems();
                    if (currentShops != null) {
                        for (ShopPatch sp : shopPatches) {
                            Shop s = currentShops.get(sp.id);
                            if (s != null) {
                                s.items = new ArrayList<Integer>(sp.items);
                                shopsUpdated++;
                            }
                        }
                        handler.setShopItems(currentShops);
                    }
                }
            }

            // 2. Apply balanced prices if requested
            if (applyBalanced) {
                handler.setShopPrices();
            }

            // 3. Update individual item prices
            int pricesUpdated = 0;
            if (!pricePatches.isEmpty()) {
                Map<Integer, Integer> customPrices = new HashMap<Integer, Integer>();
                for (PricePatch pp : pricePatches) {
                    customPrices.put(pp.id, pp.buyPrice);
                    pricesUpdated++;
                }
                PokeOmniInspector.setItemPrices(handler, customPrices);
            }

            // Suppress packing stdout/stderr
            System.setOut(nullStream);
            System.setErr(nullStream);

            // Save target ROM
            boolean saved = handler.saveRomFile(targetRom, extractOriginalSeed(sourceRom));

            System.setOut(originalOut);
            System.setErr(originalErr);

            if (saved && new File(targetRom).exists()) {
                System.out.println("{\"success\": true, \"shops_updated\": " + shopsUpdated + ", \"prices_updated\": " + pricesUpdated + ", \"target_rom\": \"" + escapeJson(targetRom) + "\"}");
                System.exit(0);
            } else {
                System.out.println("{\"success\": false, \"error\": \"RomHandler failed to save output ROM file\"}");
                System.exit(7);
            }

        } catch (Exception ex) {
            System.setOut(originalOut);
            System.setErr(originalErr);
            ex.printStackTrace();
            System.out.println("{\"success\": false, \"error\": \"" + escapeJson(ex.getMessage() != null ? ex.getMessage() : ex.toString()) + "\"}");
            System.exit(10);
        }
    }

    private static List<ShopPatch> parseShopPatches(String json) {
        List<ShopPatch> list = new ArrayList<ShopPatch>();
        Pattern p = Pattern.compile("\\{\\s*\"id\"\\s*:\\s*(\\d+)\\s*,\\s*\"items\"\\s*:\\s*\\[(.*?)\\]\\s*\\}", Pattern.DOTALL);
        Matcher m = p.matcher(json);
        while (m.find()) {
            ShopPatch sp = new ShopPatch();
            sp.id = Integer.parseInt(m.group(1));
            String itemsStr = m.group(2).trim();
            if (!itemsStr.isEmpty()) {
                String[] parts = itemsStr.split(",");
                for (String part : parts) {
                    try {
                        sp.items.add(Integer.parseInt(part.trim()));
                    } catch (NumberFormatException ignored) {}
                }
            }
            list.add(sp);
        }
        return list;
    }

    private static List<PricePatch> parsePricePatches(String json) {
        List<PricePatch> list = new ArrayList<PricePatch>();
        Pattern p = Pattern.compile("\\{\\s*\"id\"\\s*:\\s*(\\d+)\\s*,\\s*\"buy_price\"\\s*:\\s*(\\d+)\\s*\\}");
        Matcher m = p.matcher(json);
        while (m.find()) {
            PricePatch pp = new PricePatch();
            pp.id = Integer.parseInt(m.group(1));
            pp.buyPrice = Integer.parseInt(m.group(2));
            list.add(pp);
        }
        return list;
    }

    private static void handlePatchStatics(String sourceRom, String targetRom, String patchesFile, PrintStream originalOut, PrintStream originalErr) {
        try {
            File src = new File(sourceRom);
            if (!src.exists()) {
                System.out.println("{\"success\": false, \"error\": \"Source ROM not found: " + escapeJson(sourceRom) + "\"}");
                System.exit(2);
            }

            File patchF = new File(patchesFile);
            if (!patchF.exists()) {
                System.out.println("{\"success\": false, \"error\": \"Patches file not found: " + escapeJson(patchesFile) + "\"}");
                System.exit(3);
            }

            String jsonContent = readFile(patchF);
            List<StaticPatch> patches = parseStaticPatches(jsonContent);

            if (patches.isEmpty()) {
                System.out.println("{\"success\": false, \"error\": \"No valid static patches found in payload\"}");
                System.exit(4);
            }

            // Suppress stdout/stderr
            PrintStream nullStream = new PrintStream(new OutputStream() {
                public void write(int b) {}
                public void write(byte[] b, int off, int len) {}
            });
            System.setOut(nullStream);
            System.setErr(nullStream);

            RomHandler handler = PokeOmniInspector.getHandlerForRom(sourceRom);
            if (handler == null) {
                System.setOut(originalOut);
                System.setErr(originalErr);
                System.out.println("{\"success\": false, \"error\": \"Could not find suitable handler for ROM\"}");
                System.exit(5);
            }

            boolean loaded = handler.loadRom(sourceRom);

            if (loaded) PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            System.setOut(originalOut);
            System.setErr(originalErr);

            if (!loaded) {
                System.out.println("{\"success\": false, \"error\": \"Failed to load ROM\"}");
                System.exit(6);
            }

            List<Pokemon> allPokemon = handler.getPokemon();
            Map<Integer, Pokemon> pokemonMap = new HashMap<Integer, Pokemon>();
            if (allPokemon != null) {
                for (Pokemon p : allPokemon) {
                    if (p != null) pokemonMap.put(p.number, p);
                }
            }

            int startersUpdated = 0;
            int staticsUpdated = 0;

            List<Pokemon> starters = handler.getStarters();
            List<StaticEncounter> statics = handler.canChangeStaticPokemon() ? handler.getStaticPokemon() : null;

            List<StaticEncounter> validStatics = new ArrayList<StaticEncounter>();
            if (statics != null) {
                for (StaticEncounter se : statics) {
                    if (se != null && se.pkmn != null) {
                        validStatics.add(se);
                    }
                }
            }

            for (StaticPatch sp : patches) {
                if (sp.speciesId <= 0 || !pokemonMap.containsKey(sp.speciesId)) continue;
                Pokemon newPoke = pokemonMap.get(sp.speciesId);

                if (sp.isStarter) {
                    if (starters != null && sp.starterIndex >= 0 && sp.starterIndex < starters.size()) {
                        starters.set(sp.starterIndex, newPoke);
                        startersUpdated++;
                    }
                } else {
                    int staticIdx = sp.starterIndex >= 0 ? sp.starterIndex : (starters != null ? (sp.slotId - starters.size()) : sp.slotId);
                    if (staticIdx >= 0 && staticIdx < validStatics.size()) {
                        StaticEncounter targetSe = validStatics.get(staticIdx);
                        targetSe.pkmn = newPoke;
                        if (sp.level > 0) {
                            targetSe.level = sp.level;
                            targetSe.maxLevel = sp.level;
                        }
                        if (sp.forme >= 0) {
                            targetSe.forme = sp.forme;
                        }
                        if (targetSe.linkedEncounters != null) {
                            for (StaticEncounter linked : targetSe.linkedEncounters) {
                                if (linked != null) {
                                    linked.pkmn = newPoke;
                                    if (sp.level > 0) {
                                        linked.level = sp.level;
                                        linked.maxLevel = sp.level;
                                    }
                                }
                            }
                        }
                        staticsUpdated++;
                    }
                }
            }

            if (startersUpdated > 0 && starters != null) {
                handler.setStarters(starters);
            }

            if (staticsUpdated > 0 && statics != null) {
                // Fix for Gen 6 PokeRandoZX bug: some statics have pkmn == null which crashes setStaticPokemon
                if (handler instanceof Gen6RomHandler) {
                    try {
                        Field pokesField = Gen6RomHandler.class.getDeclaredField("pokes");
                        pokesField.setAccessible(true);
                        Pokemon[] pokes = (Pokemon[]) pokesField.get(handler);

                        Field romEntryField = Gen6RomHandler.class.getDeclaredField("romEntry");
                        romEntryField.setAccessible(true);
                        Object romEntry = romEntryField.get(handler);

                        Method access1600 = romEntry.getClass().getDeclaredMethod("access$1600", romEntry.getClass(), String.class);
                        access1600.setAccessible(true);
                        int staticOffset = (int) access1600.invoke(null, romEntry, "StaticPokemonOffset");

                        Method access1500 = romEntry.getClass().getDeclaredMethod("access$1500", romEntry.getClass(), String.class);
                        access1500.setAccessible(true);
                        String staticPokemonPath = (String) access1500.invoke(null, romEntry, "StaticPokemon");

                        Class<?> cur = handler.getClass();
                        Method readFileMethod = null;
                        while (cur != null) {
                            try { readFileMethod = cur.getDeclaredMethod("readFile", String.class); break; }
                            catch (NoSuchMethodException e) { cur = cur.getSuperclass(); }
                        }
                        if (readFileMethod != null) {
                            readFileMethod.setAccessible(true);
                            byte[] codeBin = (byte[]) readFileMethod.invoke(handler, staticPokemonPath);
                            for (int i = 0; i < statics.size(); i++) {
                                StaticEncounter se = statics.get(i);
                                if (se != null && se.pkmn == null && i < 13) {
                                    int off = staticOffset + i * 12;
                                    int sp = FileFunctions.read2ByteInt(codeBin, off);
                                    if (sp > 0 && sp < pokes.length && pokes[sp] != null) {
                                        se.pkmn = pokes[sp].baseForme != null ? pokes[sp].baseForme : pokes[sp];
                                        se.forme = 0;
                                    }
                                }
                            }
                        }
                    } catch (Exception ignored) {}
                }

                for (StaticEncounter se : statics) {
                    if (se != null) {
                        if (se.pkmn != null && se.pkmn.baseForme != null) {
                            se.pkmn = se.pkmn.baseForme;
                            se.forme = 0;
                        }
                        if (se.pkmn == null) se.pkmn = pokemonMap.get(1);
                        if (se.linkedEncounters != null) {
                            for (StaticEncounter linked : se.linkedEncounters) {
                                if (linked != null) {
                                    if (linked.pkmn != null && linked.pkmn.baseForme != null) {
                                        linked.pkmn = linked.pkmn.baseForme;
                                        linked.forme = 0;
                                    }
                                    if (linked.pkmn == null) linked.pkmn = (se.pkmn != null) ? se.pkmn : pokemonMap.get(1);
                                }
                            }
                        }
                    }
                }
                handler.setStaticPokemon(statics);
            }

            System.setOut(nullStream);
            System.setErr(nullStream);

            boolean saved = handler.saveRomFile(targetRom, extractOriginalSeed(sourceRom));

            System.setOut(originalOut);
            System.setErr(originalErr);

            if (saved && new File(targetRom).exists()) {
                System.out.println("{\"success\": true, \"starters_updated\": " + startersUpdated + ", \"statics_updated\": " + staticsUpdated + ", \"target_rom\": \"" + escapeJson(targetRom) + "\"}");
                System.exit(0);
            } else {
                System.out.println("{\"success\": false, \"error\": \"RomHandler failed to save output ROM file\"}");
                System.exit(7);
            }

        } catch (Exception ex) {
            System.setOut(originalOut);
            System.setErr(originalErr);
            ex.printStackTrace();
            System.out.println("{\"success\": false, \"error\": \"" + escapeJson(ex.getMessage() != null ? ex.getMessage() : ex.toString()) + "\"}");
            System.exit(10);
        }
    }

    private static List<StaticPatch> parseStaticPatches(String json) {
        List<StaticPatch> list = new ArrayList<StaticPatch>();
        Pattern p = Pattern.compile("\\{[^\\{\\}]*\"species_id\"\\s*:\\s*(\\d+)[^\\{\\}]*\\}");
        Matcher m = p.matcher(json);
        while (m.find()) {
            String obj = m.group();
            StaticPatch sp = new StaticPatch();

            Matcher idM = Pattern.compile("\"slot_id\"\\s*:\\s*(\\d+)").matcher(obj);
            if (idM.find()) sp.slotId = Integer.parseInt(idM.group(1));

            Matcher stM = Pattern.compile("\"is_starter\"\\s*:\\s*(true|false)").matcher(obj);
            if (stM.find()) sp.isStarter = Boolean.parseBoolean(stM.group(1));

            Matcher siM = Pattern.compile("\"starter_index\"\\s*:\\s*(-?\\d+)").matcher(obj);
            if (siM.find()) sp.starterIndex = Integer.parseInt(siM.group(1));

            Matcher spM = Pattern.compile("\"species_id\"\\s*:\\s*(\\d+)").matcher(obj);
            if (spM.find()) sp.speciesId = Integer.parseInt(spM.group(1));

            Matcher lvM = Pattern.compile("\"level\"\\s*:\\s*(\\d+)").matcher(obj);
            if (lvM.find()) sp.level = Integer.parseInt(lvM.group(1));

            Matcher foM = Pattern.compile("\"forme\"\\s*:\\s*(\\d+)").matcher(obj);
            if (foM.find()) sp.forme = Integer.parseInt(foM.group(1));

            list.add(sp);
        }
        return list;
    }

    private static void handlePatchFieldItems(String sourceRom, String targetRom, String patchesFile, PrintStream originalOut, PrintStream originalErr) {
        try {
            File src = new File(sourceRom);
            if (!src.exists()) {
                System.out.println("{\"success\": false, \"error\": \"Source ROM not found: " + escapeJson(sourceRom) + "\"}");
                System.exit(2);
            }

            File patchF = new File(patchesFile);
            if (!patchF.exists()) {
                System.out.println("{\"success\": false, \"error\": \"Patches file not found: " + escapeJson(patchesFile) + "\"}");
                System.exit(3);
            }

            String jsonContent = readFile(patchF);
            List<FieldItemPatch> patches = parseFieldItemPatches(jsonContent);

            if (patches.isEmpty()) {
                System.out.println("{\"success\": false, \"error\": \"No valid field item patches found in payload\"}");
                System.exit(4);
            }

            PrintStream nullStream = new PrintStream(new OutputStream() {
                public void write(int b) {}
                public void write(byte[] b, int off, int len) {}
            });
            System.setOut(nullStream);
            System.setErr(nullStream);

            RomHandler handler = PokeOmniInspector.getHandlerForRom(sourceRom);
            if (handler == null) {
                System.setOut(originalOut);
                System.setErr(originalErr);
                System.out.println("{\"success\": false, \"error\": \"Could not find suitable handler for ROM\"}");
                System.exit(5);
            }

            boolean loaded = handler.loadRom(sourceRom);

            if (loaded) PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            if (!loaded) {
                System.setOut(originalOut);
                System.setErr(originalErr);
                System.out.println("{\"success\": false, \"error\": \"Failed to load ROM\"}");
                System.exit(6);
            }

            List<Integer> regItems = handler.getRegularFieldItems();
            int itemsUpdated = 0;
            if (regItems != null) {
                // En Gen 6, getRegularFieldItems incluye la Master Ball del suelo pero setRegularFieldItems se la salta
                // (PokeRandoZX la protege). Si se le pasa la lista tal cual, todo lo que va detrás se desplaza una posición.
                boolean[] locked = new boolean[regItems.size()];
                if (handler instanceof Gen6RomHandler) {
                    for (int i = 0; i < regItems.size(); i++) locked[i] = regItems.get(i) == 1; // Items.masterBall
                }
                for (FieldItemPatch fip : patches) {
                    if (fip.slotId >= 0 && fip.slotId < regItems.size() && !locked[fip.slotId]) {
                        regItems.set(fip.slotId, fip.itemId);
                        itemsUpdated++;
                    }
                }
                List<Integer> toWrite = new ArrayList<Integer>();
                for (int i = 0; i < regItems.size(); i++) if (!locked[i]) toWrite.add(regItems.get(i));
                handler.setRegularFieldItems(toWrite);
            }

            // Save target ROM
            boolean saved = handler.saveRomFile(targetRom, extractOriginalSeed(sourceRom));

            System.setOut(originalOut);
            System.setErr(originalErr);

            if (saved && new File(targetRom).exists()) {
                System.out.println("{\"success\": true, \"items_updated\": " + itemsUpdated + ", \"target_rom\": \"" + escapeJson(targetRom) + "\"}");
                System.exit(0);
            } else {
                System.out.println("{\"success\": false, \"error\": \"RomHandler failed to save output ROM file\"}");
                System.exit(7);
            }

        } catch (Exception ex) {
            System.setOut(originalOut);
            System.setErr(originalErr);
            ex.printStackTrace();
            System.out.println("{\"success\": false, \"error\": \"" + escapeJson(ex.getMessage() != null ? ex.getMessage() : ex.toString()) + "\"}");
            System.exit(10);
        }
    }

    private static List<FieldItemPatch> parseFieldItemPatches(String json) {
        List<FieldItemPatch> list = new ArrayList<FieldItemPatch>();
        Pattern p = Pattern.compile("\\{[^\\{\\}]*\"slot_id\"\\s*:\\s*(\\d+)[^\\{\\}]*\"item_id\"\\s*:\\s*(\\d+)[^\\{\\}]*\\}");
        Matcher m = p.matcher(json);
        while (m.find()) {
            FieldItemPatch fip = new FieldItemPatch();
            fip.slotId = Integer.parseInt(m.group(1));
            fip.itemId = Integer.parseInt(m.group(2));
            list.add(fip);
        }
        if (list.isEmpty()) {
            Pattern p2 = Pattern.compile("\\{[^\\{\\}]*\"item_id\"\\s*:\\s*(\\d+)[^\\{\\}]*\"slot_id\"\\s*:\\s*(\\d+)[^\\{\\}]*\\}");
            Matcher m2 = p2.matcher(json);
            while (m2.find()) {
                FieldItemPatch fip = new FieldItemPatch();
                fip.itemId = Integer.parseInt(m2.group(1));
                fip.slotId = Integer.parseInt(m2.group(2));
                list.add(fip);
            }
        }
        return list;
    }

    private static String escapeJson(String s) {
        if (s == null) return "";
        return s.replace("\\", "\\\\").replace("\"", "\\\"").replace("\n", "\\n").replace("\r", "");
    }

    private static long extractOriginalSeed(String romPath) {
        long seed = 0;
        try (java.io.FileInputStream fis = new java.io.FileInputStream(romPath)) {
            byte[] buf = new byte[1024 * 1024 * 10];
            int read = fis.read(buf);
            if (read > 0) {
                String s = new String(buf, 0, read, "UTF-16LE");
                java.util.regex.Matcher m = java.util.regex.Pattern.compile("seed:\\s*(-?\\d+)").matcher(s);
                if (m.find()) {
                    seed = Long.parseLong(m.group(1)); 
                }
            }
        } catch (Exception ignored) {}
        return seed;
    }
}


