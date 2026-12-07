using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Etiqueta de tipo oficial, la misma que usa Pokémon Showdown (32×14 píxeles), ampliada a píxel entero.
/// <see cref="Type"/> admite el nombre en inglés o en español ("Fire", "Fuego").
/// </summary>
public class TypeBadge : Image
{
    public const int BadgeWidth = 32, BadgeHeight = 14;
    private static readonly string CacheDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "sprites", "types");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly Dictionary<string, Task<BitmapSource?>> Badges = new(StringComparer.OrdinalIgnoreCase);

    public static readonly DependencyProperty TypeProperty = DependencyProperty.Register(
        nameof(Type), typeof(string), typeof(TypeBadge), new PropertyMetadata(string.Empty, (d, _) => ((TypeBadge)d).Reload()));

    public static readonly DependencyProperty ScaleProperty = DependencyProperty.Register(
        nameof(Scale), typeof(int), typeof(TypeBadge), new PropertyMetadata(2, (d, _) => ((TypeBadge)d).ApplySize()));

    public string Type { get => (string)GetValue(TypeProperty); set => SetValue(TypeProperty, value); }
    public int Scale { get => (int)GetValue(ScaleProperty); set => SetValue(ScaleProperty, value); }

    public TypeBadge()
    {
        Stretch = Stretch.Fill;
        VerticalAlignment = VerticalAlignment.Center;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        ApplySize();
        Loaded += (_, _) => ApplySize();
        DpiChanged += (_, _) => ApplySize();
    }

    private void ApplySize()
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int scale = Math.Max(1, Scale);
        Width = BadgeWidth * scale / dpi;
        Height = BadgeHeight * scale / dpi;
    }

    private async void Reload()
    {
        string english = TypeColors.GetEnglishName(Type);
        ToolTip = string.IsNullOrEmpty(Type) ? null : Type;
        if (string.IsNullOrEmpty(english)) { Source = null; return; }
        var task = Get(english);
        if (task.IsCompleted) { Source = task.Result; return; }
        Source = null;
        var badge = await task;
        if (TypeColors.GetEnglishName(Type) == english) Source = badge;
    }

    private static Task<BitmapSource?> Get(string english)
    {
        if (Badges.TryGetValue(english, out var t)) return t;
        var task = Load(english);
        Badges[english] = task;
        task.ContinueWith(r => { if (r.Result == null) Badges.Remove(english); }, TaskScheduler.FromCurrentSynchronizationContext());
        return task;
    }

    private static async Task<BitmapSource?> Load(string english)
    {
        string path = Path.Combine(CacheDir, english + ".png");
        byte[]? bytes = null;
        try { if (File.Exists(path)) bytes = await File.ReadAllBytesAsync(path); } catch { bytes = null; }
        if (bytes == null || bytes.Length == 0)
        {
            try
            {
                bytes = await Http.GetByteArrayAsync($"https://play.pokemonshowdown.com/sprites/types/{english}.png");
                Directory.CreateDirectory(CacheDir);
                await File.WriteAllBytesAsync(path, bytes);
            }
            catch { return null; }
        }
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}
