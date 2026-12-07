using System.Text;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

public class RomDetector
{
    private static readonly Dictionary<string, (string Title, int Gen, string Platform)> GbaGames = new(StringComparer.OrdinalIgnoreCase)
    {
        { "BPRE", ("Pokemon FireRed", 3, "GBA") },
        { "BPGE", ("Pokemon LeafGreen", 3, "GBA") },
        { "BPEE", ("Pokemon Emerald", 3, "GBA") },
        { "AXVE", ("Pokemon Ruby", 3, "GBA") },
        { "AXPE", ("Pokemon Sapphire", 3, "GBA") }
    };

    private static readonly Dictionary<string, (string Title, int Gen, string Platform)> NdsGames = new(StringComparer.OrdinalIgnoreCase)
    {
        { "ADAE", ("Pokemon Diamond", 4, "NDS") },
        { "APAE", ("Pokemon Pearl", 4, "NDS") },
        { "CPUE", ("Pokemon Platinum", 4, "NDS") },
        { "IPKE", ("Pokemon HeartGold", 4, "NDS") },
        { "IPGE", ("Pokemon SoulSilver", 4, "NDS") },
        { "IRBO", ("Pokemon Black", 5, "NDS") },
        { "IRAO", ("Pokemon White", 5, "NDS") },
        { "IREO", ("Pokemon Black 2", 5, "NDS") },
        { "IRDO", ("Pokemon White 2", 5, "NDS") }
    };

    private static readonly Dictionary<string, (string Title, int Gen)> ThreeDsGames = new(StringComparer.OrdinalIgnoreCase)
    {
        { "CTR-P-EKJA", ("Pokemon X", 6) },
        { "CTR-P-EK2A", ("Pokemon Y", 6) },
        { "CTR-P-ECRA", ("Pokemon Omega Ruby", 6) },
        { "CTR-P-ECLA", ("Pokemon Alpha Sapphire", 6) },
        { "CTR-P-BNDA", ("Pokemon Sun", 7) },
        { "CTR-P-BNEA", ("Pokemon Moon", 7) },
        { "CTR-P-A2AA", ("Pokemon Ultra Sun", 7) },
        { "CTR-P-A2BA", ("Pokemon Ultra Moon", 7) }
    };

    /// <summary>Último recurso cuando la ROM 3DS no trae código de producto legible: adivinar por el nombre del archivo.</summary>
    public static string? GuessThreeDsCodeFromFileName(string fnLow)
    {
        bool moon = fnLow.Contains("luna") || fnLow.Contains("moon");
        if (fnLow.Contains("ultra")) return moon ? "CTR-P-A2BA" : "CTR-P-A2AA";
        if (fnLow.Contains("zafiro") || fnLow.Contains("sapphire")) return "CTR-P-ECLA";
        if (fnLow.Contains("rubi") || fnLow.Contains("rubí") || fnLow.Contains("ruby")) return "CTR-P-ECRA";
        if (moon) return "CTR-P-BNEA";
        if (fnLow.Contains(" sol") || fnLow.Contains("sun")) return "CTR-P-BNDA";
        if (fnLow.Contains("pokemon y") || fnLow.Contains("edicion y") || fnLow.Contains("pokémon y")) return "CTR-P-EK2A";
        if (fnLow.Contains("pokemon x") || fnLow.Contains("edicion x") || fnLow.Contains("pokémon x")) return "CTR-P-EKJA";
        return null;
    }

