import java.lang.reflect.*;
import java.util.*;

import com.dabomstew.pkrandom.romhandlers.*;
import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.ctr.GARCArchive;
import com.dabomstew.pkrandom.ctr.Mini;
import com.dabomstew.pkrandom.ctr.AMX;
import pptxt.N3DSTxtHandler;
import com.dabomstew.pkrandom.pokemon.ItemList;

/**
 * Localiza en qué zona del mapa está cada objeto de suelo (visible u oculto) leyendo los datos de la propia ROM.
 *
 * El resultado está alineado con el orden interno de PokeRandoZX (getFieldItems), de forma que cada objeto lleva
 * su índice de "objeto normal" (setRegularFieldItems) o de "MT de campo" (setFieldTMs) para poder editarlo.
 * Si algo no cuadra con lo que lee PokeRandoZX, se devuelve null en lugar de dar datos incorrectos.
 */
public class PokeOmniItemLocator {

    public static class LocatedItem {
        public int fieldIndex;
        public int itemId;
        public boolean hidden;
        public boolean tm;
        public int regularSlot = -1;
        public int tmSlot = -1;
        public final Set<String> locations = new LinkedHashSet<String>();
        /** Nombres de ubicación en español leídos de la ROM (solo 3DS, donde PokeRandoZX usa los textos en inglés). */
        public final Set<String> localLocations = new LinkedHashSet<String>();
        public boolean berryPile;
        /** Entrada de relleno que el juego no coloca en ningún sitio (p. ej. las "Poción" del final de la tabla de Gen 6). */
        public boolean unused;
    }

    /** Devuelve la lista de objetos con su ubicación, o null si la generación no está soportada o los datos no cuadran. */
    public static List<LocatedItem> locate(RomHandler handler) {
        try {
            if (handler instanceof Gen4RomHandler) return Gen4.locate((Gen4RomHandler) handler);
            if (handler instanceof Gen5RomHandler) return Gen5.locate((Gen5RomHandler) handler);
            if (handler instanceof Gen6RomHandler) return Gen6.locate((Gen6RomHandler) handler);
            if (handler instanceof Gen7RomHandler) return Gen7.locate((Gen7RomHandler) handler);
        } catch (Throwable t) {
            System.err.println("[ItemLocator] " + t);
        }
        return null;
    }

    // ------------------------------------------------------------------ Tiendas de Gen 6
    /**
     * PokeRandoZX localiza la tabla de tiendas de X/Y y ROZA buscando los objetos de la PRIMERA tienda
     * (04 00 11 00 ...). Si esa tienda se edita, la firma desaparece y ya no se encuentra ninguna tienda.
     * La tabla va justo detrás del texto "rom:/DllStartMenu.cro", así que si la firma original falla se busca
     * por ahí, se valida que todo lo que sigue sean objetos válidos y se le pasa la posición a PokeRandoZX.
     * Devuelve la posición usada (0 si no se encontró).
     */
    public static int ensureGen6ShopOffset(RomHandler handler) {
        if (!(handler instanceof Gen6RomHandler)) return 0;
        try {
            Gen6RomHandler h = (Gen6RomHandler) handler;
            int current = (Integer) invoke(h, Gen6RomHandler.class, "getShopItemsOffset", new Class<?>[0]);
            if (current > 0) return current;

            byte[] code = (byte[]) field(h, Gen6RomHandler.class, "code");
            Object re = field(h, Gen6RomHandler.class, "romEntry");
            @SuppressWarnings("unchecked")
            Map<String, int[]> arrays = (Map<String, int[]>) field(re, re.getClass(), "arrayEntries");
            int[] sizes = arrays.get("ShopItemSizes");
            int total = 0;
            for (int sz : sizes) total += sz;
            int maxItem = handler.getItemNames().length;

            byte[] marker = "rom:/DllStartMenu.cro\0".getBytes("US-ASCII");
            for (int i = 0; i + marker.length + total * 2 <= code.length; i++) {
                boolean match = true;
                for (int k = 0; k < marker.length && match; k++) match = code[i + k] == marker[k];
                if (!match) continue;
                int start = i + marker.length;
                boolean valid = true;
                for (int e = 0; e < total && valid; e++) {
                    int item = u16(code, start + e * 2);
                    valid = item > 0 && item < maxItem;
                }
                if (!valid) continue;
                Field f = Gen6RomHandler.class.getDeclaredField("shopItemsOffset");
                f.setAccessible(true);
                f.setInt(h, start);
                return start;
            }
        } catch (Throwable t) {
            System.err.println("[ShopLocator] " + t);
        }
        return 0;
    }

