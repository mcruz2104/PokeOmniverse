namespace PokeOmniverse.App.Controls;

public class SearchPickerItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DisplayText { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;

    public override string ToString() => DisplayText;
}
