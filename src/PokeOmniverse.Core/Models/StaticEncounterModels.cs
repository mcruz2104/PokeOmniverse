using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.Core.Models;

public class RomStaticPokemon : INotifyPropertyChanged
{
    private int _currentSpeciesId;
    private string _currentSpeciesName = string.Empty;
    private int _currentLevel;
    private bool _isModified;

    [JsonPropertyName("slot_id")]
    public int SlotId { get; set; }

    [JsonPropertyName("is_starter")]
    public bool IsStarter { get; set; }

    [JsonPropertyName("starter_index")]
    public int StarterIndex { get; set; } = -1;

    [JsonPropertyName("category")]
    public string Category { get; set; } = "Estático";

    [JsonPropertyName("location")]
    public string Location { get; set; } = string.Empty;

    [JsonPropertyName("original_species_id")]
    public int OriginalSpeciesId { get; set; }

    [JsonPropertyName("original_species_name")]
    public string OriginalSpeciesName { get; set; } = string.Empty;

    [JsonPropertyName("original_level")]
    public int OriginalLevel { get; set; }

    [JsonPropertyName("original_forme")]
    public int OriginalForme { get; set; }

    [JsonPropertyName("current_species_id")]
    public int CurrentSpeciesId
    {
        get => _currentSpeciesId;
        set
        {
            if (_currentSpeciesId != value)
            {
                _currentSpeciesId = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentSpriteUrl));
                OnPropertyChanged(nameof(OriginalIconSpeciesId));
                OnPropertyChanged(nameof(IsChangedFromRom));
            }
        }
    }

    [JsonPropertyName("current_species_name")]
    public string CurrentSpeciesName
    {
        get => _currentSpeciesName;
        set
        {
            if (_currentSpeciesName != value)
            {
                _currentSpeciesName = value;
                OnPropertyChanged();
            }
        }
    }

    [JsonPropertyName("current_level")]
    public int CurrentLevel
    {
        get => _currentLevel;
        set
        {
            if (_currentLevel != value)
            {
                _currentLevel = value;
                OnPropertyChanged();
            }
        }
    }

    [JsonPropertyName("max_level")]
    public int MaxLevel { get; set; }

    [JsonPropertyName("forme")]
    public int Forme { get; set; }

    [JsonPropertyName("is_egg")]
    public bool IsEgg { get; set; }

    [JsonPropertyName("can_mega")]
    public bool CanMegaEvolve { get; set; }

    // Initial species as loaded from the current ROM (to detect unsaved user edits)
    public int InitialRomSpeciesId { get; set; }
    public int InitialRomLevel { get; set; }

    public bool IsChangedFromRom => CurrentSpeciesId != InitialRomSpeciesId || CurrentLevel != InitialRomLevel;

    public bool IsRandomizedFromVanilla => CurrentSpeciesId != OriginalSpeciesId && OriginalSpeciesId > 0;

    public bool IsModified
    {
        get => _isModified;
        set
        {
            if (_isModified != value)
            {
                _isModified = value;
                OnPropertyChanged();
            }
        }
    }

    public string CurrentSpriteUrl => SpriteCacheService.GetPokemonSpriteUrl(CurrentSpeciesId);
    public string OriginalSpriteUrl => SpriteCacheService.GetPokemonSpriteUrl(OriginalSpeciesId > 0 ? OriginalSpeciesId : CurrentSpeciesId);
    public int OriginalIconSpeciesId => OriginalSpeciesId > 0 ? OriginalSpeciesId : CurrentSpeciesId;

    public string CategoryColor => Category switch
    {
        "Inicial" => "#3b82f6",
        "Legendario Fijo" => "#f59e0b",
        "Regalo & Mega" => "#ec4899",
        "Fósil" => "#10b981",
        "Intercambio" => "#06b6d4",
        _ => "#8b5cf6"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class RomStaticPatch
{
    [JsonPropertyName("slot_id")]
    public int SlotId { get; set; }

    [JsonPropertyName("is_starter")]
    public bool IsStarter { get; set; }

    [JsonPropertyName("starter_index")]
    public int StarterIndex { get; set; } = -1;

    [JsonPropertyName("species_id")]
    public int SpeciesId { get; set; }

    [JsonPropertyName("level")]
    public int Level { get; set; }

    [JsonPropertyName("forme")]
    public int Forme { get; set; }
}

public class RomStaticPatchPayload
{
    [JsonPropertyName("patches")]
    public List<RomStaticPatch> Patches { get; set; } = new();
}