    // ------------------------------------------------------------------ Ubicación de estáticos (Gen 4 y 5)
    /**
     * Devuelve, en el mismo orden que getStaticPokemon() de PokeRandoZX, los nombres de zona de cada estático.
     * PokeRandoZX sabe en qué archivo de script está cada estático; la cabecera de cada zona dice qué scripts usa.
     * Devuelve null para generaciones sin soporte; las entradas sin zona conocida quedan vacías.
     */
    public static List<Set<String>> staticLocations(RomHandler handler) {
        try {
            if (handler instanceof Gen4RomHandler) return staticsGen4((Gen4RomHandler) handler);
            if (handler instanceof Gen5RomHandler) return staticsGen5((Gen5RomHandler) handler);
        } catch (Throwable t) {
            System.err.println("[StaticLocator] " + t);
        }
        return null;
    }

    static void putNames(Map<Integer, Set<String>> map, int file, String name) {
        if (name == null || name.trim().isEmpty()) return;
        Set<String> set = map.get(file);
        if (set == null) { set = new LinkedHashSet<String>(); map.put(file, set); }
        set.add(name.trim());
    }

    @SuppressWarnings("unchecked")
    static List<Set<String>> collect(RomHandler h, Object re, Map<Integer, Set<String>> namesByScript, String scriptField, String tradeKey) throws Exception {
        List<Set<String>> result = new ArrayList<Set<String>>();
        List<Object> statics = (List<Object>) field(re, re.getClass(), "staticPokemon");
        for (Object sp : statics) {
            Set<String> names = new LinkedHashSet<String>();
            Object[] entries = (Object[]) field(sp, sp.getClass(), "speciesEntries");
            for (Object e : entries) {
                Set<String> n = namesByScript.get((Integer) field(e, e.getClass(), scriptField));
                if (n != null) names.addAll(n);
            }
            result.add(names);
        }
        // Intercambios que PokeRandoZX trata como estáticos (Gen 4)
        Map<String, int[]> arrays = (Map<String, int[]>) field(re, re.getClass(), "arrayEntries");
        if (tradeKey != null && arrays.containsKey(tradeKey)) {
            for (int file : arrays.get(tradeKey)) {
                Set<String> n = namesByScript.get(file);
                result.add(n != null ? new LinkedHashSet<String>(n) : new LinkedHashSet<String>());
            }
        }
        return result;
    }

