namespace PokeOmniverse.SwitchBridge;

/// <summary>
/// Regalos de objetos que hacen los personajes en los scripts de Espada/Escudo (líderes de
/// gimnasio, Paul, personajes de las ciudades…). Los patrones salen de analizar los scripts:
/// <list type="bullet">
/// <item>Regalo directo: <c>push.c cantidad; push.c objeto; sysreq.n DarObjeto</c>. El mismo par
/// (cantidad, objeto) aparece antes en el script como argumento del mensaje "Has obtenido…";
/// se cambia también para que el texto cuadre.</item>
/// <item>Regalo por plantilla (eventos secundarios): <c>push.c cantidad; push.c objeto</c> seguido
/// de la instrucción 146, que pasa los argumentos a la función común del script.</item>
/// <item>Regalo por plantilla con la instrucción 190. Ese patrón también es código repetido en
/// decenas de scripts (siempre con el mismo valor), así que solo cuenta si el valor sale en
/// muy pocos scripts.</item>
/// </list>
/// </summary>
public static class ScriptItemGifts
{
    /// <summary>Hash del nombre de la nativa que mete un objeto en la mochila (cantidad, objeto).</summary>
    public const uint GiveItemNative = 0x8D631FFE;
    private const int OpTemplateArgs = 146;
    private const int OpTemplateArgs2 = 190;
    private const int MaxBoilerplateScripts = 2;

    /// <summary>Un regalo: el objeto está en una o varias celdas (el regalo y su mensaje).</summary>
    public sealed record Gift(AmxScript Script, int[] Cells, int Item, int Quantity, string Kind);

    public static List<Gift> Find(IEnumerable<AmxScript> scripts, Func<int, bool> wanted)
    {
        var all = scripts.ToList();
        var gifts = new List<Gift>();

        // Cuántos scripts tienen cada (objeto, instrucción 190): si son muchos, es código repetido.
        var spread = new Dictionary<int, HashSet<string>>();
        foreach (var s in all)
            foreach (int k in Pairs(s, wanted))
                if (Next(s, k) == OpTemplateArgs2)
                    (spread.TryGetValue(Value(s, k), out var set) ? set : spread[Value(s, k)] = new()).Add(s.Name);

        foreach (var s in all)
        {
            var c = s.Cells;
            var direct = new List<(int Cell, int Qty, int Item)>();
            var template = new List<int>();
            foreach (int k in Pairs(s, wanted))
            {
                int next = Next(s, k);
                if (c[k + 1] == AmxScript.OpSysreqN && k + 2 < c.Count && s.NativeHash((int)c[k + 2]) == GiveItemNative)
                    direct.Add((k, AmxScript.PackedValue(c[k - 1]), Value(s, k)));
                else if (next == OpTemplateArgs)
                    template.Add(k);
                else if (next == OpTemplateArgs2 && spread[Value(s, k)].Count <= MaxBoilerplateScripts
                         && (s.Name.StartsWith("sub_event") || s.Name.StartsWith("main_event")))
                    template.Add(k);
            }

            foreach (var (cell, qty, item) in direct)
            {
                // El mensaje: el mismo par (cantidad, objeto) seguido de un push.c sin empaquetar.
                var cells = new List<int> { cell };
                foreach (int k in Pairs(s, wanted))
                    if (k != cell && Value(s, k) == item && AmxScript.PackedValue(c[k - 1]) == qty && c[k + 1] == AmxScript.OpPushC)
                        cells.Add(k);
                gifts.Add(new Gift(s, cells.ToArray(), item, qty, "regalo"));
            }
            foreach (int k in template)
                gifts.Add(new Gift(s, new[] { k }, Value(s, k), AmxScript.PackedValue(c[k - 1]), "regalo"));
        }
        return gifts;
    }

    /// <summary>Posiciones k donde hay push.c cantidad (1-9) seguido de push.c objeto buscado.</summary>
    private static IEnumerable<int> Pairs(AmxScript s, Func<int, bool> wanted)
    {
        var c = s.Cells;
        for (int k = 1; k + 2 < s.CodeCells; k++)
        {
            if (AmxScript.Opcode(c[k]) != AmxScript.OpPushPC || AmxScript.Opcode(c[k - 1]) != AmxScript.OpPushPC) continue;
            int qty = AmxScript.PackedValue(c[k - 1]);
            if (qty is < 1 or > 9 || !wanted(AmxScript.PackedValue(c[k]))) continue;
            yield return k;
        }
    }

    private static int Value(AmxScript s, int k) => AmxScript.PackedValue(s.Cells[k]);
    private static int Next(AmxScript s, int k) => AmxScript.Opcode(s.Cells[k + 1]);
}
