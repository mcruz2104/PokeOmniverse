using System;
using System.IO;
using System.Security.Cryptography;

namespace PokeOmniverse.Core.Services;

public static class JavaRuntimeHelper
{
    /// <summary>
    /// Versión de PokeRandoZX con la que se han escrito y probado los puentes Java
    /// (PokeOmniInspector, PokeOmniRomEditor, PokeOmniRandomizerBridge).
    /// Los puentes acceden por reflexión a campos privados del jar, así que otra versión puede romperlos.
    /// </summary>
    public const string ExpectedPokeRandoZxVersion = "4.6.1";
    public const string ExpectedPokeRandoZxSha256 = "380dc1e6c704a9a4ed8433e8b7892a149390f8912b9107a2a0e7263cfd71c7d8";

    private static readonly object _verifyLock = new();
    private static string? _verifiedJarPath;
    private static bool _verifiedJarMatches;

    /// <summary>
    /// Opciones de Java para todas las herramientas. Memoria máxima: las ROMs de 3DS necesitan bastante (con el
    /// valor por defecto de Java el inspector puede quedarse sin memoria en equipos con poca RAM). Salida en UTF-8:
    /// sin ello Java escribe en la codificación de Windows y los textos con tildes de las ROMs en español
    /// ("Líder", "Estándar") llegaban como "L�der" al leerlos aquí como UTF-8.
    /// </summary>
    public const string JvmArgs = "-Xmx3584M -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 -Dsun.stdout.encoding=UTF-8 -Dsun.stderr.encoding=UTF-8";

    private static string JavaExeName => OperatingSystem.IsWindows() ? "java.exe" : "java";

    /// <summary>Construye el classpath con el separador correcto del sistema (';' en Windows, ':' en Linux/macOS).</summary>
    public static string Classpath(params string[] entries) => string.Join(Path.PathSeparator, entries);

    /// <summary>
    /// Comprueba que el PokeRandoZX.jar es exactamente la versión esperada. Si no lo es, deja un aviso en el registro
    /// (una sola vez por ruta). Devuelve true si coincide.
    /// </summary>
    public static bool VerifyPokeRandoZx(string jarPath)
    {
        lock (_verifyLock)
        {
            if (string.Equals(_verifiedJarPath, jarPath, StringComparison.OrdinalIgnoreCase))
                return _verifiedJarMatches;

            bool matches = false;
            try
            {
                using var fs = File.OpenRead(jarPath);
                string hash = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                matches = hash == ExpectedPokeRandoZxSha256;
                if (!matches)
                {
                    SystemLogger.Instance.Warning("JAVA",
                        $"PokeRandoZX.jar no es la versión {ExpectedPokeRandoZxVersion} con la que se probó PokeOmniverse " +
                        $"(SHA-256 {hash}). Los puentes Java usan reflexión y podrían fallar.");
                }
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Warning("JAVA", $"No se pudo verificar {jarPath}: {ex.Message}");
            }

            _verifiedJarPath = jarPath;
            _verifiedJarMatches = matches;
            return matches;
        }
    }

    public static string FindJavaExe()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;

        // 0. Ruta forzada por el usuario en settings.json
        string? configured = AppSettingsService.Instance.Settings.JavaPath;
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
            return configured;

        // 1. Local portable JRE next to app or in tools
        string[] localCandidates = new[]
        {
            Path.Combine(baseDir, "jre", "bin", JavaExeName),
            Path.Combine(baseDir, "tools", "jre", "bin", JavaExeName),
            Path.Combine(baseDir, "jdk", "bin", JavaExeName)
        };
        foreach (var c in localCandidates)
        {
            if (File.Exists(c)) return c;
        }

        // 2. JAVA_HOME and JDK_HOME environment variables
        string[] envVars = { "JAVA_HOME", "JDK_HOME" };
        foreach (var ev in envVars)
        {
            string? val = Environment.GetEnvironmentVariable(ev);
            if (!string.IsNullOrWhiteSpace(val))
            {
                string cand = Path.Combine(val.Trim(), "bin", JavaExeName);
                if (File.Exists(cand)) return cand;
            }
        }

        // 3. Search in standard Program Files installation paths
        string[] rootFolders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        };

        string[] vendorSubfolders = new[]
        {
            "Java",
            "Eclipse Adoptium",
            "Eclipse Foundation",
            "Microsoft",
            "Amazon Corretto",
            "Zulu",
            "BellSoft",
            "Semeru"
        };

        foreach (var rf in rootFolders)
        {
            if (string.IsNullOrWhiteSpace(rf) || !Directory.Exists(rf)) continue;
            foreach (var vendor in vendorSubfolders)
            {
                string vendorDir = Path.Combine(rf, vendor);
                if (Directory.Exists(vendorDir))
                {
                    try
                    {
                        foreach (var sub in Directory.GetDirectories(vendorDir))
                        {
                            string cand = Path.Combine(sub, "bin", JavaExeName);
                            if (File.Exists(cand)) return cand;
                        }
                    }
                    catch { }
                }
            }
        }

        // 4. PATH environment variable
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var p in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string cand = Path.Combine(p.Trim(), JavaExeName);
            if (File.Exists(cand)) return cand;
        }

        return "java";
    }

    public static string FindToolsDir()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string cur = baseDir;
        for (int i = 0; i < 10; i++)
        {
            string cand = Path.Combine(cur, "tools");
            if (Directory.Exists(cand) && File.Exists(Path.Combine(cand, "PokeRandoZX.jar")))
            {
                VerifyPokeRandoZx(Path.Combine(cand, "PokeRandoZX.jar"));
                return cand;
            }
            string candSub = Path.Combine(cur, "PokeOmniverse", "tools");
            if (Directory.Exists(candSub) && File.Exists(Path.Combine(candSub, "PokeRandoZX.jar")))
            {
                VerifyPokeRandoZx(Path.Combine(candSub, "PokeRandoZX.jar"));
                return candSub;
            }
            var parent = Directory.GetParent(cur);
            if (parent == null) break;
            cur = parent.FullName;
        }

        cur = Directory.GetCurrentDirectory();
        for (int i = 0; i < 10; i++)
        {
            string cand = Path.Combine(cur, "tools");
            if (Directory.Exists(cand) && File.Exists(Path.Combine(cand, "PokeRandoZX.jar")))
            {
                VerifyPokeRandoZx(Path.Combine(cand, "PokeRandoZX.jar"));
                return cand;
            }
            string candSub = Path.Combine(cur, "PokeOmniverse", "tools");
            if (Directory.Exists(candSub) && File.Exists(Path.Combine(candSub, "PokeRandoZX.jar")))
            {
                VerifyPokeRandoZx(Path.Combine(candSub, "PokeRandoZX.jar"));
                return candSub;
            }
            var parent = Directory.GetParent(cur);
            if (parent == null) break;
            cur = parent.FullName;
        }

        return Path.Combine(baseDir, "tools");
    }
}
