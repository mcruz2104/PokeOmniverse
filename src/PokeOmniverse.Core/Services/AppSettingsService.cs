using System.Text.Json;

namespace PokeOmniverse.Core.Services;

/// <summary>
/// Configuración del usuario guardada en %APPDATA%\PokeOmniverse\settings.json.
/// Sustituye a las rutas que antes estaban escritas a mano en el código.
/// </summary>
public class AppSettings
{
    /// <summary>Carpetas extra donde buscar ROMs (además de las rutas por defecto del perfil de usuario).</summary>
    public List<string> RomDirectories { get; set; } = new();

    /// <summary>Última carpeta desde la que se abrió una ROM (para el diálogo de abrir).</summary>
    public string? LastRomDirectory { get; set; }

    /// <summary>Ruta a java.exe si se quiere forzar uno concreto (vacío = detección automática).</summary>
    public string? JavaPath { get; set; }

    /// <summary>Ruta a pkNX.exe (se usará cuando se trabaje en Switch).</summary>
    public string? PkNxPath { get; set; }

    /// <summary>Carpetas extra con mods de Switch (p. ej. la SD de la consola): &lt;carpeta&gt;/&lt;TitleID&gt;/&lt;mod&gt;/romfs.</summary>
    public List<string> SwitchModDirectories { get; set; } = new();

    /// <summary>Idioma de la interfaz ("es" o "en").</summary>
    public string? Language { get; set; }

    /// <summary>Tema, colores, fuente, escala y redondeo elegidos en "Personalizar".</summary>
    public AppearanceSettings Appearance { get; set; } = new();
}

public class AppSettingsService
{
    private static readonly Lazy<AppSettingsService> _instance = new(() => new AppSettingsService());
    public static AppSettingsService Instance => _instance.Value;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _lock = new();

    public string SettingsPath { get; }
    public AppSettings Settings { get; private set; }

    private AppSettingsService()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PokeOmniverse", "settings.json"))
    {
    }

    /// <summary>Constructor para tests: permite usar un archivo de configuración temporal.</summary>
    public AppSettingsService(string settingsPath)
    {
        SettingsPath = settingsPath;
        Settings = Load();
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
                if (loaded != null)
                {
                    loaded.Appearance = (loaded.Appearance ?? new AppearanceSettings()).Normalize();
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            SystemLogger.Instance.Warning("SETTINGS", $"No se pudo leer {SettingsPath}, se usan valores por defecto: {ex.Message}");
        }
        return new AppSettings();
    }

    public void Save()
    {
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Settings, JsonOptions));
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Error("SETTINGS", $"No se pudo guardar la configuración en {SettingsPath}: {ex.Message}");
            }
        }
    }

    /// <summary>Carpetas por defecto donde buscar ROMs, relativas al perfil del usuario actual.</summary>
    public static IEnumerable<string> DefaultRomDirectories()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, "Games", "Emulation", "ROMs");
        yield return Path.Combine(home, "Games", "ROMs");
        yield return Path.Combine(home, "Tools", "Pokemon Randomizer");
        yield return Path.Combine(home, "Downloads");
        yield return Path.Combine(home, "Desktop");
    }

    /// <summary>Carpeta inicial para el diálogo de abrir ROM.</summary>
    public string GetInitialRomDirectory()
    {
        if (!string.IsNullOrWhiteSpace(Settings.LastRomDirectory) && Directory.Exists(Settings.LastRomDirectory))
            return Settings.LastRomDirectory;
        foreach (var dir in Settings.RomDirectories.Concat(DefaultRomDirectories()))
        {
            if (Directory.Exists(dir)) return dir;
        }
        return string.Empty;
    }

    public void RememberRomDirectory(string romFilePath)
    {
        string? dir = Path.GetDirectoryName(romFilePath);
        if (string.IsNullOrEmpty(dir) || string.Equals(dir, Settings.LastRomDirectory, StringComparison.OrdinalIgnoreCase))
            return;
        Settings.LastRomDirectory = dir;
        Save();
    }
}
