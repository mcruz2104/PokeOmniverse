using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

public record SwitchGameInfo(string Title, int Generation, string Engine, string TitleId, string VersionSuffix);

/// <summary>
/// Service dedicated to analyzing and identifying Nintendo Switch Pokémon games
/// without altering or interfering with the legacy NDS/3DS pipeline.
/// </summary>
public static class SwitchRomService
{
    public static readonly Dictionary<string, SwitchGameInfo> KnownTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        // Gen 7.5 - Let's Go
        { "010003F003A34000", new("Pokemon Let's Go, Pikachu!", 7, "Unity", "010003F003A34000", "LGP") },
        { "0100187003A36000", new("Pokemon Let's Go, Eevee!", 7, "Unity", "0100187003A36000", "LGE") },

        // Gen 8 - Sword & Shield
        { "0100ABF008968000", new("Pokemon Sword", 8, "FlatBuffers", "0100ABF008968000", "SW") },
        { "01008DB008C2C000", new("Pokemon Shield", 8, "FlatBuffers", "01008DB008C2C000", "SH") },

        // Gen 8 - Brilliant Diamond & Shining Pearl
        { "0100000011D90000", new("Pokemon Brilliant Diamond", 8, "Unity_IL2CPP", "0100000011D90000", "BD") },
        { "010018E011D92000", new("Pokemon Shining Pearl", 8, "Unity_IL2CPP", "010018E011D92000", "SP") },

        // Gen 8 - Legends: Arceus
        { "01001F5010DFA000", new("Pokemon Legends: Arceus", 8, "FlatBuffers", "01001F5010DFA000", "LA") },

        // Gen 9 - Scarlet & Violet
        { "0100A3D008C5C000", new("Pokemon Scarlet", 9, "FlatBuffers", "0100A3D008C5C000", "SC") },
        { "01008F6008C5E000", new("Pokemon Violet", 9, "FlatBuffers", "01008F6008C5E000", "VI") },