    private static readonly Dictionary<string, (string Title, int Gen, string Platform)> SwitchGames = new(StringComparer.OrdinalIgnoreCase)
    {
        { "010003F003A34000", ("Pokemon Let's Go, Pikachu!", 7, "Switch") },
        { "0100187003A36000", ("Pokemon Let's Go, Eevee!", 7, "Switch") },
        { "0100000011D90000", ("Pokemon Brilliant Diamond", 8, "Switch") },
        { "010018E011D92000", ("Pokemon Shining Pearl", 8, "Switch") },
        { "0100ABF008968000", ("Pokemon Sword", 8, "Switch") },
        { "01008DB008C2C000", ("Pokemon Shield", 8, "Switch") },
        { "01001F5010DFA000", ("Pokemon Legends: Arceus", 8, "Switch") },
        { "0100A3D008C5C000", ("Pokemon Scarlet", 9, "Switch") },
        { "01008F6008C5E000", ("Pokemon Violet", 9, "Switch") },
        { "0100F43008C44000", ("Pokemon Legends: Z-A", 9, "Switch") }
    };

    public DetectedRom Detect(string fileOrDirPath)
    {
        if (string.IsNullOrWhiteSpace(fileOrDirPath) || (!File.Exists(fileOrDirPath) && !Directory.Exists(fileOrDirPath)))
        {
            return new DetectedRom
            {
                FilePath = fileOrDirPath ?? string.Empty,
                FileName = Path.GetFileName(fileOrDirPath) ?? "Unknown",
                FileSizeMb = 0,
                Platform = "Unknown",
                Generation = 0,
                GameTitle = "File not found",
                GameCode = "UNKNOWN",
                IsValid = false,
                StatusMessage = "Path does not exist"
            };
        }

        // Directory (Extracted RomFS / Switch project)
        if (Directory.Exists(fileOrDirPath))
        {
            return DetectDirectory(fileOrDirPath);
        }

        return DetectFile(fileOrDirPath);
    }

    private DetectedRom DetectDirectory(string dirPath)
    {
        var dirInfo = new DirectoryInfo(dirPath);
        double sizeMb = 0;
        try
        {
            long bytes = dirInfo.EnumerateFiles("*", SearchOption.AllDirectories).Sum(fi => fi.Length);
            sizeMb = Math.Round(bytes / (1024.0 * 1024.0), 2);
        }
        catch { }

        string dirName = dirInfo.Name;

        if (File.Exists(Path.Combine(dirPath, "a", "1", "9", "5")) || Directory.Exists(Path.Combine(dirPath, "a", "1", "9", "5")))
        {
            return new DetectedRom
            {
                FilePath = dirPath,
                FileName = dirName,
                FileSizeMb = sizeMb,
                Platform = "3DS (RomFS Directory)",
                Generation = 6,
                GameTitle = "Pokemon Gen 6/7 Extracted RomFS",
                GameCode = "ROMFS_3DS",
                IsValid = true,
                StatusMessage = "Detected 3DS RomFS folder",
                Features = new List<string> { "Starters", "Wild Encounters", "Trainers", "Abilities", "Movesets", "Marts" }
            };
        }

        var switchGame = SwitchRomService.IdentifyRomFsFolder(dirPath);
        if (switchGame != null || Directory.Exists(Path.Combine(dirPath, "romfs")) || Directory.Exists(Path.Combine(dirPath, "arc")))
        {
            string title = switchGame?.Title ?? "Pokemon Switch RomFS Project";
            int gen = switchGame?.Generation ?? 8;
            string code = switchGame?.TitleId ?? "ROMFS_SWITCH";

            return new DetectedRom
            {
                FilePath = dirPath,
                FileName = dirName,
                FileSizeMb = sizeMb,
                Platform = "Switch (RomFS Directory)",
                Generation = gen,
                GameTitle = title,
                GameCode = code,
                IsValid = true,
                StatusMessage = $"Detected {title} ({code}) RomFS folder",
                Features = new List<string> { "Starters", "Encounters", "Trainers", "Personal Stats", "Raids", "Shops" }
            };
        }

        return new DetectedRom
        {
            FilePath = dirPath,
            FileName = dirName,
            FileSizeMb = sizeMb,
            Platform = "Directory",
            Generation = 0,
            GameTitle = "Generic Pokemon Data Directory",
            GameCode = "DIR",
            IsValid = true,
            StatusMessage = "Ready"
        };
    }

