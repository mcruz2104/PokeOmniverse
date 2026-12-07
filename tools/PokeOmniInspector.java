import com.dabomstew.pkrandom.romhandlers.*;
import com.dabomstew.pkrandom.pokemon.*;
import com.dabomstew.pkrandom.FileFunctions;

import java.io.*;
import java.lang.reflect.*;
import java.util.*;

public class PokeOmniInspector {
    public static void main(String[] args) {
        if (args.length < 1) {
            System.err.println("Usage: java -cp PokeRandoZX.jar;. PokeOmniInspector <rom_path> [action: all|routes|trainers|pokedex|shops]");
            System.exit(1);
        }

        String romPath = args[0];
        String action = args.length > 1 ? args[1] : "all";

        PrintStream originalOut = System.out;
        PrintStream originalErr = System.err;

        try {
            // Temporarily suppress stdout/stderr noise from PokeRandoZX NCCH readers
            PrintStream nullStream = new PrintStream(new OutputStream() {
                public void write(int b) {}
                public void write(byte[] b, int off, int len) {}
            });
            System.setOut(nullStream);
            System.setErr(nullStream);

            RomHandler handler = getHandlerForRom(romPath);
            if (handler == null) {
                System.setOut(originalOut);
                System.err.println("{\"error\": \"Could not find suitable handler for ROM\"}");
                System.exit(2);
            }

            boolean loaded = handler.loadRom(romPath);
            if (loaded) PokeOmniItemLocator.ensureGen6ShopOffset(handler);
            if (!loaded) {
                System.setOut(originalOut);
                System.err.println("{\"error\": \"Failed to load ROM with handler\"}");
                System.exit(3);
            }

            // Restore pure stdout for JSON emission
            System.setOut(originalOut);
            System.setErr(originalErr);

            StringBuilder json = new StringBuilder();
            json.append("{\n");
            json.append("  \"game_name\": \"").append(escapeJson(handler.getROMName())).append("\",\n");
            json.append("  \"game_code\": \"").append(escapeJson(handler.getROMCode())).append("\",\n");

            // 1. Routes / Wild Encounters
            if ("all".equals(action) || "routes".equals(action)) {
                json.append("  \"routes\": [\n");
                List<EncounterSet> encSets = handler.getEncounters(false);
                if (encSets != null) {
                    for (int i = 0; i < encSets.size(); i++) {
                        EncounterSet es = encSets.get(i);
                        json.append("    {\n");
                        json.append("      \"id\": ").append(i + 1).append(",\n");
                        json.append("      \"name\": \"").append(escapeJson(es.displayName != null ? es.displayName : ("Zona #" + (i + 1)))).append("\",\n");
                        json.append("      \"zones\": [\n");
                        json.append("        {\n");
                        json.append("          \"type\": \"").append(escapeJson(es.displayName != null ? es.displayName : "Encuentros Salvajes")).append("\",\n");
                        json.append("          \"icon\": \"trees\",\n");
                        json.append("          \"slots\": [\n");
                        List<Encounter> slots = es.encounters;
                        if (slots != null) {
                            int totalSlots = slots.size();
                            int defaultRate = totalSlots > 0 ? Math.max(1, 100 / totalSlots) : 10;
                            for (int j = 0; j < slots.size(); j++) {
                                Encounter enc = slots.get(j);
                                int spId = enc.pokemon != null ? speciesId(enc.pokemon) : 0;
                                String spName = enc.pokemon != null ? enc.pokemon.name : "Desconocido";
                                int minL = enc.level > 0 ? enc.level : 5;
                                int maxL = enc.maxLevel > 0 ? enc.maxLevel : minL;
                                json.append("            {\n");
                                json.append("              \"id\": ").append(spId).append(",\n");
                                json.append("              \"name\": \"").append(escapeJson(spName)).append("\",\n");
                                json.append("              \"min_lvl\": ").append(minL).append(",\n");
                                json.append("              \"max_lvl\": ").append(maxL).append(",\n");
                                json.append("              \"rate\": ").append(defaultRate).append("\n");
                                json.append("            }").append(j < slots.size() - 1 ? "," : "").append("\n");
                            }
                        }
                        json.append("          ]\n");
                        json.append("        }\n");
                        json.append("      ]\n");
                        json.append("    }").append(i < encSets.size() - 1 ? "," : "").append("\n");
                    }
                }
                if (handler.canChangeStaticPokemon()) {
                    List<StaticEncounter> statics = handler.getStaticPokemon();
                    if (statics != null && !statics.isEmpty()) {
                        List<StaticEncounter> validStatics = new ArrayList<>();
                        for (StaticEncounter se : statics) {
                            if (se != null && se.pkmn != null) {
                                validStatics.add(se);
                            }
                        }
                        if (!validStatics.isEmpty()) {
                            if (encSets != null && !encSets.isEmpty()) {
                                json.append(",\n");
                            }
                            json.append("    {\n");
                            json.append("      \"id\": 9999,\n");
                            json.append("      \"name\": \"★ Eventos y Encuentros Estáticos\",\n");
                            json.append("      \"zones\": [\n");
                            json.append("        {\n");
                            json.append("          \"type\": \"Eventos, Regalos y Scripted\",\n");
                            json.append("          \"icon\": \"star\",\n");
                            json.append("          \"slots\": [\n");
                            for (int k = 0; k < validStatics.size(); k++) {
                                StaticEncounter se = validStatics.get(k);
                                int spId = speciesId(se.pkmn);
                                String spName = se.pkmn.name;
                                if (se.isEgg) spName += " (Huevo)";
                                int minL = se.level > 0 ? se.level : 1;
                                int maxL = se.maxLevel > 0 ? se.maxLevel : minL;
                                json.append("            {\n");
                                json.append("              \"id\": ").append(spId).append(",\n");
                                json.append("              \"name\": \"").append(escapeJson(spName)).append("\",\n");
                                json.append("              \"min_lvl\": ").append(minL).append(",\n");
                                json.append("              \"max_lvl\": ").append(maxL).append(",\n");
                                json.append("              \"rate\": 100\n");
                                json.append("            }").append(k < validStatics.size() - 1 ? "," : "").append("\n");
                            }
                            json.append("          ]\n");
                            json.append("        }\n");
                            json.append("      ]\n");
                            json.append("    }\n");
                        }
                    }
                }
                json.append("  ]");
                if ("all".equals(action)) {
                    json.append(",\n");
                } else {
                    json.append("\n");
                }
            }

            // 2. Trainers Data
            if ("all".equals(action) || "trainers".equals(action)) {
                List<Trainer> allTrainers = handler.getTrainers();
                List<Trainer> gymTrainers = new ArrayList<Trainer>();
                List<Trainer> bossTrainers = new ArrayList<Trainer>();
                List<Trainer> regularTrainers = new ArrayList<Trainer>();

                if (allTrainers != null) {
                    for (Trainer t : allTrainers) {
                        if (t == null || t.pokemon == null || t.pokemon.isEmpty()) continue;
                        String name = (t.fullDisplayName != null ? t.fullDisplayName : "").toLowerCase();
                        
                        boolean isGym = isGymLeaderOrLeague(t, name);
                        boolean isBoss = isRivalOrBoss(t, name);

                        if (isGym) {
                            gymTrainers.add(t);
                        } else if (isBoss || t.isImportant()) {
                            bossTrainers.add(t);
                        } else {
                            regularTrainers.add(t);
                        }
                    }
                }

                json.append("  \"trainers\": {\n");
                json.append("    \"gym\": ").append(trainersToJsonArray(gymTrainers, handler, "Líder de Gimnasio / Liga")).append(",\n");
                json.append("    \"boss\": ").append(trainersToJsonArray(bossTrainers, handler, "Jefe / Rival")).append(",\n");
                json.append("    \"regular\": ").append(trainersToJsonArray(regularTrainers, handler, "Entrenador")).append("\n");
                json.append("  }");
                if ("all".equals(action)) {
                    json.append(",\n");
                } else {
                    json.append("\n");
                }
            }

            // 3. Pokédex & Live Stats Data
            if ("all".equals(action) || "pokedex".equals(action)) {
                List<Pokemon> pokemonList = handler.getPokemon();
                Map<Integer, List<MoveLearnt>> movesLearnt = handler.getMovesLearnt();

                json.append("  \"pokedex\": [\n");
                if (pokemonList != null) {
                    for (int i = 0; i < pokemonList.size(); i++) {
                        Pokemon p = pokemonList.get(i);
                        if (p == null) continue;

                        int bst = p.hp + p.attack + p.defense + p.speed + p.spatk + p.spdef;
                        String t1 = p.primaryType != null ? p.primaryType.name() : "Normal";
                        String t2 = (p.secondaryType != null && p.secondaryType != p.primaryType) ? p.secondaryType.name() : "None";

                        json.append("    {\n");
                        json.append("      \"id\": ").append(p.number).append(",\n");
                        json.append("      \"name\": \"").append(escapeJson(p.name)).append("\",\n");
                        json.append("      \"type1\": \"").append(escapeJson(t1)).append("\",\n");
                        json.append("      \"type2\": \"").append(escapeJson(t2)).append("\",\n");
                        json.append("      \"stats\": {\n");
                        json.append("        \"hp\": ").append(p.hp).append(",\n");
                        json.append("        \"atk\": ").append(p.attack).append(",\n");
                        json.append("        \"def\": ").append(p.defense).append(",\n");
                        json.append("        \"spe\": ").append(p.speed).append(",\n");
                        json.append("        \"spa\": ").append(p.spatk).append(",\n");
                        json.append("        \"spd\": ").append(p.spdef).append(",\n");
                        json.append("        \"bst\": ").append(bst).append("\n");
                        json.append("      },\n");
                        json.append("      \"ability1_id\": ").append(p.ability1).append(",\n");
                        json.append("      \"ability2_id\": ").append(p.ability2).append(",\n");
                        json.append("      \"ability_hidden_id\": ").append(p.ability3).append(",\n");
                        json.append("      \"catch_rate\": ").append(p.catchRate).append(",\n");
                        json.append("      \"base_exp\": ").append(p.expYield).append(",\n");
                        json.append("      \"gender_ratio\": ").append(p.genderRatio).append(",\n");
                        json.append("      \"growth_rate\": \"").append(escapeJson(p.growthCurve != null ? p.growthCurve.name() : "Medium Fast")).append("\",\n");

                        // Evolutions
                        json.append("      \"evolutions\": [");
                        if (p.evolutionsFrom != null && !p.evolutionsFrom.isEmpty()) {
                            for (int e = 0; e < p.evolutionsFrom.size(); e++) {
                                Evolution evo = p.evolutionsFrom.get(e);
                                if (evo != null && evo.to != null) {
                                    json.append("{\"to_id\": ").append(speciesId(evo.to))
                                        .append(", \"to_name\": \"").append(escapeJson(evo.to.name)).append("\"")
                                        .append(", \"level\": ").append(evo.level)
                                        .append(", \"method\": \"").append(escapeJson(evo.type != null ? evo.type.name() : "Level")).append("\"}");
                                    if (e < p.evolutionsFrom.size() - 1) json.append(", ");
                                }
                            }
                        }
                        json.append("],\n");

                        // Learnset
                        json.append("      \"learnset\": [");
                        if (movesLearnt != null && movesLearnt.containsKey(p.number)) {
                            List<MoveLearnt> ml = movesLearnt.get(p.number);
                            if (ml != null) {
                                for (int m = 0; m < ml.size(); m++) {
                                    MoveLearnt move = ml.get(m);
                                    json.append("{\"level\": ").append(move.level).append(", \"move_id\": ").append(move.move).append("}");
                                    if (m < ml.size() - 1) json.append(", ");
                                }
                            }
                        }
                        json.append("]\n");

                        json.append("    }").append(i < pokemonList.size() - 1 ? "," : "").append("\n");
                    }
                }
                json.append("  ]");
                if ("all".equals(action)) {
                    json.append(",\n");
                } else {
                    json.append("\n");
                }
            }

            // 4. Shops and Items Data
            if ("all".equals(action) || "shops".equals(action) || "field".equals(action)) {
                appendTmMoves(json, handler);
                appendShopsAndItems(json, handler);
                json.append(",\n");
                appendFieldItems(json, handler);
                json.append("\n");
            }

            // 5. Statics and Starters Data
            if ("all".equals(action) || "statics".equals(action)) {
                json.append(",\n");
                appendStaticsAndStarters(json, handler);
                json.append("\n");
            }

            json.append("}\n");

            // Write utf-8 encoded output to stdout
            System.out.println(json.toString());

        } catch (Exception e) {
            System.setOut(originalOut);
            System.setErr(originalErr);
            e.printStackTrace();
            System.exit(4);
        }
    }