        // Gen 9 - Legends: Z-A
        { "0100F43008C44000", new("Pokemon Legends: Z-A", 9, "FlatBuffers", "0100F43008C44000", "ZA") }
    };

    /// <summary>Mensaje de los editores (Pokédex, estáticos, tiendas, objetos) con un juego de Switch.</summary>
    public const string NoDirectEditMessage =
        "Los juegos de Switch no se pueden editar directamente: la NSP/XCI no se modifica nunca.\n\n" +
        "Para cambiar Espada/Escudo usa el randomizer, que genera un mod LayeredFS para Ryujinx o la SD.";

    /// <summary>¿Es un juego de Switch (NSP/XCI)? Por extensión o por la cabecera del archivo.</summary>
    public static bool IsSwitchRomPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string ext = Path.GetExtension(path);
        return ext.Equals(".nsp", StringComparison.OrdinalIgnoreCase) || ext.Equals(".xci", StringComparison.OrdinalIgnoreCase)
            || IsSwitchContainer(path);
    }

    /// <summary>
    /// Checks if a file has a valid Nintendo Switch container header (PFS0 for NSP, HEAD for XCI).
    /// </summary>
    public static bool IsSwitchContainer(string filePath)
    {
        if (!File.Exists(filePath)) return false;
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            byte[] magic = new byte[4];
            if (fs.Read(magic, 0, 4) < 4) return false;
            string magicStr = Encoding.ASCII.GetString(magic);

            if (magicStr == "PFS0") return true; // NSP

            // XCI has HEAD magic at offset 0x100
            if (fs.Length >= 0x200)
            {
                fs.Seek(0x100, SeekOrigin.Begin);
                if (fs.Read(magic, 0, 4) == 4 && Encoding.ASCII.GetString(magic) == "HEAD")
                {
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Deep-inspects an NSP container to extract the exact TitleID and metadata from its cnmt.xml,
    /// identifying the game accurately even if the filename does not contain the TitleID.
    /// </summary>
    public static SwitchGameInfo? InspectNspContainer(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            byte[] magic = new byte[4];
            if (fs.Read(magic, 0, 4) < 4 || Encoding.ASCII.GetString(magic) != "PFS0")
                return null;

            byte[] buf4 = new byte[4];
            fs.ReadExactly(buf4, 0, 4);
            int numFiles = BitConverter.ToInt32(buf4, 0);

            fs.ReadExactly(buf4, 0, 4);
            int stringTableSize = BitConverter.ToInt32(buf4, 0);

            fs.Seek(4, SeekOrigin.Current); // reserved

            var entries = new List<(long offset, long size, int nameOffset)>();
            byte[] entryBuf = new byte[24];
            for (int i = 0; i < numFiles; i++)
            {
                fs.ReadExactly(entryBuf, 0, 24);
                long dataOffset = BitConverter.ToInt64(entryBuf, 0);
                long fileSize = BitConverter.ToInt64(entryBuf, 8);
                int nameOffset = BitConverter.ToInt32(entryBuf, 16);
                entries.Add((dataOffset, fileSize, nameOffset));
            }

            byte[] stringTable = new byte[stringTableSize];
            fs.ReadExactly(stringTable, 0, stringTableSize);
            long headerSize = 16 + (numFiles * 24) + stringTableSize;

            foreach (var entry in entries)
            {
                int end = Array.IndexOf(stringTable, (byte)0, entry.nameOffset);
                if (end < 0) end = stringTable.Length;
                string name = Encoding.UTF8.GetString(stringTable, entry.nameOffset, end - entry.nameOffset);

                if (name.EndsWith(".cnmt.xml", StringComparison.OrdinalIgnoreCase))
                {
                    fs.Seek(headerSize + entry.offset, SeekOrigin.Begin);
                    byte[] xmlBytes = new byte[entry.size];
                    fs.ReadExactly(xmlBytes, 0, (int)entry.size);
                    string xml = Encoding.UTF8.GetString(xmlBytes);

                    var match = System.Text.RegularExpressions.Regex.Match(xml, @"<Id>0x([0-9a-fA-F]+)</Id>");
                    if (match.Success)
                    {
                        string id = match.Groups[1].Value.ToUpperInvariant().PadLeft(16, '0');
                        if (KnownTitles.TryGetValue(id, out var info))
                            return info;
                    }
                }
            }
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Identifies a Switch RomFS folder by examining internal file fingerprints.
    /// </summary>
    public static SwitchGameInfo? IdentifyRomFsFolder(string dirPath)
    {
        if (!Directory.Exists(dirPath)) return null;

        // Normalize: if the user picked the parent folder containing a 'romfs' subfolder
        string romfs = Directory.Exists(Path.Combine(dirPath, "romfs"))
            ? Path.Combine(dirPath, "romfs")
            : dirPath;

        // 1. Sword & Shield check
        if (Directory.Exists(Path.Combine(romfs, "bin", "pokedata")) || File.Exists(Path.Combine(romfs, "bin", "pokedata", "pkm_personal_sw.bin")))
        {
            return KnownTitles["0100ABF008968000"];
        }
        if (File.Exists(Path.Combine(romfs, "bin", "pokedata", "pkm_personal_sh.bin")))
        {
            return KnownTitles["01008DB008C2C000"];
        }

        // 2. Scarlet & Violet check
        if (Directory.Exists(Path.Combine(romfs, "world", "scene")) || File.Exists(Path.Combine(romfs, "bin", "pokedata", "pkm_personal_sc.bin")))
        {
            return KnownTitles["0100A3D008C5C000"];
        }
        if (File.Exists(Path.Combine(romfs, "bin", "pokedata", "pkm_personal_vi.bin")))
        {
            return KnownTitles["01008F6008C5E000"];
        }

        // 3. Legends: Arceus check
        if (Directory.Exists(Path.Combine(romfs, "arc")) || File.Exists(Path.Combine(romfs, "bin", "pokedata", "pkm_personal_la.bin")))
        {
            return KnownTitles["01001F5010DFA000"];
        }

        // 4. BDSP check (Unity StreamingAssets)
        if (Directory.Exists(Path.Combine(romfs, "Data", "StreamingAssets")))
        {
            return KnownTitles["0100000011D90000"];
        }

        // 5. TitleID in folder name
        foreach (var kvp in KnownTitles)
        {
            if (dirPath.Contains(kvp.Key, StringComparison.OrdinalIgnoreCase))
            {
                return kvp.Value;
            }
        }

        return null;
    }
}