    private DetectedRom DetectFile(string filePath)
    {
        var fi = new FileInfo(filePath);
        double sizeMb = Math.Round(fi.Length / (1024.0 * 1024.0), 2);
        string fileName = fi.Name;
        string ext = fi.Extension.ToLowerInvariant();

        byte[] header = new byte[Math.Min(0x10000, fi.Length)];
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            _ = fs.Read(header, 0, header.Length);
        }
        catch (Exception ex)
        {
            return new DetectedRom
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeMb = sizeMb,
                Platform = "Unknown",
                Generation = 0,
                GameTitle = "Unreadable File",
                GameCode = "ERROR",
                IsValid = false,
                StatusMessage = $"Cannot read file: {ex.Message}"
            };
        }

        // 1. NDS (.nds)
        if (ext == ".nds" || (header.Length >= 0x10 && IsNdsHeader(header)))
        {
            string code = "";
            if (header.Length >= 0x10)
            {
                code = Encoding.ASCII.GetString(header, 0xC, 4).Trim();
                if (code.Length < 3)
                    code = Encoding.ASCII.GetString(header, 0x8, 4).Trim();
            }

            string prefix = code.Length >= 3 ? code.Substring(0, 3).ToUpperInvariant() : "";
            string title = "Pokemon NDS ROM";
            int gen = 4;
            string plat = "NDS";

            switch (prefix)
            {
                case "ADA":
                case "APA":
                    title = "Pokemon Diamond / Pearl";
                    gen = 4;
                    break;
                case "CPU":
                    title = "Pokemon Platinum";
                    gen = 4;
                    break;
                case "IPK":
                case "IPG":
                    title = "Pokemon HeartGold / SoulSilver";
                    gen = 4;
                    break;
                case "IRA":
                case "IRB":
                    title = "Pokemon Black / White";
                    gen = 5;
                    break;
                case "IRE":
                case "IRD":
                    title = "Pokemon Black 2 / White 2";
                    gen = 5;
                    break;
                default:
                    if (NdsGames.TryGetValue(code, out var ndsMatch))
                    {
                        title = ndsMatch.Title;
                        gen = ndsMatch.Gen;
                        plat = ndsMatch.Platform;
                    }
                    break;
            }

            return new DetectedRom
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeMb = sizeMb,
                Platform = plat,
                Generation = gen,
                GameTitle = title,
                GameCode = code,
                IsValid = true,
                StatusMessage = $"Valid {title} ({code}) NDS ROM",
                Features = new List<string> { "Starters", "Wild Encounters", "Trainers & Bosses", "Trade Evos", "Marts", "Personal Stats" }
            };
        }

        // 2. GBA (.gba)
        if (ext == ".gba" || (header.Length >= 0xB0 && IsGbaHeader(header)))
        {
            string code = "";
            if (header.Length >= 0xB0)
            {
                code = Encoding.ASCII.GetString(header, 0xAC, 4).Trim();
            }

            string title = "Pokemon GBA ROM";
            int gen = 3;
            string plat = "GBA";

            if (GbaGames.TryGetValue(code, out var gbaMatch))
            {
                title = gbaMatch.Title;
                gen = gbaMatch.Gen;
                plat = gbaMatch.Platform;
            }

            return new DetectedRom
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeMb = sizeMb,
                Platform = plat,
                Generation = gen,
                GameTitle = title,
                GameCode = code,
                IsValid = true,
                StatusMessage = $"Valid {title} ({code}) GBA ROM",
                Features = new List<string> { "Starters", "Wild Encounters", "Trainers", "Trade Evos", "Marts", "Movesets" }
            };
        }

        // 3. 3DS (.3ds, .cci, .cxi)
        if (ext is ".3ds" or ".cci" or ".cxi")
        {
            string code = "CTR-P-ORAS";
            string title = "Pokemon 3DS ROM";
            int gen = 6;

            int idx = FindBytes(header, Encoding.ASCII.GetBytes("CTR-P-"));
            if (idx != -1 && idx + 10 <= header.Length)
            {
                code = Encoding.ASCII.GetString(header, idx, 10).Trim();
            }

            // El código de producto de la cabecera NCCH es la fuente fiable (X=EKJA, Y=EK2A, RO=ECRA, ZA=ECLA,
            // Sol=BNDA, Luna=BNEA, Ultrasol=A2AA, Ultraluna=A2BA). El nombre de archivo solo se usa si no hay cabecera.
            bool headerHasCode = idx != -1 && ThreeDsGames.ContainsKey(code);
            if (!headerHasCode)
            {
                code = GuessThreeDsCodeFromFileName(fileName.ToLowerInvariant()) ?? code;
            }
            if (ThreeDsGames.TryGetValue(code, out var tdsMatch))
            {
                title = tdsMatch.Title;
                gen = tdsMatch.Gen;
            }

            return new DetectedRom
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeMb = sizeMb,
                Platform = "3DS",
                Generation = gen,
                GameTitle = title,
                GameCode = code,
                IsValid = true,
                StatusMessage = $"Valid {title} ({code}) 3DS ROM",
                Features = new List<string> { "Starters & Models", "Wild Encounters", "Trainers & Bosses", "Megas & Stones", "Marts", "Abilities & Stats" }
            };
        }

        // 4. Switch (.nsp, .xci)
        if (ext is ".nsp" or ".xci" || SwitchRomService.IsSwitchContainer(filePath))
        {
            var whole = DetectSwitchGame(filePath);
            if (whole != null) return whole;

            // Plan B (sin puente ni claves): por el nombre del archivo
            string title = "Pokemon Switch ROM";
            string code = "SWITCH_ROM";
            int gen = 8;

            string fileNameWithoutExt = Path.GetFileNameWithoutExtension(fileName);

            // 1. First priority: Exact TitleID match (16-hex characters)
            foreach (var kvp in SwitchRomService.KnownTitles)
            {
                if (fileName.Contains(kvp.Key, StringComparison.OrdinalIgnoreCase))
                {
                    title = kvp.Value.Title;
                    gen = kvp.Value.Generation;
                    code = kvp.Key;
                    break;
                }
            }

            // 2. Second priority: Full Title match in filename
            if (code == "SWITCH_ROM")
            {
                foreach (var kvp in SwitchRomService.KnownTitles)
                {
                    string shortTitle = kvp.Value.Title.Replace("Pokemon ", "");
                    if (fileNameWithoutExt.Contains(shortTitle, StringComparison.OrdinalIgnoreCase))
                    {
                        title = kvp.Value.Title;
                        gen = kvp.Value.Generation;
                        code = kvp.Key;
                        break;
                    }
                }
            }

            if (code == "SWITCH_ROM" && (ext == ".nsp" || SwitchRomService.IsSwitchContainer(filePath)))
            {
                var nspInfo = SwitchRomService.InspectNspContainer(filePath);
                if (nspInfo != null)
                {
                    title = nspInfo.Title;
                    gen = nspInfo.Generation;
                    code = nspInfo.TitleId;
                }
            }

            return new DetectedRom
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeMb = sizeMb,
                Platform = "Switch",
                Generation = gen,
                GameTitle = title,
                GameCode = code,
                IsValid = true,
                StatusMessage = $"Valid {title} Switch ROM",
                Features = new List<string> { "Starters", "Encounters", "Trainers", "Personal Stats", "Raids", "Shops" }
            };
        }

        // 5. GB / GBC (.gb, .gbc)
        if (ext is ".gb" or ".gbc")
        {
            int gen = ext == ".gb" ? 1 : 2;
            string plat = ext == ".gb" ? "GB" : "GBC";
            return new DetectedRom
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeMb = sizeMb,
                Platform = plat,
                Generation = gen,
                GameTitle = $"Pokemon {plat} ROM ({fileName})",
                GameCode = ext.ToUpperInvariant().TrimStart('.'),
                IsValid = true,
                StatusMessage = $"Valid {plat} ROM",
                Features = new List<string> { "Starters", "Wild Encounters", "Trainers", "Personal Stats" }
            };
        }

        // Fallback
        return new DetectedRom
        {
            FilePath = filePath,
            FileName = fileName,
            FileSizeMb = sizeMb,
            Platform = "Generic",
            Generation = 1,
            GameTitle = $"Pokemon ROM ({fileName})",
            GameCode = "GENERIC",
            IsValid = true,
            StatusMessage = "Detected ROM file",
            Features = new List<string> { "Starters", "Wild Encounters", "Trainers", "Marts", "Personal Stats" }
        };
    }

    private static bool IsNdsHeader(byte[] header)
    {
        if (header.Length < 0x0C) return false;
        string sub = Encoding.ASCII.GetString(header, 0x8, 3);
        return sub is "ADA" or "APA" or "CPU" or "IPK" or "IPG" or "IRA" or "IRB" or "IRE" or "IRD";
    }

    private static bool IsGbaHeader(byte[] header)
    {
        if (header.Length < 0xB0) return false;
        string sub = Encoding.ASCII.GetString(header, 0xAC, 4);
        return sub is "BPRE" or "BPGE" or "BPEE" or "AXVE" or "AXPE";
    }

    private static int FindBytes(byte[] src, byte[] pattern)
    {
        int max = src.Length - pattern.Length;
        for (int i = 0; i <= max; i++)
        {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (src[i + j] != pattern[j])
                {
                    match = false;
                    break;
                }
            }
            if (match) return i;
        }
        return -1;
    }

    /// <summary>
    /// Identifica una NSP/XCI por dentro y la junta con su actualización, DLC y mods
    /// (los que estén en la misma carpeta o en subcarpetas como UPD/ y DLC/).
    /// Si se abre la actualización o un DLC dentro de UPD/ o DLC/, también busca el juego base en la carpeta de arriba.
    /// </summary>
    private static DetectedRom? DetectSwitchGame(string filePath)
    {
        try
        {
            string full = Path.GetFullPath(filePath);
            string? dir = Path.GetDirectoryName(full);
            if (dir == null) return null;

            SwitchGameEntry? game = null;
            foreach (var root in new[] { dir, Path.GetDirectoryName(dir) })
            {
                if (root == null) break;
                game = FindSwitchGame(root, full);
                if (game == null || game.Base != null) break;
            }
            if (game == null) return null;

            var rom = RomScanner.ToDetectedRom(game);
            if (game.Base == null || !SamePath(game.Base.Path, full))
            {
                bool isUpdate = game.Update != null && SamePath(game.Update.Path, full);
                rom.FilePath = full;
                rom.FileName = Path.GetFileName(full);
                rom.IsValid = false;
                rom.StatusMessage = $"Este archivo es {(isUpdate ? "la actualización" : "un DLC")} de {game.Title}. Abre el juego base"
                    + (game.Base != null ? $": {Path.GetFileName(game.Base.Path)}" : " (la NSP/XCI del juego).");
            }
            return rom;
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Warning("SWITCH", $"No se pudo identificar {Path.GetFileName(filePath)}: {ex.Message}");
            return null;
        }
    }

    private static SwitchGameEntry? FindSwitchGame(string root, string full)
    {
        var files = Directory.EnumerateFiles(root, "*.*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true })
            .Where(f => SwitchLibraryService.Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Take(64)
            .ToList();
        if (!files.Contains(full, StringComparer.OrdinalIgnoreCase)) files.Add(full);

        return SwitchLibraryService.BuildLibrary(files).FirstOrDefault(g =>
            new[] { g.Base, g.Update }.Concat(g.Dlc).Concat(g.OlderUpdates).Any(c => c != null && SamePath(c.Path, full)));
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}
