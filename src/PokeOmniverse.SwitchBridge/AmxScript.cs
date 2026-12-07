using System.Buffers.Binary;

namespace PokeOmniverse.SwitchBridge;

/// <summary>
/// Script de Espada/Escudo (bin/script/amx/*.amx): módulo Pawn de 64 bits con el código
/// guardado en "codificación compacta" (cada celda de 8 bytes ocupa de 1 a 10 bytes: 7 bits
/// por byte, el bit 0x80 dice que sigue, y el 0x40 del primer byte es el signo).
/// Se decodifica entero y, al guardar, solo se vuelven a codificar las celdas cambiadas:
/// el resto conserva sus bytes originales.
/// </summary>
public sealed class AmxScript
{
    public const string RomfsFolder = "bin/script/amx";

    // Instrucciones (opcodes) que interesan.
    public const int OpPushC = 39;        // push.c <valor de 64 bits en la celda siguiente>
    public const int OpSysreqN = 135;     // sysreq.n <nativa> <bytes de argumentos>
    public const int OpPushPC = 0xBC;     // push.c empaquetado: (valor << 32) | 0xBC

    private readonly byte[] _original;
    private readonly int _cod;
    private readonly (int Start, int End)[] _spans;
    private readonly long[] _cells;
    private readonly HashSet<int> _changed = new();

    public string Name { get; }
    public IReadOnlyList<long> Cells => _cells;
    /// <summary>Celdas de código (las siguientes son la sección de datos).</summary>
    public int CodeCells => (BinaryPrimitives.ReadInt32LittleEndian(_original.AsSpan(16)) - _cod) / 8;
    public bool Changed => _changed.Count > 0;

    private AmxScript(string name, byte[] data, int cod, long[] cells, (int, int)[] spans)
    {
        Name = name;
        _original = data;
        _cod = cod;
        _cells = cells;
        _spans = spans;
    }

    /// <summary>Lee un script; null si no es un módulo Pawn compacto de 64 bits o el decodificado no cuadra.</summary>
    public static AmxScript? TryLoad(string name, byte[] data)
    {
        if (data.Length < 0x20) return null;
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(data);
        ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8));
        int cod = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        int hea = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(20));
        if (magic != 0xF1E1 || (flags & 0x04) == 0 || size != data.Length || cod <= 0 || cod >= data.Length || hea <= cod) return null;

        var cells = new List<long>((hea - cod) / 8);
        var spans = new List<(int, int)>((hea - cod) / 8);
        int start = cod;
        long c = 0;
        int bits = 0;
        for (int i = cod; i < data.Length; i++)
        {
            c = (c << 7) | (long)(data[i] & 0x7F);
            bits += 7;
            if ((data[i] & 0x80) != 0) continue;
            if ((data[start] & 0x40) != 0 && bits < 64) c |= -1L << bits;
            cells.Add(c);
            spans.Add((start, i + 1));
            c = 0;
            bits = 0;
            start = i + 1;
        }
        // Si el número de celdas no es el que dice la cabecera, el decodificado ha derrapado.
        if (start != data.Length || cells.Count != (hea - cod) / 8) return null;
        return new AmxScript(name, data, cod, cells.ToArray(), spans.ToArray());
    }

    /// <summary>
    /// Hash del nombre de la nativa n.º <paramref name="index"/> de este script (la numeración
    /// cambia de un script a otro; el hash no). Cada entrada: dirección (8 bytes) + hash (4).
    /// </summary>
    public uint NativeHash(int index)
    {
        int natives = BinaryPrimitives.ReadInt32LittleEndian(_original.AsSpan(36));
        int libraries = BinaryPrimitives.ReadInt32LittleEndian(_original.AsSpan(40));
        int defsize = BinaryPrimitives.ReadUInt16LittleEndian(_original.AsSpan(10));
        int pos = natives + index * defsize + 8;
        return index >= 0 && pos + 4 <= libraries ? BinaryPrimitives.ReadUInt32LittleEndian(_original.AsSpan(pos)) : 0;
    }

    public static int Opcode(long cell) => (int)(cell & 0xFFFFFFFF);
    public static int PackedValue(long cell) => (int)(cell >> 32);

    /// <summary>Cambia el valor de un push.c empaquetado (la celda guarda valor y opcode juntos).</summary>
    public void SetPackedValue(int index, int value)
    {
        long cell = ((long)value << 32) | (uint)Opcode(_cells[index]);
        if (cell == _cells[index]) return;
        _cells[index] = cell;
        _changed.Add(index);
    }

    /// <summary>Cambia una celda entera (p. ej. el operando de un push.c sin empaquetar).</summary>
    public void SetCell(int index, long value)
    {
        if (_cells[index] == value) return;
        _cells[index] = value;
        _changed.Add(index);
    }

    public byte[] Write()
    {
        if (_changed.Count == 0) return _original;
        using var ms = new MemoryStream(_original.Length + 16);
        ms.Write(_original, 0, _cod);
        Span<byte> buf = stackalloc byte[10];
        for (int i = 0; i < _cells.Length; i++)
        {
            if (_changed.Contains(i))
            {
                int n = Encode(_cells[i], buf);
                ms.Write(buf[..n]);
            }
            else
            {
                var (s, e) = _spans[i];
                ms.Write(_original, s, e - s);
            }
        }
        var result = ms.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(result, (uint)result.Length);
        return result;
    }

    /// <summary>Codificación compacta mínima de una celda (la misma que usa Pawn).</summary>
    public static int Encode(long value, Span<byte> buf)
    {
        int n = 1;
        while (n < 10)
        {
            int bits = 7 * n;
            long min = -(1L << (bits - 1)), max = (1L << (bits - 1)) - 1;
            if (value >= min && value <= max) break;
            n++;
        }
        for (int i = 0; i < n; i++)
        {
            int shift = 7 * (n - 1 - i);
            byte b = (byte)((shift >= 64 ? (value < 0 ? -1L : 0L) : value >> shift) & 0x7F);
            if (i < n - 1) b |= 0x80;
            buf[i] = b;
        }
        return n;
    }
}