    static List<Set<String>> staticsGen4(Gen4RomHandler h) throws Exception {
        Object re = field(h, Gen4RomHandler.class, "romEntry");
        Class<?> rc = re.getClass();
        byte[] arm9 = (byte[]) field(h, Gen4RomHandler.class, "arm9");
        int romType = (Integer) field(re, rc, "romType");
        boolean hgss = romType == Class.forName("com.dabomstew.pkrandom.constants.Gen4Constants").getField("Type_HGSS").getInt(null);
        String mapTableFile = (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "MapTableFile");
        int nMaps = ((byte[]) invoke(h, AbstractDSRomHandler.class, "readFile", new Class<?>[]{String.class}, mapTableFile)).length / 16;
        int headers = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapTableARM9Offset");
        int nameSize = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapTableNameIndexSize");
        @SuppressWarnings("unchecked")
        List<String> mapNames = (List<String>) invoke(h, Gen4RomHandler.class, "getStrings", new Class<?>[]{int.class},
                (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapNamesTextOffset"));
        int scriptsAt = hgss ? 6 : 4; // pret: DPPt scriptsArchiveID en +4, HGSS scriptsBank en +6 (el siguiente es el de inicio)
        Map<Integer, Set<String>> byScript = new HashMap<Integer, Set<String>>();
        for (int m = 0; m < nMaps; m++) {
            int base = headers + m * 24;
            int ni = nameSize == 2 ? u16(arm9, base + 18) : (arm9[base + 18] & 0xFF);
            if (ni >= mapNames.size()) continue;
            putNames(byScript, u16(arm9, base + scriptsAt), mapNames.get(ni));
            putNames(byScript, u16(arm9, base + scriptsAt + 2), mapNames.get(ni));
        }
        return collect(h, re, byScript, "scriptFile", "StaticPokemonTradeScripts");
    }

    static List<Set<String>> staticsGen5(Gen5RomHandler h) throws Exception {
        Object re = field(h, Gen5RomHandler.class, "romEntry");
        Class<?> rc = re.getClass();
        String mapTableFile = (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "MapTableFile");
        @SuppressWarnings("unchecked")
        List<String> mapNames = (List<String>) invoke(h, Gen5RomHandler.class, "getStrings", new Class<?>[]{boolean.class, int.class}, false,
                (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapNamesTextOffset"));
        byte[] zones = h.readNARC(mapTableFile).files.get(0);
        Map<Integer, Set<String>> byScript = new HashMap<Integer, Set<String>>();
        for (int z = 0; z < zones.length / 48; z++) {
            int ni = zones[z * 48 + 26] & 0xFF;
            if (ni >= mapNames.size()) continue;
            putNames(byScript, u16(zones, z * 48 + 6), mapNames.get(ni));
            putNames(byScript, u16(zones, z * 48 + 8), mapNames.get(ni));
        }
        return collect(h, re, byScript, "file", null);
    }

    // ------------------------------------------------------------------ utilidades comunes

    static int u16(byte[] b, int o) { return (b[o] & 0xFF) | ((b[o + 1] & 0xFF) << 8); }
    static int s32(byte[] b, int o) { return (b[o] & 0xFF) | ((b[o + 1] & 0xFF) << 8) | ((b[o + 2] & 0xFF) << 16) | ((b[o + 3] & 0xFF) << 24); }

    static Object field(Object target, Class<?> cls, String name) throws Exception {
        // Busca también en las clases padre (p. ej. los estáticos especiales de HGSS heredan de StaticPokemon)
        for (Class<?> c = cls; c != null; c = c.getSuperclass()) {
            try {
                Field f = c.getDeclaredField(name);
                f.setAccessible(true);
                return f.get(target);
            } catch (NoSuchFieldException ignored) {
            }
        }
        throw new NoSuchFieldException(cls.getName() + "." + name);
    }

    static Object invoke(Object target, Class<?> cls, String name, Class<?>[] types, Object... args) throws Exception {
        Method m = cls.getDeclaredMethod(name, types);
        m.setAccessible(true);
        return m.invoke(target, args);
    }

    @SuppressWarnings("unchecked")
    static List<Integer> zxFieldItems(RomHandler h) throws Exception {
        return (List<Integer>) invoke(h, h.getClass(), "getFieldItems", new Class<?>[0]);
    }

    /** Comprueba el orden contra PokeRandoZX y asigna los índices de edición (objeto normal / MT). */
    static List<LocatedItem> finish(RomHandler h, List<LocatedItem> items, ItemList allowed) throws Exception {
        List<Integer> zx = zxFieldItems(h);
        if (zx.size() != items.size()) {
            System.err.println("[ItemLocator] tamaño distinto a PokeRandoZX: " + items.size() + " vs " + zx.size());
            return null;
        }
        int reg = 0, tm = 0;
        for (int i = 0; i < items.size(); i++) {
            LocatedItem it = items.get(i);
            if (it.itemId != zx.get(i)) {
                System.err.println("[ItemLocator] objeto distinto en la posición " + i + ": " + it.itemId + " vs " + zx.get(i));
                return null;
            }
            it.fieldIndex = i;
            if (allowed.isTM(it.itemId)) { it.tm = true; it.tmSlot = tm++; }
            else if (allowed.isAllowed(it.itemId)) {
                it.regularSlot = reg++;
                // PokeRandoZX nunca escribe la Master Ball del suelo de Gen 6: se muestra, pero no se puede editar
                if (h instanceof Gen6RomHandler && it.itemId == 1) it.regularSlot = -1;
            }
        }
        return items;
    }

    // ------------------------------------------------------------------ Gen 4 (Diamante/Perla, Platino, HGSS)
    // Rangos de script confirmados con los decomp pret/pokeplatinum y pret/pokeheartgold:
    //  - objeto visible: NPC con script 7000 + posición en el archivo de scripts de objetos
    //  - objeto oculto: evento BG con script 8000 + campo "script" de la tabla de ocultos (arm9)
    //  - cabecera de mapa (24 bytes, arm9): eventos en +16, nombre en +18 (u8 o u16 según el juego)

    static class Gen4 {
        static List<LocatedItem> locate(Gen4RomHandler h) throws Exception {
            Object re = field(h, Gen4RomHandler.class, "romEntry");
            Class<?> rc = re.getClass();
            NARCArchive scripts = (NARCArchive) field(h, Gen4RomHandler.class, "scriptNarc");
            byte[] arm9 = (byte[]) field(h, Gen4RomHandler.class, "arm9");
            int romType = (Integer) field(re, rc, "romType");
            Class<?> c4 = Class.forName("com.dabomstew.pkrandom.constants.Gen4Constants");
            int typeHGSS = c4.getField("Type_HGSS").getInt(null);
            int setVar = romType == typeHGSS ? c4.getField("hgssSetVarScript").getInt(null) : c4.getField("dpptSetVarScript").getInt(null);
            int itemVar = c4.getField("itemScriptVariable").getInt(null);

            int fileNormal = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "ItemBallsScriptOffset");
            @SuppressWarnings("unchecked")
            Map<String, int[]> arrays = (Map<String, int[]>) field(re, rc, "arrayEntries");
            int[] skip = arrays.get("ItemBallsSkip");

            List<LocatedItem> items = new ArrayList<LocatedItem>();
            List<Integer> scriptIds = new ArrayList<Integer>();
            byte[] f = scripts.files.get(fileNormal);
            int offset = 0, so = 0;
            while (true) {
                if (u16(f, offset) == 0xFD13) break;
                int inFile = s32(f, offset) + offset + 4;
                offset += 4;
                int pos = offset / 4 - 1;
                if (so < skip.length && skip[so] == pos) { so++; continue; }
                if (u16(f, inFile) == setVar && u16(f, inFile + 2) == itemVar) {
                    LocatedItem it = new LocatedItem();
                    it.itemId = u16(f, inFile + 4);
                    items.add(it);
                    scriptIds.add(7000 + pos);
                }
            }
            int hiOffset = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "HiddenItemTableOffset");
            int hiCount = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "HiddenItemCount");
            for (int i = 0; i < hiCount; i++) {
                LocatedItem it = new LocatedItem();
                it.itemId = u16(arm9, hiOffset + i * 8);
                it.hidden = true;
                items.add(it);
                scriptIds.add(8000 + u16(arm9, hiOffset + i * 8 + 6));
            }

            // Cabeceras de mapa -> archivo de eventos + nombre
            String mapTableFile = (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "MapTableFile");
            int nMaps = ((byte[]) invoke(h, AbstractDSRomHandler.class, "readFile", new Class<?>[]{String.class}, mapTableFile)).length / 16;
            int headers = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapTableARM9Offset");
            int nameSize = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapTableNameIndexSize");
            int namesText = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapNamesTextOffset");
            @SuppressWarnings("unchecked")
            List<String> mapNames = (List<String>) invoke(h, Gen4RomHandler.class, "getStrings", new Class<?>[]{int.class}, namesText);
            Map<Integer, Set<String>> namesByEventFile = new HashMap<Integer, Set<String>>();
            for (int m = 0; m < nMaps; m++) {
                int base = headers + m * 24;
                int ev = u16(arm9, base + 16);
                int ni = nameSize == 2 ? u16(arm9, base + 18) : (arm9[base + 18] & 0xFF);
                if (ni >= mapNames.size()) continue;
                String name = mapNames.get(ni).trim();
                if (name.isEmpty()) continue;
                Set<String> set = namesByEventFile.get(ev);
                if (set == null) { set = new LinkedHashSet<String>(); namesByEventFile.put(ev, set); }
                set.add(name);
            }

            // Eventos: BG (20 bytes, script en +0) y objetos (32 bytes, script en +10)
            NARCArchive events = h.readNARC((String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "Events"));
            Map<Integer, Set<String>> namesByScript = new HashMap<Integer, Set<String>>();
            for (int e = 0; e < events.files.size(); e++) {
                Set<String> names = namesByEventFile.get(e);
                if (names == null) continue;
                byte[] b = events.files.get(e);
                if (b.length < 8) continue;
                int nBg = s32(b, 0);
                if (nBg < 0 || 4 + nBg * 20 + 4 > b.length) continue;
                for (int i = 0; i < nBg; i++) Gen5.addAll(namesByScript, u16(b, 4 + i * 20), names);
                int p = 4 + nBg * 20;
                int nObj = s32(b, p);
                if (nObj < 0 || p + 4 + nObj * 32 > b.length) continue;
                for (int i = 0; i < nObj; i++) Gen5.addAll(namesByScript, u16(b, p + 4 + i * 32 + 10), names);
            }
            for (int i = 0; i < items.size(); i++) {
                Set<String> names = namesByScript.get(scriptIds.get(i));
                if (names != null) items.get(i).locations.addAll(names);
            }
            return finish(h, items, (ItemList) c4.getField("allowedItems").get(null));
        }
    }

    // ------------------------------------------------------------------ Gen 6 (X/Y, Rubí Omega/Zafiro Alfa)
    // - Visibles: tabla de 12 bytes (FieldItemsScriptNumber) indexada por posición; en el mapa son NPCs cuyo script
    //   es 7000 + índice. La cola de la tabla son entradas de relleno ("Poción") que ningún mapa usa.
    // - Ocultos X/Y: tabla de 12 bytes (HiddenItemsScriptNumber) con un índice en +8; su zona está en una tabla de
    //   registros de 14 bytes del ejecutable (+2 posición, +4 índice, +12 zona).
    // - Ocultos ROZA: registros de 14 bytes del ejecutable (+2 objeto, +12 zona), los mismos que lee PokeRandoZX.
    // - Megapiedras de ROZA: PokeRandoZX las añade al final; no se conoce su zona.

    static class Gen6 {
        static List<LocatedItem> locate(Gen6RomHandler h) throws Exception {
            Object re = field(h, Gen6RomHandler.class, "romEntry");
            Class<?> rc = re.getClass();
            Class<?> c6 = Class.forName("com.dabomstew.pkrandom.constants.Gen6Constants");
            int romType = (Integer) field(re, rc, "romType");
            boolean xy = romType == c6.getField("Type_XY").getInt(null);
            byte[] code = (byte[]) field(h, Gen6RomHandler.class, "code");

            GARCArchive scripts = (GARCArchive) invoke(h, Abstract3DSRomHandler.class, "readGARC", new Class<?>[]{String.class, boolean.class},
                    (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "Scripts"), true);
            GARCArchive zonesGarc = (GARCArchive) invoke(h, Abstract3DSRomHandler.class, "readGARC", new Class<?>[]{String.class, boolean.class},
                    (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "WildPokemon"), false);
            int mapTable = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapTableFileOffset");
            List<String> english = zoneNames(h, re, rc, zonesGarc, mapTable, "TextStrings");
            List<String> spanish = zoneNames(h, re, rc, zonesGarc, mapTable, "TextStringsEs");

            // Zonas que contienen cada script de objeto visible (NPC con script 7000 + índice)
            Map<Integer, Set<Integer>> zonesByScript = new HashMap<Integer, Set<Integer>>();
            for (int z = 0; z < mapTable && z < zonesGarc.files.size(); z++) {
                byte[] b = zonesGarc.files.get(z).get(0);
                if (b.length < 20) continue;
                int o1 = s32(b, 8);
                if (o1 < 0 || o1 + 12 > b.length) continue;
                int nFurn = b[o1 + 4] & 0xFF, nNpc = b[o1 + 5] & 0xFF;
                int p = o1 + 12 + nFurn * 20;
                if (p + nNpc * 48 > b.length) continue;
                for (int i = 0; i < nNpc; i++) {
                    int script = u16(b, p + i * 48 + 10);
                    if (script < 7000 || script >= 8000) continue;
                    Set<Integer> set = zonesByScript.get(script);
                    if (set == null) { set = new TreeSet<Integer>(); zonesByScript.put(script, set); }
                    set.add(z);
                }
            }
            // Mapas "recopilatorio" (de pruebas): todos sus objetos están también en 3 o más zonas distintas -> se ignoran
            Map<Integer, Set<Integer>> scriptsByZone = new HashMap<Integer, Set<Integer>>();
            for (Map.Entry<Integer, Set<Integer>> e : zonesByScript.entrySet())
                for (int z : e.getValue()) {
                    Set<Integer> set = scriptsByZone.get(z);
                    if (set == null) { set = new HashSet<Integer>(); scriptsByZone.put(z, set); }
                    set.add(e.getKey());
                }
            Set<Integer> aggregators = new HashSet<Integer>();
            for (Map.Entry<Integer, Set<Integer>> e : scriptsByZone.entrySet()) {
                Set<Integer> partners = new HashSet<Integer>();
                boolean allShared = true;
                for (int sc : e.getValue()) {
                    Set<Integer> zs = zonesByScript.get(sc);
                    if (zs.size() < 2) allShared = false;
                    for (int z : zs) if (z != e.getKey()) partners.add(z);
                }
                if (allShared && partners.size() >= 3) aggregators.add(e.getKey());
            }

            List<LocatedItem> items = new ArrayList<LocatedItem>();
            int normalFile = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "FieldItemsScriptNumber");
            int normalOffset = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "FieldItemsOffset");
            byte[] data = new AMX(scripts.files.get(normalFile).get(0)).decData;
            for (int i = normalOffset, idx = 0; i < data.length; i += 12, idx++) {
                LocatedItem it = new LocatedItem();
                it.itemId = u16(data, i);
                Set<Integer> zs = zonesByScript.get(7000 + idx);
                if (zs == null) {
                    it.unused = true;
                } else {
                    Set<Integer> real = new TreeSet<Integer>(zs);
                    real.removeAll(aggregators);
                    for (int z : real.isEmpty() ? zs : real) addZone(it, z, english, spanish);
                }
                items.add(it);
            }

            if (xy) {
                int hiddenFile = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "HiddenItemsScriptNumber");
                int hiddenOffset = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "HiddenItemsOffset");
                byte[] hd = new AMX(scripts.files.get(hiddenFile).get(0)).decData;
                int count = (hd.length - hiddenOffset) / 12;
                Map<Integer, Integer> zoneByHiddenIndex = xyHiddenZones(code, count);
                for (int i = hiddenOffset; i < hd.length; i += 12) {
                    LocatedItem it = new LocatedItem();
                    it.itemId = u16(hd, i);
                    it.hidden = true;
                    Integer z = zoneByHiddenIndex.get(u16(hd, i + 8));
                    if (z != null) addZone(it, z, english, spanish);
                    items.add(it);
                }
            } else {
                String prefix = (String) c6.getField("hiddenItemsPrefixORAS").get(null);
                int count = c6.getField("hiddenItemCountORAS").getInt(null);
                int off = (Integer) invoke(h, Gen6RomHandler.class, "find", new Class<?>[]{byte[].class, String.class}, code, prefix);
                if (off > 0) {
                    off += prefix.length() / 2;
                    for (int i = 0; i < count; i++) {
                        LocatedItem it = new LocatedItem();
                        it.itemId = u16(code, off + i * 0xE + 2);
                        it.hidden = true;
                        addZone(it, u16(code, off + i * 0xE + 12), english, spanish);
                        items.add(it);
                    }
                }
                @SuppressWarnings("unchecked")
                List<Integer> megaStones = (List<Integer>) invoke(h, Gen6RomHandler.class, "getFieldMegaStonesORAS", new Class<?>[]{GARCArchive.class}, scripts);
                for (int m : megaStones) {
                    LocatedItem it = new LocatedItem();
                    it.itemId = m;
                    items.add(it);
                }
            }

            ItemList allowed = (ItemList) c6.getMethod("getAllowedItems", int.class).invoke(null, romType);
            return finish(h, items, allowed);
        }

        /** Busca en el ejecutable la tabla de posiciones de ocultos de X/Y: registros de 14 bytes con +2 = k y +4 = k + 1. */
        static Map<Integer, Integer> xyHiddenZones(byte[] code, int count) {
            Map<Integer, Integer> result = new HashMap<Integer, Integer>();
            int check = Math.min(count, 40);
            for (int p = 0; p + count * 14 <= code.length; p += 2) {
                if (u16(code, p + 2) != 0 || u16(code, p + 4) != 1) continue;
                boolean ok = true;
                for (int k = 1; k < check && ok; k++) ok = u16(code, p + k * 14 + 2) == k && u16(code, p + k * 14 + 4) == k + 1;
                if (!ok) continue;
                for (int k = 0; k < count; k++) result.put(u16(code, p + k * 14 + 4), u16(code, p + k * 14 + 12));
                return result;
            }
            return result;
        }

        /** Nombres de zona como en loadWildMapNames de PokeRandoZX (56 bytes por zona, índice de nombre en +0x1C). */
        static List<String> zoneNames(Gen6RomHandler h, Object re, Class<?> rc, GARCArchive zonesGarc, int mapTable, String textKey) {
            try {
                String file = (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, textKey);
                int idx = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapNamesTextOffset");
                int romType = (Integer) field(re, rc, "romType");
                GARCArchive garc = (GARCArchive) invoke(h, Abstract3DSRomHandler.class, "readGARC", new Class<?>[]{String.class, boolean.class}, file, true);
                List<String> all = new ArrayList<String>(N3DSTxtHandler.readTexts(garc.files.get(idx).get(0), true, romType));
                byte[] zd = zonesGarc.files.get(mapTable).get(0);
                List<String> names = new ArrayList<String>();
                for (int z = 0; z < mapTable; z++) {
                    int base = z * 56 + 0x1C;
                    int ni = (zd[base] & 0xFF) + 0x100 * (zd[base + 1] & 1);
                    names.add(ni < all.size() ? all.get(ni) : "");
                }
                return names;
            } catch (Throwable t) {
                return null;
            }
        }

        static void addZone(LocatedItem it, int zone, List<String> english, List<String> spanish) {
            if (english != null && zone < english.size() && !english.get(zone).isEmpty()) it.locations.add(english.get(zone));
            if (spanish != null && zone < spanish.size() && !spanish.get(zone).isEmpty()) it.localLocations.add(spanish.get(zone));
        }
    }

    // ------------------------------------------------------------------ Gen 7 (Sol/Luna, Ultrasol/Ultraluna)
    // PokeRandoZX guarda los objetos por área (archivo de encuentros i*11, sección 10 "EI") y dentro de cada
    // área hay una subsección por zona, en el mismo orden que las zonas del área. Los montones de bayas
    // (sección 11 "EB") cuentan también como objetos de campo (7 por montón).

    static class Gen7 {
        static List<LocatedItem> locate(Gen7RomHandler h) throws Exception {
            @SuppressWarnings("unchecked")
            List<Object> areas = (List<Object>) invoke(h, Gen7RomHandler.class, "getAreaData", new Class<?>[0]);
            GARCArchive enc = (GARCArchive) field(h, Gen7RomHandler.class, "encounterGarc");
            List<String> spanish = spanishLocationList(h);

            List<LocatedItem> items = new ArrayList<LocatedItem>();
            int nAreas = enc.files.size() / 11;
            for (int i = 0; i < nAreas; i++) {
                byte[][] ed = Mini.UnpackMini(enc.getFile(i * 11), "ED");
                if (ed == null) continue;
                Object area = areas.get(i);
                List<?> zones = (List<?>) field(area, area.getClass(), "zones");
                String areaName = (String) field(area, area.getClass(), "name");

                byte[][] ei = Mini.UnpackMini(ed[10], "EI");
                for (int z = 0; z < ei.length; z++) {
                    byte[] d = ei[z];
                    if (d.length == 0) continue;
                    int count = d[0];
                    for (int j = 0; j < count; j++) {
                        LocatedItem it = new LocatedItem();
                        it.itemId = u16(d, j * 64 + 52);
                        // +60: 2 = Poké Ball visible en el suelo, 0 = objeto oculto / brillo
                        it.hidden = u16(d, j * 64 + 60) == 0;
                        addZoneNames(it, zones, z, areaName, spanish);
                        items.add(it);
                    }
                }
                byte[][] eb = Mini.UnpackMini(ed[11], "EB");
                for (int z = 0; z < eb.length; z++) {
                    byte[] d = eb[z];
                    if (d.length == 0) continue;
                    int piles = d[0];
                    for (int j = 0; j < piles; j++) {
                        for (int k = 0; k < 7; k++) {
                            LocatedItem it = new LocatedItem();
                            it.itemId = u16(d, 4 + j * 68 + 54 + k * 2);
                            it.berryPile = true;
                            addZoneNames(it, zones, z, areaName, spanish);
                            items.add(it);
                        }
                    }
                }
            }
            Object re7 = field(h, Gen7RomHandler.class, "romEntry");
            int romType7 = (Integer) field(re7, re7.getClass(), "romType");
            ItemList allowed7 = (ItemList) Class.forName("com.dabomstew.pkrandom.constants.Gen7Constants").getMethod("getAllowedItems", int.class).invoke(null, romType7);
            return finish(h, items, allowed7);
        }

        static void addZoneNames(LocatedItem it, List<?> zones, int z, String areaName, List<String> spanish) throws Exception {
            if (z < zones.size()) {
                Object zone = zones.get(z);
                it.locations.add((String) field(zone, zone.getClass(), "locationName"));
                int parent = (Integer) field(zone, zone.getClass(), "parentMap");
                if (spanish != null && parent < spanish.size() && !spanish.get(parent).isEmpty()) it.localLocations.add(spanish.get(parent));
            } else if (areaName != null) {
                it.locations.add(areaName);
            }
        }

        /** Misma lógica que createGoodLocationList de PokeRandoZX, pero con los textos en español. */
        static List<String> spanishLocationList(Gen7RomHandler h) {
            try {
                Object re = field(h, Gen7RomHandler.class, "romEntry");
                Class<?> rc = re.getClass();
                String file = (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "TextStringsEs");
                int idx = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapNamesTextOffset");
                int romType = (Integer) field(re, rc, "romType");
                GARCArchive garc = (GARCArchive) invoke(h, Abstract3DSRomHandler.class, "readGARC", new Class<?>[]{String.class, boolean.class}, file, true);
                List<String> raw = new ArrayList<String>(N3DSTxtHandler.readTexts(garc.files.get(idx).get(0), true, romType));
                List<String> good = new ArrayList<String>(raw);
                for (int i = 0; i + 1 < raw.size(); i += 2) {
                    String sub = raw.get(i + 1);
                    if (!sub.isEmpty() && sub.charAt(0) != '[') good.set(i, good.get(i) + " (" + sub + ")");
                }
                return good;
            } catch (Throwable t) {
                return null;
            }
        }
    }

    // ------------------------------------------------------------------ Gen 5 (Negro/Blanco, Negro 2/Blanco 2)

    static class Gen5 {
        static final int NORMAL_SCRIPT_BASE = 7000;  // NPC "Poké Ball del suelo" -> script 7000 + n
        static final int HIDDEN_SCRIPT_BASE = 8000;  // mueble oculto -> script 8000 + n
        static final int ZONE_HEADER_SIZE = 48;

        static List<LocatedItem> locate(Gen5RomHandler h) throws Exception {
            Object re = field(h, Gen5RomHandler.class, "romEntry");
            Class<?> rc = re.getClass();
            NARCArchive scripts = (NARCArchive) field(h, Gen5RomHandler.class, "scriptNarc");
            int fileNormal = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "ItemBallsScriptOffset");
            int fileHidden = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "HiddenItemsScriptOffset");
            @SuppressWarnings("unchecked")
            Map<String, int[]> arrays = (Map<String, int[]>) field(re, rc, "arrayEntries");
            int[] skip = arrays.get("ItemBallsSkip");
            int[] skipH = arrays.get("HiddenItemsSkip");

            // 1. Recorrer los scripts igual que PokeRandoZX, guardando el número de script de cada objeto.
            List<LocatedItem> items = new ArrayList<LocatedItem>();
            List<Integer> scriptIds = new ArrayList<Integer>();
            byte[] f = scripts.files.get(fileNormal);
            int offset = 0, so = 0;
            while (true) {
                if (u16(f, offset) == 0xFD13) break;
                int inFile = s32(f, offset) + offset + 4;
                offset += 4;
                if (inFile > f.length) break;
                int pos = offset / 4 - 1;
                if (so < skip.length && skip[so] == pos) { so++; continue; }
                if (u16(f, inFile + 2) == 0x28 && u16(f, inFile + 4) == 0x800C) {
                    LocatedItem it = new LocatedItem();
                    it.itemId = u16(f, inFile + 6);
                    items.add(it);
                    scriptIds.add(NORMAL_SCRIPT_BASE + pos);
                }
            }
            byte[] fh = scripts.files.get(fileHidden);
            offset = 0; so = 0;
            while (true) {
                if (u16(fh, offset) == 0xFD13) break;
                int inFile = s32(fh, offset) + offset + 4;
                if (inFile > fh.length) break;
                offset += 4;
                int pos = offset / 4 - 1;
                // Mismo criterio que PokeRandoZX (compara la longitud de ItemBallsSkip con HiddenItemsSkip)
                if (so < skip.length && skipH[so] == pos) { so++; continue; }
                if (u16(fh, inFile + 2) == 0x2A && u16(fh, inFile + 4) == 0x8000) {
                    LocatedItem it = new LocatedItem();
                    it.itemId = u16(fh, inFile + 6);
                    it.hidden = true;
                    items.add(it);
                    scriptIds.add(HIDDEN_SCRIPT_BASE + pos);
                }
            }

            // 2. Nombres de zona: cabecera de zona -> archivo de entidades + índice de nombre
            String mapTableFile = (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "MapTableFile");
            String entityFiles = (String) invoke(re, rc, "getFile", new Class<?>[]{String.class}, "MapFiles");
            int namesText = (Integer) invoke(re, rc, "getInt", new Class<?>[]{String.class}, "MapNamesTextOffset");
            @SuppressWarnings("unchecked")
            List<String> mapNames = (List<String>) invoke(h, Gen5RomHandler.class, "getStrings", new Class<?>[]{boolean.class, int.class}, false, namesText);
            byte[] zones = h.readNARC(mapTableFile).files.get(0);
            NARCArchive entities = h.readNARC(entityFiles);

            Map<Integer, Set<String>> namesByEntityFile = new HashMap<Integer, Set<String>>();
            for (int z = 0; z < zones.length / ZONE_HEADER_SIZE; z++) {
                int base = z * ZONE_HEADER_SIZE;
                int entityIdx = u16(zones, base + 22);
                int nameIdx = zones[base + 26] & 0xFF;
                String name = nameIdx < mapNames.size() ? mapNames.get(nameIdx).trim() : "";
                if (name.isEmpty()) continue;
                Set<String> set = namesByEntityFile.get(entityIdx);
                if (set == null) { set = new LinkedHashSet<String>(); namesByEntityFile.put(entityIdx, set); }
                set.add(name);
            }

            // 3. Entidades: qué archivo usa cada script de objeto
            Map<Integer, Set<String>> namesByScript = new HashMap<Integer, Set<String>>();
            for (int e = 0; e < entities.files.size(); e++) {
                byte[] b = entities.files.get(e);
                if (b.length < 8) continue;
                int nFurn = b[4] & 0xFF, nNpc = b[5] & 0xFF;
                if (8 + nFurn * 20 + nNpc * 36 > b.length) continue;
                Set<String> names = namesByEntityFile.get(e);
                if (names == null) continue;
                for (int i = 0; i < nFurn; i++) addAll(namesByScript, u16(b, 8 + i * 20), names);
                for (int i = 0; i < nNpc; i++) addAll(namesByScript, u16(b, 8 + nFurn * 20 + i * 36 + 10), names);
            }
            for (int i = 0; i < items.size(); i++) {
                Set<String> names = namesByScript.get(scriptIds.get(i));
                if (names != null) items.get(i).locations.addAll(names);
            }
            return finish(h, items, (ItemList) Class.forName("com.dabomstew.pkrandom.constants.Gen5Constants").getField("allowedItems").get(null));
        }

        static void addAll(Map<Integer, Set<String>> map, int script, Set<String> names) {
            Set<String> s = map.get(script);
            if (s == null) { s = new LinkedHashSet<String>(); map.put(script, s); }
            s.addAll(names);
        }
    }
}
