using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

public class RomScanner
{
    private readonly RomDetector _detector;

    public RomScanner(RomDetector detector)
    {
        _detector = detector;
    }

    public List<DetectedRom> Scan()
    {
        // Carpetas configuradas por el usuario primero, luego las de su perfil.
        var searchDirs = AppSettingsService.Instance.Settings.RomDirectories
            .Concat(AppSettingsService.DefaultRomDirectories())
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var validExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".gb", ".gbc", ".gba", ".nds", ".3ds", ".cci", ".cxi", ".nsp", ".xci"
        };

        var found = new List<DetectedRom>();
        var switchFiles = new List<string>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in searchDirs)
        {
            if (!Directory.Exists(dir)) continue;

            try
            {
                bool isGenericDir = dir.EndsWith("Downloads", StringComparison.OrdinalIgnoreCase) || dir.EndsWith("Desktop", StringComparison.OrdinalIgnoreCase);
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = !isGenericDir,
                    IgnoreInaccessible = true,
                };

                foreach (var file in Directory.EnumerateFiles(dir, "*.*", options))
                {
                    string ext = Path.GetExtension(file);
                    if (!validExts.Contains(ext) || !seenPaths.Add(Path.GetFullPath(file))) continue;

                    // Las NSP/XCI se identifican todas juntas y se agrupan por juego
                    // (base + actualización + DLC + mods) al final.
                    if (SwitchLibraryService.Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
                    {
                        switchFiles.Add(file);
                        continue;
                    }

                    var rom = _detector.Detect(file);
                    if (rom.IsValid) found.Add(rom);
                }
            }
            catch (Exception ex)
            {
                // Carpetas sin permisos o inaccesibles: se omiten pero queda constancia.
                SystemLogger.Instance.Warning("SCANNER", $"No se pudo explorar {dir}: {ex.Message}");
            }
        }

        if (switchFiles.Count > 0)
        {
            try
            {
                foreach (var game in SwitchLibraryService.BuildLibrary(switchFiles))
                    found.Add(ToDetectedRom(game));
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("SCANNER", $"Error al reunir los juegos de Switch: {ex.Message}");
            }
        }

        SystemLogger.Instance.Info("SCANNER", $"Auto-discovery found {found.Count} valid Pokémon ROMs ({switchFiles.Count} archivos de Switch)");
        return found;
    }

    /// <summary>Una entrada de la lista por juego de Switch.</summary>
    public static DetectedRom ToDetectedRom(SwitchGameEntry game)
    {
        var main = game.Base ?? game.Update ?? game.Dlc.First();
        var details = new List<string> { $"v{game.Version}" };
        if (game.Update == null && game.Base != null) details[0] += " (sin actualización)";
        if (game.Dlc.Count > 0)
            details.Add("DLC: " + string.Join(", ", game.Dlc.Select(SwitchLibraryService.DlcName)));
        var active = game.ActiveMods.ToList();
        details.Add(active.Count switch
        {
            0 => game.Mods.Count > 0 ? $"{game.Mods.Count} mod(s) desactivado(s)" : "Sin mods",
            1 => $"Mod activo: {active[0].DisplayName}",
            _ => $"Mods activos: {string.Join(" + ", active.Select(m => m.DisplayName))}",
        });

        long bytes = 0;
        foreach (var c in new[] { game.Base, game.Update }.Concat(game.Dlc))
        {
            if (c == null) continue;
            try { bytes += new FileInfo(c.Path).Length; } catch { }
        }

        string title = game.Title;
        var lp = active.FirstOrDefault(m => m.KnownName?.StartsWith("Platino Luminiscente") == true);
        if (lp != null) title = $"{lp.KnownName!.Split(" (")[0]} (sobre {game.Title})";

        return new DetectedRom
        {
            FilePath = main.Path,
            FileName = Path.GetFileName(main.Path),
            FileSizeMb = Math.Round(bytes / 1024d / 1024d, 1),
            Platform = "Switch",
            Generation = game.Known?.Generation ?? 8,
            GameTitle = title,
            GameCode = game.ApplicationId,
            IsValid = game.Base != null,
            StatusMessage = game.Base != null ? $"Valid {game.Title} Switch ROM" : "Falta el juego base",
            Features = new List<string> { "Starters", "Encounters", "Trainers", "Personal Stats" },
            Switch = game,
            DetailLine = string.Join("  ·  ", details),
            WarningLine = string.Join("  ", game.Warnings.Select(w => "⚠ " + w)),
        };
    }
}
