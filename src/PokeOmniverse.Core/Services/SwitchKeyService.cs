using System;
using System.IO;

namespace PokeOmniverse.Core.Services;

/// <summary>
/// Service that discovers and validates Nintendo Switch decryption keys (prod.keys).
/// Safely detects keys from Ryujinx, Yuzu, standard user directories or tools folder.
/// </summary>
public static class SwitchKeyService
{
    private static readonly string[] CandidatePaths = new[]
    {
        // 1. Ryujinx default keys location
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ryujinx", "system", "prod.keys"),

        // 2. Standard user .switch directory
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".switch", "prod.keys"),

        // 3. Yuzu default keys location
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "yuzu", "keys", "prod.keys"),

        // 4. Local tools directory next to PokeOmniverse
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "keys", "prod.keys"),
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "prod.keys")
    };

    /// <summary>
    /// Finds the first existing valid prod.keys path, or null if not found.
    /// </summary>
    public static string? FindProdKeysPath()
    {
        foreach (var candidate in CandidatePaths)
        {
            if (File.Exists(candidate))
            {
                try
                {
                    var fi = new FileInfo(candidate);
                    if (fi.Length > 200) // valid prod.keys is at least a few KB
                    {
                        return candidate;
                    }
                }
                catch { }
            }
        }
        return null;
    }

    /// <summary>
    /// Checks whether valid Switch keys are detected on the system.
    /// </summary>
    public static bool HasKeys() => FindProdKeysPath() != null;

    /// <summary>
    /// Returns a sanitized path to prod.keys where any keys with extra padded bytes (e.g., 34 chars ending with '00')
    /// are trimmed to valid 32-character hexadecimal strings compatible with hactool and LibHac.
    /// </summary>
    public static string? GetCleanKeysPath()
    {
        string? rawPath = FindProdKeysPath();
        if (rawPath == null) return null;

        try
        {
            string outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PokeOmniverse");
            Directory.CreateDirectory(outDir);
            string cleanFile = Path.Combine(outDir, "clean_prod.keys");

            // Check if already up-to-date
            if (File.Exists(cleanFile) && File.GetLastWriteTimeUtc(cleanFile) >= File.GetLastWriteTimeUtc(rawPath))
            {
                return cleanFile;
            }

            var cleanLines = new System.Collections.Generic.List<string>();
            foreach (var line in File.ReadAllLines(rawPath))
            {
                string trimmed = line.Trim();
                if (trimmed.Contains('='))
                {
                    var parts = trimmed.Split('=', 2);
                    string keyName = parts[0].Trim();
                    string val = parts[1].Trim();

                    // If value has 34 characters and ends with 00, trim to 32 hex chars
                    if (val.Length == 34 && val.EndsWith("00", StringComparison.OrdinalIgnoreCase))
                    {
                        val = val[..32];
                    }
                    cleanLines.Add($"{keyName} = {val}");
                }
                else
                {
                    cleanLines.Add(line);
                }
            }

            File.WriteAllLines(cleanFile, cleanLines);
            return cleanFile;
        }
        catch
        {
            return rawPath;
        }
    }
}
