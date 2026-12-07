using System.Text.Json.Serialization;

namespace PokeOmniverse.Core.Models;

public class DetectedRom
{
    [JsonPropertyName("file_path")]
    public string FilePath { get; set; } = string.Empty;

    [JsonPropertyName("file_name")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("file_size_mb")]
    public double FileSizeMb { get; set; }

    [JsonPropertyName("platform")]
    public string Platform { get; set; } = "Unknown";

    [JsonPropertyName("generation")]
    public int Generation { get; set; }

    [JsonPropertyName("game_title")]
    public string GameTitle { get; set; } = string.Empty;

    [JsonPropertyName("game_code")]
    public string GameCode { get; set; } = string.Empty;

    [JsonPropertyName("is_valid")]
    public bool IsValid { get; set; }

    [JsonPropertyName("status_message")]
    public string StatusMessage { get; set; } = string.Empty;

    [JsonPropertyName("features")]
    public List<string> Features { get; set; } = new();

    /// <summary>Juego de Switch completo (base, actualización, DLC y mods). Solo en Switch.</summary>
    [JsonIgnore]
    public PokeOmniverse.Core.Services.SwitchGameEntry? Switch { get; set; }

    /// <summary>Línea extra para la lista de ROMs (versión, DLC, mods...).</summary>
    [JsonIgnore]
    public string DetailLine { get; set; } = string.Empty;

    /// <summary>Avisos (falta la actualización, varios mods activos...).</summary>
    [JsonIgnore]
    public string WarningLine { get; set; } = string.Empty;
}
