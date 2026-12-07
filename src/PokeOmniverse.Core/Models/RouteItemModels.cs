using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace PokeOmniverse.Core.Models;

public class RomRouteItem : INotifyPropertyChanged
{
    private int _itemId;
    private string _name = string.Empty;
    private bool _isEdited;

    [JsonPropertyName("slot_id")]
    public int SlotId { get; set; }

    [JsonPropertyName("item_id")]
    public int ItemId
    {
        get => _itemId;
        set
        {
            if (_itemId != value)
            {
                _itemId = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SpriteUrl));
                OnPropertyChanged(nameof(IsRandomized));
            }
        }
    }

    [JsonPropertyName("name")]
    public string Name
    {
        get => _name;
        set
        {
            if (_name != value)
            {
                _name = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SpriteUrl));
                OnPropertyChanged(nameof(IsRandomized));
            }
        }
    }

    [JsonPropertyName("vanilla_item_id")]
    public int VanillaItemId { get; set; }

    [JsonPropertyName("vanilla_name")]
    public string VanillaName { get; set; } = string.Empty;

    [JsonPropertyName("is_tm")]
    public bool IsTm { get; set; }

    [JsonPropertyName("is_hidden")]
    public bool IsHidden { get; set; }

    [JsonPropertyName("hint")]
    public string Hint { get; set; } = string.Empty;

    public bool IsEdited
    {
        get => _isEdited;
        set
        {
            if (_isEdited != value)
            {
                _isEdited = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Solo los objetos normales se pueden cambiar desde el explorador: las MT de campo usan otro índice
    /// en PokeRandoZX y SlotId &lt; 0 indica que el objeto no es editable.
    /// </summary>
    public bool IsEditable => !IsTm && SlotId >= 0;

    public string SpriteUrl => Services.SpriteCacheService.GetItemSpriteUrl(ItemId, !string.IsNullOrEmpty(VanillaName) ? VanillaName : Name);

    public string CategoryDisplay => IsTm 
        ? "💿 MT de Campo" 
        : (IsHidden ? "🔍 Objeto Oculto (Zahorí)" : "🔴 Visible en el Suelo");

    public string CategoryBadgeColor => IsTm 
        ? "#8b5cf6" 
        : (IsHidden ? "#f59e0b" : "#ef4444");

    public bool IsRandomized => !string.IsNullOrEmpty(VanillaName) && 
        !string.Equals(Name, VanillaName, StringComparison.OrdinalIgnoreCase);

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public class RomFieldItemPatch
{
    [JsonPropertyName("slot_id")]
    public int SlotId { get; set; }

    [JsonPropertyName("item_id")]
    public int ItemId { get; set; }
}
