import java.util.*;
import com.dabomstew.pkrandom.romhandlers.*;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.newnds.NARCArchive;

/**
 * "Intercambio prodigioso": los NPC de intercambio aceptan cualquier Pokemon del equipo.
 * Parchea en memoria el scriptNarc de ZX (se escribe al guardar la ROM).
 * Gen 4: GetNPCTradeRequestedSpecies X; CompareVarToVar A, X; GoToIf ...  ->  CompareVarToVar A, A.
 * Gen 5: TradeVerify(R, id, slot) -> StoreInVar R, 1 (ver patchGen5).
 */
public class PokeOmniTradePatcher {
    static int u16(byte[] b, int o) { return (b[o] & 0xFF) | ((b[o + 1] & 0xFF) << 8); }
    static void w16(byte[] b, int o, int v) { b[o] = (byte) v; b[o + 1] = (byte) (v >> 8); }

    /** Devuelve el numero de comprobaciones neutralizadas, o -1 si la generacion no esta soportada. */
    public static int patch(RomHandler h) throws Exception {
        if (h instanceof Gen4RomHandler) return patchGen4(scripts(h));
        if (h instanceof Gen5RomHandler) return patchGen5(h, scripts(h));
        if (h instanceof Gen6RomHandler) return patchGen6(h);
        if (h instanceof Gen7RomHandler) return patchGen7(h);
        return -1;
    }

    static NARCArchive scripts(RomHandler h) throws Exception {
        return (NARCArchive) PokeOmniItemLocator.field(h, h.getClass(), "scriptNarc");
    }

    static int patchGen4(NARCArchive scr) {
        int n = 0;
        for (byte[] b : scr.files) {
            if (b == null) continue;
            for (int p = 0; p + 13 <= b.length; p++) {
                int op = u16(b, p);
                if (op != 0x228 && op != 0x1D8) continue;              // DPPt / HGSS GetNPCTradeRequestedSpecies
                int x = u16(b, p + 2), a = u16(b, p + 6);
                if (x < 0x8000 || a < 0x8000 || a == x) continue;
                if (u16(b, p + 4) != 0x12 || u16(b, p + 8) != x || u16(b, p + 10) != 0x1C) continue;
                w16(b, p + 8, a);
                n++;
            }
        }
        return n;
    }

    /**
     * Gen 5: ... SelectParty(cancel, slot); TradeVerify(R, tradeId, slot); PushVar R; PushConst 0; Compare; Jump ...
     *        luego TradeExecute(tradeId, slot) con opcode = verify - 1 (BW: 0x1BF / 0x1BE).
     * Se sustituye TradeVerify (8 bytes) por StoreInVar R, 1 + Nop.
     */
    static int patchGen5(RomHandler h, NARCArchive scr) {
        int n = 0;
        for (byte[] b : scr.files) {
            if (b == null) continue;
            for (int p = 0; p + 18 <= b.length; p++) {
                int op = u16(b, p), r = u16(b, p + 2), t = u16(b, p + 4), s = u16(b, p + 6);
                if (op < 0x100 || op > 0x300 || r < 0x8000 || t > 0xFF || s < 0x8000 || r == s) continue;
                if (u16(b, p + 8) != 0x09 || u16(b, p + 10) != r || u16(b, p + 12) != 0x08 || u16(b, p + 14) != 0 || u16(b, p + 16) != 0x11) continue;
                boolean exec = false;
                for (int q = p + 18; q + 6 <= b.length && q < p + 400 && !exec; q++)
                    exec = u16(b, q) == op - 1 && u16(b, q + 2) == t && u16(b, q + 4) == s;
                if (!exec) continue;
                w16(b, p, 0x28); w16(b, p + 2, r); w16(b, p + 4, 1); w16(b, p + 6, 0);
                n++;
            }
        }
        return n;
    }

    /**
     * Gen 6: tabla de intercambios en code.bin (36 bytes, especie pedida en +0x20). El juego trata la especie
     * pedida 0 como "cualquiera" (funcion nativa ldrh [+0x20]; cmp #0; moveq #1, y XY ya trae entradas con 0).
     */
    static int patchGen6(RomHandler h) throws Exception {
        byte[] code = (byte[]) PokeOmniItemLocator.field(h, h.getClass(), "code");
        Object re = PokeOmniItemLocator.field(h, h.getClass(), "romEntry");
        int romType = (Integer) PokeOmniItemLocator.field(re, re.getClass(), "romType");
        String prefix = (String) com.dabomstew.pkrandom.constants.Gen6Constants.class
                .getMethod("getIngameTradesPrefix", int.class).invoke(null, romType);
        java.lang.reflect.Method find = Gen6RomHandler.class.getDeclaredMethod("find", byte[].class, String.class);
        find.setAccessible(true);
        int off = (Integer) find.invoke(h, code, prefix);
        if (off <= 0) return 0;
        off += prefix.length() / 2;
        int count = h.getIngameTrades().size(), n = 0;
        for (int i = 0; i < count; i++) {
            int o = off + i * 0x24 + 0x20;
            w16(code, o, 0); n++;
        }
        return n;
    }

    /** Gen 7 (EXPERIMENTAL, sin verificar en juego): mismo criterio, archivo 4 del GARC StaticPokemon, +0x2C. */
    static int patchGen7(RomHandler h) throws Exception {
        Object re = PokeOmniItemLocator.field(h, h.getClass(), "romEntry");
        java.lang.reflect.Method gf = re.getClass().getDeclaredMethod("getFile", String.class);
        gf.setAccessible(true);
        String path = (String) gf.invoke(re, "StaticPokemon");
        java.lang.reflect.Method rg = method(h, "readGARC", String.class, boolean.class);
        java.lang.reflect.Method wg = method(h, "writeGARC", String.class, com.dabomstew.pkrandom.ctr.GARCArchive.class);
        com.dabomstew.pkrandom.ctr.GARCArchive g = (com.dabomstew.pkrandom.ctr.GARCArchive) rg.invoke(h, path, true);
        byte[] t = g.files.get(4).get(0);
        int n = 0;
        for (int i = 0; i < t.length / 0x34; i++) {
            int o = i * 0x34 + 0x2C;
            w16(t, o, 0); n++;
        }
        wg.invoke(h, path, g);
        return n;
    }

    static java.lang.reflect.Method method(Object o, String name, Class<?>... types) throws NoSuchMethodException {
        for (Class<?> c = o.getClass(); c != null; c = c.getSuperclass()) {
            try { java.lang.reflect.Method m = c.getDeclaredMethod(name, types); m.setAccessible(true); return m; }
            catch (NoSuchMethodException ignored) {}
        }
        throw new NoSuchMethodException(name);
    }

    public static void main(String[] a) throws Exception {
        java.io.PrintStream out = System.out;
        System.setOut(new java.io.PrintStream(new java.io.OutputStream() { public void write(int b) {} }));
        for (String rom : a) {
            RomHandler h = PokeOmniInspector.getHandlerForRom(rom); h.loadRom(rom);
            out.println(new java.io.File(rom).getName() + ": trades=" + h.getIngameTrades().size() + " parcheados=" + patch(h));
        }
    }
}
