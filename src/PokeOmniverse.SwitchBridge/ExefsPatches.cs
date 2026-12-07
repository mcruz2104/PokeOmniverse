using LibHac.Fs;
using LibHac.FsSystem;
using LibHac.Loader;
using LibHac.Tools.FsSystem;

namespace PokeOmniverse.SwitchBridge;

/// <summary>
/// Parches del ejecutable (exefs/main) que se entregan como IPS por build ID, el formato que
/// cargan Ryujinx y Atmosphere desde &lt;mod&gt;/exefs/&lt;BUILDID&gt;.ips.
/// </summary>
public static class ExefsPatches
{
    /// <summary>Las direcciones de un IPS de NSO cuentan la cabecera (0x100 bytes).</summary>
    private const int NsoHeaderSize = 0x100;

    // Espada/Escudo: al abrir la caja de un intercambio con NPC (native CallFieldTradeBox_),
    // el juego copia el filtro (especie/forma/naturaleza pedidas) y lo marca como activo:
    //     orr  w8, wzr, #1
    //     strb w8, [x20, #0x1fc]
    // Con "mov w8, wzr" el filtro queda apagado y la caja deja elegir cualquier Pokémon.
    // El intercambio en sí (CallFieldTradeDemo_) no vuelve a mirar la especie.
    // Ese código solo lo usan los intercambios (Escudo 1.3.2: main + 0xDDF14C).
    private static readonly byte[] TradeFilterOn = { 0xE8, 0x03, 0x00, 0x32, 0x88, 0xF2, 0x07, 0x39 };
    private static readonly byte[] TradeFilterOff = { 0xE8, 0x03, 0x1F, 0x2A };

    /// <summary>
    /// Busca en el main el sitio donde se activa el filtro de los intercambios y devuelve el
    /// IPS (nombre de archivo → contenido) que lo apaga, o null si no aparece una única vez.
    /// </summary>
    public static (string FileName, byte[] Ips)? AnyPokemonTrades(string mainPath, out string detail)
    {
        if (!File.Exists(mainPath)) { detail = "no está exefs/main"; return null; }

        using var storage = new LocalStorage(mainPath, FileAccess.Read);
        using var file = storage.AsFile(OpenMode.Read);
        var reader = new NsoReader();
        reader.Initialize(file).ThrowIfFailure();

        var header = reader.Header;
        int textSize = (int)header.Segments[0].Size;
        byte[] text = new byte[textSize];
        reader.ReadSegment(NsoReader.SegmentType.Text, text).ThrowIfFailure();
        uint textOffset = header.Segments[0].MemoryOffset;

        var hits = new List<int>();
        for (int i = 0; i + TradeFilterOn.Length <= text.Length && hits.Count < 2; i += 4)
            if (text.AsSpan(i, TradeFilterOn.Length).SequenceEqual(TradeFilterOn)) hits.Add(i);
        if (hits.Count != 1)
        {
            detail = hits.Count == 0 ? "no se encontró el filtro de intercambios en el ejecutable"
                                     : "el filtro de intercambios aparece más de una vez en el ejecutable";
            return null;
        }

        int address = (int)(textOffset + hits[0]) + NsoHeaderSize;
        string buildId = Convert.ToHexString(header.ModuleId.ItemsRo.ToArray()[..20]);
        detail = $"main + 0x{textOffset + hits[0]:X} (build {buildId})";
        return (buildId + ".ips", BuildIps(address, TradeFilterOff));
    }

    /// <summary>IPS clásico: "PATCH", registros (dirección de 3 bytes, tamaño de 2) y "EOF".</summary>
    private static byte[] BuildIps(int address, byte[] data)
    {
        if (address > 0xFFFFFF) throw new InvalidOperationException("Dirección fuera del rango de un IPS.");
        using var ms = new MemoryStream();
        ms.Write("PATCH"u8);
        ms.WriteByte((byte)(address >> 16)); ms.WriteByte((byte)(address >> 8)); ms.WriteByte((byte)address);
        ms.WriteByte((byte)(data.Length >> 8)); ms.WriteByte((byte)data.Length);
        ms.Write(data);
        ms.Write("EOF"u8);
        return ms.ToArray();
    }
}