    private static void appendTmMoves(StringBuilder json, RomHandler handler) {
        try {
            List<Integer> tmMoves = handler.getTMMoves();
            json.append("  \"tm_moves\": [");
            if (tmMoves != null && !tmMoves.isEmpty()) {
                for (int i = 0; i < tmMoves.size(); i++) {
                    json.append(tmMoves.get(i)).append(i < tmMoves.size() - 1 ? ", " : "");
                }
            }
            json.append("],\n");

            List<Integer> hmMoves = handler.getHMMoves();
            json.append("  \"hm_moves\": [");
            if (hmMoves != null && !hmMoves.isEmpty()) {
                for (int i = 0; i < hmMoves.size(); i++) {
                    json.append(hmMoves.get(i)).append(i < hmMoves.size() - 1 ? ", " : "");
                }
            }
            json.append("],\n");
        } catch (Exception ignored) {
        }
    }

    public static class ExtendedShop {
        public int id;
        public String name;
        public boolean isMainGame;
        public int maxItems;
        public List<Integer> items = new ArrayList<Integer>();
    }

    public static String getFriendlyShopName(int id, String rawName) {
        if (rawName == null || rawName.trim().isEmpty()) return "Tienda #" + id;
        switch (rawName) {
            case "Primary 0 Badges": return "Tienda Principal (0 Medallas)";
            case "Primary 1 Badges": return "Tienda Principal (1 Medalla)";
            case "Primary 2 Badges": return "Tienda Principal (2 Medallas)";
            case "Primary 3 Badges": return "Tienda Principal (3 Medallas)";
            case "Primary 4 Badges": return "Tienda Principal (4 Medallas)";
            case "Primary 5 Badges": return "Tienda Principal (5 Medallas)";
            case "Primary 6 Badges": return "Tienda Principal (6 Medallas)";
            case "Primary 7 Badges": return "Tienda Principal (7 Medallas)";
            case "Primary 8 Badges": return "Tienda Principal (8 Medallas)";
            case "Unused": return "Tienda Sin Usar";
            case "Lumiose Herboriste": return "Herbolario de Luminalia (Bulevar Sur)";
            case "Lumiose Pok\u00e9 Ball Boutique": return "Boutique de Poké Balls (Luminalia - Av. Primavera)";
            case "Lumiose Stone Emporium": return "Boutique de la Piedra (Luminalia - Av. Primavera)";
            case "Coumarine Incenses": return "Puesto de Inciensos (Puerto Témpera)";
            case "Aquacorde Pok\u00e9 Ball": return "Pueblo Acuarela (Poké Ball)";
            case "Aquacorde Potion": return "Pueblo Acuarela (Poción)";
            case "Lumiose North Secondary": return "Luminalia Bulevar Norte (Secundaria)";
            case "Cyllage Secondary": return "Ciudad Relieve (Secundaria)";
            case "Shalour Secondary (TMs)": return "Ciudad Yantra (Tienda de MTs)";
            case "Lumiose South Secondary (TMs)": return "Luminalia Bulevar Sur (Tienda de MTs)";
            case "Laverre Secondary": return "Ciudad Romantis (Secundaria)";
            case "Snowbelle Secondary": return "Ciudad Fractal (Secundaria)";
            case "Kiloude Secondary (TMs)": return "Ciudad Bakilia (Tienda de MTs)";
            case "Anistar Secondary (TMs)": return "Ciudad Fluxus (Tienda de MTs)";
            case "Santalune Secondary": return "Ciudad Novarte (Secundaria)";
            case "Coumarine Secondary": return "Ciudad Témpera (Secundaria)";
            // ORAS
            case "Primary 0 Badges (After Pok\u00e9dex)": return "Tienda Principal (0 Medallas - Con Pokédex)";
            case "Primary 0 Badges (Before Pok\u00e9dex)": return "Tienda Principal (0 Medallas - Sin Pokédex)";
            case "Slateport Incenses": return "Ciudad Portual (Inciensos)";
            case "Slateport Vitamins": return "Ciudad Portual (Vitaminas)";
            case "Slateport TMs": return "Ciudad Portual (Tienda de MTs)";
            case "Rustboro Secondary": return "Ciudad Férrica (Secundaria)";
            case "Slateport Secondary": return "Ciudad Portual (Secundaria)";
            case "Mauville Secondary (TMs)": return "Ciudad Malvalona (Tienda de MTs)";
            case "Verdanturf Secondary": return "Pueblo Verdegal (Secundaria)";
            case "Fallarbor Secondary": return "Pueblo Pardal (Secundaria)";
            case "Lavaridge Herbs": return "Pueblo Lavacalda (Herbolario)";
            case "Lilycove Dept. Store 2F Left": return "C.C. Calagua 2P Izq (Objetos)";
            case "Lilycove Dept. Store 3F Left": return "C.C. Calagua 3P Izq (Potenciadores)";
            case "Lilycove Dept. Store 3F Right": return "C.C. Calagua 3P Der (Vitaminas)";
            case "Lilycove Dept. Store 4F Left (TMs)": return "C.C. Calagua 4P Izq (Tienda de MTs)";
            case "Lilycove Dept. Store 4F Right (TMs)": return "C.C. Calagua 4P Der (Tienda de MTs)";
            default: return rawName;
        }
    }

