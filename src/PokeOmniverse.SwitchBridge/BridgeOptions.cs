namespace PokeOmniverse.SwitchBridge;

/// <summary>
/// Copia de SwitchRandomizerOptions (PokeOmniverse.Core). Llega como JSON.
/// Settings son las mismas claves que usa el randomizer de las demás generaciones
/// (estilo PokeRandoZX: "wildPokemonMod" = "AREA_MAPPING", "limit600" = "true"…).
/// </summary>
public sealed class BridgeOptions
{
    public Dictionary<string, string> Settings { get; set; } = new();
    public bool CreateSpoilerLog { get; set; } = true;
    public bool CreateNuzlockeGuide { get; set; } = true;
    public bool CreateEvolutionGuide { get; set; } = true;

    public string Get(string key, string fallback = "") => Settings.TryGetValue(key, out var v) && v != null ? v : fallback;
    public bool Is(string key) => bool.TryParse(Get(key), out bool b) && b;
    public bool Is(string key, string value) => string.Equals(Get(key), value, StringComparison.OrdinalIgnoreCase);
    public int Int(string key, int fallback = 0) => int.TryParse(Get(key), out int i) ? i : fallback;
}

/// <summary>Lo que el puente devuelve a la app (JSON por la salida estándar).</summary>
public sealed class BridgeResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public List<string> ChangedFiles { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public List<string> Details { get; set; } = new();
    public string? SpoilerLogPath { get; set; }
    public string? NuzlockeGuidePath { get; set; }
    public string? EvolutionGuidePath { get; set; }
    /// <summary>Resultado del comando identify.</summary>
    public List<ContentInfo> Contents { get; set; } = new();
}