    public static Map<Integer, ExtendedShop> getAllShops(RomHandler handler) {
        Map<Integer, ExtendedShop> result = new TreeMap<Integer, ExtendedShop>();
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
                int offset = (Integer) getShopItemsOffset.invoke(g6);
                if (offset > 0) {
                    Class<?> reClass = romEntry.getClass();
                    Field arrayEntriesField = reClass.getDeclaredField("arrayEntries");
                    arrayEntriesField.setAccessible(true);
                    Map<String, int[]> arrayEntries = (Map<String, int[]>) arrayEntriesField.get(romEntry);

                    Field numbersField = reClass.getDeclaredField("numbers");
                    numbersField.setAccessible(true);
                    Map<String, Integer> numbers = (Map<String, Integer>) numbersField.get(romEntry);

                    Field romTypeField = reClass.getDeclaredField("romType");
                    romTypeField.setAccessible(true);
                    int romType = (Integer) romTypeField.get(romEntry);

                    int shopCount = numbers.get("ShopCount");
                    int[] shopItemSizes = arrayEntries.get("ShopItemSizes");

                    Method getShopNames = Class.forName("com.dabomstew.pkrandom.constants.Gen6Constants").getMethod("getShopNames", int.class);
                    List<String> shopNames = (List<String>) getShopNames.invoke(null, romType);

                    Method getMainGameShops = Class.forName("com.dabomstew.pkrandom.constants.Gen6Constants").getMethod("getMainGameShops", int.class);
                    List<Integer> mainShops = (List<Integer>) getMainGameShops.invoke(null, romType);

                    int curOffset = offset;
                    for (int i = 0; i < shopCount; i++) {
                        int size = shopItemSizes[i];
                        ExtendedShop es = new ExtendedShop();
                        es.id = i;
                        String rawName = (i < shopNames.size()) ? shopNames.get(i) : ("Tienda #" + i);
                        es.name = getFriendlyShopName(i, rawName);
                        es.isMainGame = mainShops != null && mainShops.contains(i);
                        es.maxItems = size;
                        for (int j = 0; j < size; j++) {
                            int itId = FileFunctions.read2ByteInt(code, curOffset);
                            es.items.add(itId);
                            curOffset += 2;
                        }
                        result.put(i, es);
                    }
                    return result;
                }
            } catch (Exception ex) {
                // fallback
            }
        }

        // Fallback for non-Gen6 or reflection error
        Map<Integer, Shop> baseShops = handler.getShopItems();
        if (baseShops != null) {
            for (Map.Entry<Integer, Shop> entry : baseShops.entrySet()) {
                ExtendedShop es = new ExtendedShop();
                es.id = entry.getKey();
                Shop s = entry.getValue();
                es.name = s.name != null && !s.name.isEmpty() ? s.name : ("Tienda #" + es.id);
                es.name = getFriendlyShopName(es.id, es.name);
                es.isMainGame = s.isMainGame;
                es.items = s.items != null ? new ArrayList<Integer>(s.items) : new ArrayList<Integer>();
                es.maxItems = es.items.size();
                result.put(es.id, es);
            }
        }
        return result;
    }

    private static void appendShopsAndItems(StringBuilder json, RomHandler handler) {
        Map<Integer, ExtendedShop> shops = getAllShops(handler);
        String[] itemNames = handler.getItemNames();
        Map<Integer, Integer> prices = getItemPrices(handler);

        // Shops
        json.append("  \"shops\": [\n");
        if (shops != null && !shops.isEmpty()) {
            int shopIdx = 0;
            int totalShops = shops.size();
            for (Map.Entry<Integer, ExtendedShop> entry : shops.entrySet()) {
                int shopId = entry.getKey();
                ExtendedShop s = entry.getValue();
                String sName = s.name != null && !s.name.isEmpty() ? s.name : ("Tienda #" + shopId);

                json.append("    {\n");
                json.append("      \"id\": ").append(shopId).append(",\n");
                json.append("      \"name\": \"").append(escapeJson(sName)).append("\",\n");
                json.append("      \"is_main_game\": ").append(s.isMainGame).append(",\n");
                json.append("      \"max_items\": ").append(s.maxItems).append(",\n");
                json.append("      \"items\": [\n");
                if (s.items != null) {
                    for (int i = 0; i < s.items.size(); i++) {
                        int itId = s.items.get(i);
                        String itName = (itemNames != null && itId >= 0 && itId < itemNames.length) ? itemNames[itId] : ("Objeto #" + itId);
                        int itPrice = prices.containsKey(itId) ? prices.get(itId) : 0;
                        json.append("        {\n");
                        json.append("          \"id\": ").append(itId).append(",\n");
                        json.append("          \"name\": \"").append(escapeJson(itName)).append("\",\n");
                        json.append("          \"price\": ").append(itPrice).append("\n");
                        json.append("        }").append(i < s.items.size() - 1 ? "," : "").append("\n");
                    }
                }
                json.append("      ]\n");
                json.append("    }").append(++shopIdx < totalShops ? "," : "").append("\n");
            }
        }
        json.append("  ],\n");

        // Items Catalog
        json.append("  \"items\": [\n");
        if (itemNames != null && itemNames.length > 1) {
            for (int i = 1; i < itemNames.length; i++) {
                String itName = itemNames[i];
                if (itName == null || itName.trim().isEmpty()) {
                    itName = "Objeto #" + i;
                }
                int buyPrice = prices.containsKey(i) ? prices.get(i) : 0;
                int sellPrice = buyPrice / 2;
                json.append("    {\n");
                json.append("      \"id\": ").append(i).append(",\n");
                json.append("      \"name\": \"").append(escapeJson(itName)).append("\",\n");
                json.append("      \"buy_price\": ").append(buyPrice).append(",\n");
                json.append("      \"sell_price\": ").append(sellPrice).append("\n");
                json.append("    }").append(i < itemNames.length - 1 ? "," : "").append("\n");
            }
        }
        json.append("  ]");
    }

    private static void appendFieldItems(StringBuilder json, RomHandler handler) {
        String[] itemNames = handler.getItemNames();
        Map<Integer, Integer> prices = getItemPrices(handler);
        List<Integer> tmMoves = null;
        try {
            tmMoves = handler.getTMMoves();
        } catch (Exception ignored) {}

        // Ubicación real de cada objeto leída de la ROM (null si la generación no está soportada)
        List<PokeOmniItemLocator.LocatedItem> located = PokeOmniItemLocator.locate(handler);
        Map<Integer, Boolean> hiddenByRegularSlot = new HashMap<Integer, Boolean>();
        if (located != null) {
            for (PokeOmniItemLocator.LocatedItem it : located) {
                if (it.regularSlot >= 0) hiddenByRegularSlot.put(it.regularSlot, it.hidden);
            }
        }

        // 1. Regular Field Items
        json.append("  \"field_items\": [\n");
        try {
            List<Integer> regItems = handler.getRegularFieldItems();
            if (regItems != null && !regItems.isEmpty()) {
                for (int i = 0; i < regItems.size(); i++) {
                    int itId = regItems.get(i);
                    String itName = (itemNames != null && itId >= 0 && itId < itemNames.length) ? itemNames[itId] : ("Objeto #" + itId);
                    int itPrice = (prices != null && prices.containsKey(itId)) ? prices.get(itId) : 0;
                    boolean isHidden;
                    if (hiddenByRegularSlot.containsKey(i)) {
                        isHidden = hiddenByRegularSlot.get(i);
                    } else {
                        // Sin datos de la ROM: en X/Y los 406 primeros son visibles y el resto ocultos
                        isHidden = handler instanceof Gen6RomHandler && i >= 406;
                    }
                    boolean isTm = itName != null && (itName.toUpperCase().startsWith("TM") || itName.toUpperCase().startsWith("HM"));

                    json.append("    {\n");
                    json.append("      \"slot_id\": ").append(i).append(",\n");
                    json.append("      \"item_id\": ").append(itId).append(",\n");
                    json.append("      \"name\": \"").append(escapeJson(itName)).append("\",\n");
                    json.append("      \"is_tm\": ").append(isTm).append(",\n");
                    json.append("      \"is_hidden\": ").append(isHidden).append(",\n");
                    json.append("      \"price\": ").append(itPrice).append("\n");
                    json.append("    }").append(i < regItems.size() - 1 ? "," : "").append("\n");
                }
            }
        } catch (Exception ignored) {
        }
        json.append("  ],\n");

        // 2. Field TMs
        json.append("  \"field_tms\": [\n");
        try {
            List<Integer> fieldTms = handler.getCurrentFieldTMs();
            if (fieldTms != null && !fieldTms.isEmpty()) {
                for (int i = 0; i < fieldTms.size(); i++) {
                    int tmNum = fieldTms.get(i);
                    int moveId = 0;
                    if (tmMoves != null && tmNum >= 1 && tmNum <= tmMoves.size()) {
                        moveId = tmMoves.get(tmNum - 1);
                    }
                    json.append("    {\n");
                    json.append("      \"slot_id\": ").append(i).append(",\n");
                    json.append("      \"tm_item_id\": ").append(tmNum).append(",\n");
                    json.append("      \"tm_number\": ").append(tmNum).append(",\n");
                    json.append("      \"move_id\": ").append(moveId).append(",\n");
                    json.append("      \"display_name\": \"TM").append(String.format("%02d", tmNum)).append("\"\n");
                    json.append("    }").append(i < fieldTms.size() - 1 ? "," : "").append("\n");
                }
            }
        } catch (Exception ignored) {
        }
        json.append("  ]");

        // 3. Ubicación de cada objeto (zona del mapa), leída de la ROM
        if (located != null) {
            json.append(",\n  \"item_locations\": [\n");
            for (int i = 0; i < located.size(); i++) {
                PokeOmniItemLocator.LocatedItem it = located.get(i);
                String itName = (itemNames != null && it.itemId >= 0 && it.itemId < itemNames.length) ? itemNames[it.itemId] : ("Objeto #" + it.itemId);
                json.append("    {\"field_index\": ").append(it.fieldIndex)
                    .append(", \"item_id\": ").append(it.itemId)
                    .append(", \"name\": \"").append(escapeJson(itName)).append("\"")
                    .append(", \"hidden\": ").append(it.hidden)
                    .append(", \"tm\": ").append(it.tm)
                    .append(", \"berry_pile\": ").append(it.berryPile)
                    .append(", \"unused\": ").append(it.unused)
                    .append(", \"regular_slot\": ").append(it.regularSlot)
                    .append(", \"tm_slot\": ").append(it.tmSlot)
                    .append(", \"locations\": ").append(jsonStringArray(it.locations))
                    .append(", \"local_locations\": ").append(jsonStringArray(it.localLocations))
                    .append("}").append(i < located.size() - 1 ? "," : "").append("\n");
            }
            json.append("  ]");
        }
    }

    /**
     * Número de Pokédex de la especie. PokeRandoZX numera las formas alternativas (Kyurem Blanco, formas de Alola,
     * megas...) con números internos por encima del último Pokémon; para la app hay que usar el de la especie base.
     */
    static int speciesId(Pokemon p) {
        if (p == null) return 0;
        // Las formas pueden encadenarse (Raticate dominante -> Raticate de Alola -> Raticate)
        int guard = 0;
        while (p.baseForme != null && p.baseForme != p && guard++ < 8) p = p.baseForme;
        return p.number;
    }

    private static String jsonStringArray(Collection<String> values) {
        StringBuilder sb = new StringBuilder("[");
        boolean first = true;
        for (String v : values) {
            if (!first) sb.append(", ");
            first = false;
            sb.append("\"").append(escapeJson(v)).append("\"");
        }
        return sb.append("]").toString();
    }

    private static void appendStaticsAndStarters(StringBuilder json, RomHandler handler) {
        json.append("  \"statics\": [\n");
        boolean first = true;
        int slotCounter = 0;

        // 1. Starters
        try {
            List<Pokemon> starters = handler.getStarters();
            if (starters != null) {
                for (int i = 0; i < starters.size(); i++) {
                    Pokemon p = starters.get(i);
                    if (p == null) continue;
                    if (!first) json.append(",\n");
                    first = false;

                    json.append("    {\n");
                    json.append("      \"slot_id\": ").append(slotCounter++).append(",\n");
                    json.append("      \"is_starter\": true,\n");
                    json.append("      \"starter_index\": ").append(i).append(",\n");
                    json.append("      \"current_species_id\": ").append(speciesId(p)).append(",\n");
                    json.append("      \"current_species_name\": \"").append(escapeJson(p.name)).append("\",\n");
                    json.append("      \"current_level\": 5,\n");
                    json.append("      \"max_level\": 5,\n");
                    json.append("      \"forme\": 0,\n");
                    json.append("      \"is_egg\": false,\n");
                    json.append("      \"can_mega\": false\n");
                    json.append("    }");
                }
            }
        } catch (Exception ignored) {}

        // 2. Static Encounters
        try {
            if (handler.canChangeStaticPokemon()) {
                List<StaticEncounter> statics = handler.getStaticPokemon();
                List<Set<String>> staticLocs = PokeOmniItemLocator.staticLocations(handler);
                if (statics != null) {
                    for (int i = 0; i < statics.size(); i++) {
                        StaticEncounter se = statics.get(i);
                        if (se == null || se.pkmn == null) continue;
                        if (!first) json.append(",\n");
                        first = false;

                        json.append("    {\n");
                        json.append("      \"slot_id\": ").append(slotCounter++).append(",\n");
                        json.append("      \"is_starter\": false,\n");
                        json.append("      \"starter_index\": -1,\n");
                        json.append("      \"current_species_id\": ").append(speciesId(se.pkmn)).append(",\n");
                        json.append("      \"current_species_name\": \"").append(escapeJson(se.pkmn.name)).append("\",\n");
                        json.append("      \"current_level\": ").append(se.level > 0 ? se.level : 1).append(",\n");
                        json.append("      \"max_level\": ").append(se.maxLevel > 0 ? se.maxLevel : (se.level > 0 ? se.level : 1)).append(",\n");
                        json.append("      \"forme\": ").append(se.pkmn.baseForme != null ? Math.max(se.forme, se.pkmn.formeNumber) : se.forme).append(",\n");
                        json.append("      \"is_egg\": ").append(se.isEgg).append(",\n");
                        String loc = (staticLocs != null && i < staticLocs.size()) ? String.join(" / ", staticLocs.get(i)) : "";
                        json.append("      \"location\": \"").append(escapeJson(loc)).append("\",\n");
                        json.append("      \"can_mega\": ").append(se.canMegaEvolve()).append("\n");
                        json.append("    }");
                    }
                }
            }
        } catch (Exception ignored) {}

        json.append("\n  ]");
    }

    public static Map<Integer, Integer> getItemPrices(RomHandler handler) {
        Map<Integer, Integer> prices = new HashMap<Integer, Integer>();
        try {
            if (handler instanceof Gen6RomHandler) {
                Field f = Gen6RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getFile = entry.getClass().getDeclaredMethod("getFile", String.class);
                getFile.setAccessible(true);
                String path = (String) getFile.invoke(entry, "ItemData");
                if (path != null) {
                    Method readGarc = Abstract3DSRomHandler.class.getDeclaredMethod("readGARC", String.class, boolean.class);
                    readGarc.setAccessible(true);
                    com.dabomstew.pkrandom.ctr.GARCArchive garc = (com.dabomstew.pkrandom.ctr.GARCArchive) readGarc.invoke(handler, path, true);
                    if (garc != null && garc.files != null) {
                        for (int i = 1; i < garc.files.size(); i++) {
                            byte[] data = garc.files.get(i).get(0);
                            if (data != null && data.length >= 2) {
                                int raw = (data[0] & 0xFF) | ((data[1] & 0xFF) << 8);
                                prices.put(i, raw * 10);
                            }
                        }
                    }
                }
            } else if (handler instanceof Gen7RomHandler) {
                Field f = Gen7RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getFile = entry.getClass().getDeclaredMethod("getFile", String.class);
                getFile.setAccessible(true);
                String path = (String) getFile.invoke(entry, "ItemData");
                if (path != null) {
                    Method readGarc = Abstract3DSRomHandler.class.getDeclaredMethod("readGARC", String.class, boolean.class);
                    readGarc.setAccessible(true);
                    com.dabomstew.pkrandom.ctr.GARCArchive garc = (com.dabomstew.pkrandom.ctr.GARCArchive) readGarc.invoke(handler, path, true);
                    if (garc != null && garc.files != null) {
                        for (int i = 1; i < garc.files.size(); i++) {
                            byte[] data = garc.files.get(i).get(0);
                            if (data != null && data.length >= 2) {
                                int raw = (data[0] & 0xFF) | ((data[1] & 0xFF) << 8);
                                prices.put(i, raw * 10);
                            }
                        }
                    }
                }
            } else if (handler instanceof Gen5RomHandler) {
                Field f = Gen5RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getFile = entry.getClass().getDeclaredMethod("getFile", String.class);
                getFile.setAccessible(true);
                String path = (String) getFile.invoke(entry, "ItemData");
                if (path != null) {
                    Method readNarc = AbstractDSRomHandler.class.getDeclaredMethod("readNARC", String.class);
                    readNarc.setAccessible(true);
                    com.dabomstew.pkrandom.newnds.NARCArchive narc = (com.dabomstew.pkrandom.newnds.NARCArchive) readNarc.invoke(handler, path);
                    if (narc != null && narc.files != null) {
                        for (int i = 1; i < narc.files.size(); i++) {
                            byte[] data = narc.files.get(i);
                            if (data != null && data.length >= 2) {
                                int raw = (data[0] & 0xFF) | ((data[1] & 0xFF) << 8);
                                prices.put(i, raw * 10);
                            }
                        }
                    }
                }
            } else if (handler instanceof Gen4RomHandler) {
                Field f = Gen4RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getFile = entry.getClass().getDeclaredMethod("getFile", String.class);
                getFile.setAccessible(true);
                String path = (String) getFile.invoke(entry, "ItemData");
                if (path != null) {
                    Method readNarc = AbstractDSRomHandler.class.getDeclaredMethod("readNARC", String.class);
                    readNarc.setAccessible(true);
                    com.dabomstew.pkrandom.newnds.NARCArchive narc = (com.dabomstew.pkrandom.newnds.NARCArchive) readNarc.invoke(handler, path);
                    if (narc != null && narc.files != null) {
                        for (int i = 1; i < narc.files.size(); i++) {
                            byte[] data = narc.files.get(i);
                            if (data != null && data.length >= 2) {
                                int raw = (data[0] & 0xFF) | ((data[1] & 0xFF) << 8);
                                prices.put(i, raw * 10);
                            }
                        }
                    }
                }
            } else if (handler instanceof Gen3RomHandler) {
                Field f = Gen3RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getInt = entry.getClass().getDeclaredMethod("getInt", String.class);
                getInt.setAccessible(true);
                int itemDataOffset = (Integer) getInt.invoke(entry, "ItemData");
                int itemEntrySize = (Integer) getInt.invoke(entry, "ItemEntrySize");
                int itemCount = (Integer) getInt.invoke(entry, "ItemCount");
                Field romF = Gen3RomHandler.class.getDeclaredField("rom");
                romF.setAccessible(true);
                byte[] rom = (byte[]) romF.get(handler);
                for (int i = 1; i < itemCount; i++) {
                    int off = itemDataOffset + i * itemEntrySize + 16;
                    if (off + 1 < rom.length) {
                        int raw = (rom[off] & 0xFF) | ((rom[off + 1] & 0xFF) << 8);
                        prices.put(i, raw * 10);
                    }
                }
            }
        } catch (Exception ex) {
            // Silently fall back
        }
        return prices;
    }

    public static boolean setItemPrices(RomHandler handler, Map<Integer, Integer> customPrices) {
        if (customPrices == null || customPrices.isEmpty()) return true;
        try {
            if (handler instanceof Gen6RomHandler) {
                Field f = Gen6RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getFile = entry.getClass().getDeclaredMethod("getFile", String.class);
                getFile.setAccessible(true);
                String path = (String) getFile.invoke(entry, "ItemData");
                if (path != null) {
                    Method readGarc = Abstract3DSRomHandler.class.getDeclaredMethod("readGARC", String.class, boolean.class);
                    readGarc.setAccessible(true);
                    com.dabomstew.pkrandom.ctr.GARCArchive garc = (com.dabomstew.pkrandom.ctr.GARCArchive) readGarc.invoke(handler, path, true);
                    if (garc != null && garc.files != null) {
                        for (Map.Entry<Integer, Integer> e : customPrices.entrySet()) {
                            int id = e.getKey();
                            int p = e.getValue();
                            int raw = Math.max(0, Math.min(65535, p / 10));
                            if (id > 0 && id < garc.files.size()) {
                                byte[] data = garc.files.get(id).get(0);
                                data[0] = (byte)(raw & 0xFF);
                                data[1] = (byte)((raw >> 8) & 0xFF);
                            }
                        }
                        Method writeGarc = Abstract3DSRomHandler.class.getDeclaredMethod("writeGARC", String.class, com.dabomstew.pkrandom.ctr.GARCArchive.class);
                        writeGarc.setAccessible(true);
                        writeGarc.invoke(handler, path, garc);
                    }
                }
            } else if (handler instanceof Gen7RomHandler) {
                Field f = Gen7RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getFile = entry.getClass().getDeclaredMethod("getFile", String.class);
                getFile.setAccessible(true);
                String path = (String) getFile.invoke(entry, "ItemData");
                if (path != null) {
                    Method readGarc = Abstract3DSRomHandler.class.getDeclaredMethod("readGARC", String.class, boolean.class);
                    readGarc.setAccessible(true);
                    com.dabomstew.pkrandom.ctr.GARCArchive garc = (com.dabomstew.pkrandom.ctr.GARCArchive) readGarc.invoke(handler, path, true);
                    if (garc != null && garc.files != null) {
                        for (Map.Entry<Integer, Integer> e : customPrices.entrySet()) {
                            int id = e.getKey();
                            int p = e.getValue();
                            int raw = Math.max(0, Math.min(65535, p / 10));
                            if (id > 0 && id < garc.files.size()) {
                                byte[] data = garc.files.get(id).get(0);
                                data[0] = (byte)(raw & 0xFF);
                                data[1] = (byte)((raw >> 8) & 0xFF);
                            }
                        }
                        Method writeGarc = Abstract3DSRomHandler.class.getDeclaredMethod("writeGARC", String.class, com.dabomstew.pkrandom.ctr.GARCArchive.class);
                        writeGarc.setAccessible(true);
                        writeGarc.invoke(handler, path, garc);
                    }
                }
            } else if (handler instanceof Gen5RomHandler) {
                Field f = Gen5RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getFile = entry.getClass().getDeclaredMethod("getFile", String.class);
                getFile.setAccessible(true);
                String path = (String) getFile.invoke(entry, "ItemData");
                if (path != null) {
                    Method readNarc = AbstractDSRomHandler.class.getDeclaredMethod("readNARC", String.class);
                    readNarc.setAccessible(true);
                    com.dabomstew.pkrandom.newnds.NARCArchive narc = (com.dabomstew.pkrandom.newnds.NARCArchive) readNarc.invoke(handler, path);
                    if (narc != null && narc.files != null) {
                        for (Map.Entry<Integer, Integer> e : customPrices.entrySet()) {
                            int id = e.getKey();
                            int p = e.getValue();
                            int raw = Math.max(0, Math.min(65535, p / 10));
                            if (id > 0 && id < narc.files.size()) {
                                byte[] data = narc.files.get(id);
                                data[0] = (byte)(raw & 0xFF);
                                data[1] = (byte)((raw >> 8) & 0xFF);
                            }
                        }
                        Method writeNarc = AbstractDSRomHandler.class.getDeclaredMethod("writeNARC", String.class, com.dabomstew.pkrandom.newnds.NARCArchive.class);
                        writeNarc.setAccessible(true);
                        writeNarc.invoke(handler, path, narc);
                    }
                }
            } else if (handler instanceof Gen4RomHandler) {
                Field f = Gen4RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getFile = entry.getClass().getDeclaredMethod("getFile", String.class);
                getFile.setAccessible(true);
                String path = (String) getFile.invoke(entry, "ItemData");
                if (path != null) {
                    Method readNarc = AbstractDSRomHandler.class.getDeclaredMethod("readNARC", String.class);
                    readNarc.setAccessible(true);
                    com.dabomstew.pkrandom.newnds.NARCArchive narc = (com.dabomstew.pkrandom.newnds.NARCArchive) readNarc.invoke(handler, path);
                    if (narc != null && narc.files != null) {
                        for (Map.Entry<Integer, Integer> e : customPrices.entrySet()) {
                            int id = e.getKey();
                            int p = e.getValue();
                            int raw = Math.max(0, Math.min(65535, p / 10));
                            if (id > 0 && id < narc.files.size()) {
                                byte[] data = narc.files.get(id);
                                data[0] = (byte)(raw & 0xFF);
                                data[1] = (byte)((raw >> 8) & 0xFF);
                            }
                        }
                        Method writeNarc = AbstractDSRomHandler.class.getDeclaredMethod("writeNARC", String.class, com.dabomstew.pkrandom.newnds.NARCArchive.class);
                        writeNarc.setAccessible(true);
                        writeNarc.invoke(handler, path, narc);
                    }
                }
            } else if (handler instanceof Gen3RomHandler) {
                Field f = Gen3RomHandler.class.getDeclaredField("romEntry");
                f.setAccessible(true);
                Object entry = f.get(handler);
                Method getInt = entry.getClass().getDeclaredMethod("getInt", String.class);
                getInt.setAccessible(true);
                int itemDataOffset = (Integer) getInt.invoke(entry, "ItemData");
                int itemEntrySize = (Integer) getInt.invoke(entry, "ItemEntrySize");
                int itemCount = (Integer) getInt.invoke(entry, "ItemCount");
                Field romF = Gen3RomHandler.class.getDeclaredField("rom");
                romF.setAccessible(true);
                byte[] rom = (byte[]) romF.get(handler);
                for (Map.Entry<Integer, Integer> e : customPrices.entrySet()) {
                    int id = e.getKey();
                    int p = e.getValue();
                    int raw = Math.max(0, Math.min(65535, p / 10));
                    if (id > 0 && id < itemCount) {
                        int off = itemDataOffset + id * itemEntrySize + 16;
                        if (off + 1 < rom.length) {
                            rom[off] = (byte)(raw & 0xFF);
                            rom[off + 1] = (byte)((raw >> 8) & 0xFF);
                        }
                    }
                }
            }
            return true;
        } catch (Exception ex) {
            ex.printStackTrace();
            return false;
        }
    }

    private static boolean isGymLeaderOrLeague(Trainer t, String name) {
        if (name.contains("aqua") || name.contains("magma") || name.contains("plasma") ||
            name.contains("rocket") || name.contains("galactic") || name.contains("flare") ||
            name.contains("skull") || name.contains("aether")) {
            return false;
        }

        if (name.contains("líder") || name.contains("lider") || name.contains("leader") ||
            name.contains("alto mando") || name.contains("elite four") || name.contains("elite 4") ||
            name.contains("campeón") || name.contains("campeon") || name.contains("champion") ||
            name.contains("gym leader")) {
            return true;
        }
        return false;
    }

    private static boolean isRivalOrBoss(Trainer t, String name) {
        if (name.contains("aqua") || name.contains("magma") || name.contains("plasma") ||
            name.contains("rocket") || name.contains("galactic") || name.contains("flare") ||
            name.contains("skull") || name.contains("aether") ||
            name.contains("rival") || name.contains("cheren") || name.contains("bel") ||
            name.contains("bianca") || name.contains("hugh") ||
            name.contains("wally") || name.contains("blasco") || name.contains("barry") ||
            name.contains("silver") || name.contains("blue") || name.contains("gladion") ||
            name.contains("gladio") || name.contains("hau") || name.contains("tilo") ||
            name.contains("guzma") || name.contains("guzmán") || name.contains("lusamine") ||
            name.contains("samina") || name.contains("ghetsis") || name.contains("ghechis") ||
            name.contains("cynthia") || name.contains("cintia") || name.contains("red") ||
            name.contains("steven") || name.contains("máximo") ||
            name.contains("brendan") || name.contains("bruno") ||
            name.contains("entrenadora aura") || name.contains("entrenador aura") || name.contains("pokmon trainer may") || name.contains("pokemon trainer may") ||
            name.contains("zinnia") || name.contains("tristana") ||
            name.contains("lord n") || name.contains("king n") || name.contains("ent. n") || name.contains("entrenador n") || name.contains("plasma n")) {
            return true;
        }
        return false;
    }

    private static String trainersToJsonArray(List<Trainer> trainers, RomHandler handler, String defaultBadge) {
        StringBuilder sb = new StringBuilder();
        sb.append("[\n");
        String[] itemNames = handler.getItemNames();
        Map<Integer, List<MoveLearnt>> allMoves = null;
        try {
            allMoves = handler.getMovesLearnt();
        } catch (Exception ignored) {}
        boolean hasFixedNatures = (handler instanceof Gen7RomHandler);

        for (int i = 0; i < trainers.size(); i++) {
            Trainer t = trainers.get(i);
            String title = t.fullDisplayName != null ? t.fullDisplayName : ("Entrenador #" + t.index);
            sb.append("      {\n");
            sb.append("        \"id\": \"tr_").append(t.index).append("\",\n");
            sb.append("        \"name\": \"").append(escapeJson(title)).append("\",\n");
            sb.append("        \"title\": \"").append(escapeJson(title)).append("\",\n");
            sb.append("        \"trainer_class\": \"").append(escapeJson(title)).append("\",\n");
            sb.append("        \"trainer_class_id\": ").append(t.trainerclass).append(",\n");
            sb.append("        \"badge\": \"").append(escapeJson(defaultBadge)).append("\",\n");
            sb.append("        \"location\": \"Combate #").append(t.index).append("\",\n");
            sb.append("        \"team\": [\n");
            List<TrainerPokemon> party = t.pokemon;
            for (int p = 0; p < party.size(); p++) {
                TrainerPokemon tp = party.get(p);
                int spId = tp.pokemon != null ? speciesId(tp.pokemon) : 0;
                String spName = tp.pokemon != null ? tp.pokemon.name : "Desconocido";
                String heldItem = "Ninguno";
                if (tp.heldItem > 0 && itemNames != null && tp.heldItem < itemNames.length) {
                    heldItem = itemNames[tp.heldItem];
                }

                int abilityId = 0;
                try {
                    abilityId = handler.getAbilityForTrainerPokemon(tp);
                } catch (Exception ignored) {}
                String abilityName = abilityId > 0 ? handler.abilityName(abilityId) : "Estándar";

                int natureId = -1;
                String natureName = "Aleatoria";
                if (hasFixedNatures && tp.nature >= 0 && tp.nature <= 24) {
                    natureId = tp.nature;
                    natureName = "Naturaleza #" + tp.nature;
                }

                int hp = 0, atk = 0, def = 0, spa = 0, spd = 0, spe = 0, bst = 0;
                if (tp.pokemon != null) {
                    hp = tp.pokemon.hp;
                    atk = tp.pokemon.attack;
                    def = tp.pokemon.defense;
                    spa = tp.pokemon.spatk;
                    spd = tp.pokemon.spdef;
                    spe = tp.pokemon.speed;
                    bst = hp + atk + def + spa + spd + spe;
                }

                List<Integer> resolvedMoves = new ArrayList<Integer>();
                boolean hasCustomMoves = false;
                if (tp.moves != null) {
                    for (int m : tp.moves) {
                        if (m > 0) {
                            hasCustomMoves = true;
                            resolvedMoves.add(m);
                        }
                    }
                }
                if (!hasCustomMoves && tp.pokemon != null && allMoves != null) {
                    List<MoveLearnt> ml = allMoves.get(tp.pokemon.number);
                    if (ml != null) {
                        for (MoveLearnt m : ml) {
                            if (m.level <= tp.level && m.move > 0) {
                                resolvedMoves.remove(Integer.valueOf(m.move));
                                resolvedMoves.add(m.move);
                            }
                        }
                    }
                    while (resolvedMoves.size() > 4) {
                        resolvedMoves.remove(0);
                    }
                    if (resolvedMoves.isEmpty() && ml != null && !ml.isEmpty()) {
                        for (MoveLearnt m : ml) {
                            if (m.move > 0 && !resolvedMoves.contains(m.move)) {
                                resolvedMoves.add(m.move);
                                if (resolvedMoves.size() >= 4) break;
                            }
                        }
                    }
                }

                sb.append("          {\n");
                sb.append("            \"id\": ").append(spId).append(",\n");
                sb.append("            \"name\": \"").append(escapeJson(spName)).append("\",\n");
                sb.append("            \"level\": ").append(tp.level).append(",\n");
                sb.append("            \"held_item\": \"").append(escapeJson(heldItem)).append("\",\n");
                sb.append("            \"held_item_id\": ").append(tp.heldItem).append(",\n");
                sb.append("            \"ability_id\": ").append(abilityId).append(",\n");
                sb.append("            \"ability\": \"").append(escapeJson(abilityName)).append("\",\n");
                sb.append("            \"ability_slot\": ").append(tp.abilitySlot).append(",\n");
                sb.append("            \"nature_id\": ").append(natureId).append(",\n");
                sb.append("            \"nature\": \"").append(escapeJson(natureName)).append("\",\n");
                sb.append("            \"is_nature_random\": ").append(!hasFixedNatures).append(",\n");
                sb.append("            \"ivs\": ").append(tp.IVs).append(",\n");
                sb.append("            \"hp\": ").append(hp).append(",\n");
                sb.append("            \"atk\": ").append(atk).append(",\n");
                sb.append("            \"def\": ").append(def).append(",\n");
                sb.append("            \"spa\": ").append(spa).append(",\n");
                sb.append("            \"spd\": ").append(spd).append(",\n");
                sb.append("            \"spe\": ").append(spe).append(",\n");
                sb.append("            \"bst\": ").append(bst).append(",\n");
                sb.append("            \"moves\": [");
                for (int m = 0; m < resolvedMoves.size(); m++) {
                    sb.append(resolvedMoves.get(m)).append(m < resolvedMoves.size() - 1 ? ", " : "");
                }
                sb.append("]\n");
                sb.append("          }").append(p < party.size() - 1 ? "," : "").append("\n");
            }
            sb.append("        ]\n");
            sb.append("      }").append(i < trainers.size() - 1 ? "," : "").append("\n");
        }
        sb.append("    ]");
        return sb.toString();
    }

    public static RomHandler getHandlerForRom(String romPath) {
        return getHandlerForRom(romPath, com.dabomstew.pkrandom.RandomSource.instance());
    }

    public static RomHandler getHandlerForRom(String romPath, Random rng) {
        RomHandler.Factory[] factories = new RomHandler.Factory[] {
            new Gen7RomHandler.Factory(),
            new Gen6RomHandler.Factory(),
            new Gen5RomHandler.Factory(),
            new Gen4RomHandler.Factory(),
            new Gen3RomHandler.Factory(),
            new Gen2RomHandler.Factory(),
            new Gen1RomHandler.Factory()
        };

        if (rng == null) {
            rng = com.dabomstew.pkrandom.RandomSource.instance();
        }

        for (RomHandler.Factory f : factories) {
            if (f.isLoadable(romPath)) {
                return f.create(rng, System.err);
            }
        }
        return null;
    }

    private static String escapeJson(String s) {
        if (s == null) return "";
        return s.replace("\\", "\\\\").replace("\"", "\\\"").replace("\n", "\\n").replace("\r", "");
    }
}
