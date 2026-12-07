using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Iconos pixel de Pokémon como los de Pokémon Showdown: todos en un marco fijo de 40×30 píxeles,
/// así que a la misma escala se ven todos del mismo tamaño. Los normales salen de la hoja de iconos de
/// Showdown (las 1025 especies); los variocolor, del icono variocolor de pokesprite recortado al mismo marco.
/// Uso en XAML: &lt;Image controls:PokeIcon.Species="{Binding SpeciesId}" controls:PokeIcon.Scale="1"/&gt;
/// </summary>
public static class PokeIcon
{
    public const int CellWidth = 40, CellHeight = 30;
    private const int SheetColumns = 12;
    private const string SheetUrl = "https://play.pokemonshowdown.com/sprites/pokemonicons-sheet.png";

    private static readonly string CacheRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "sprites");
    private static readonly string SheetPath = Path.Combine(CacheRoot, "pokemonicons-sheet.png");
    private static readonly string ShinyDir = Path.Combine(CacheRoot, "icons_shiny");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private static Task<BitmapSource?>? _sheet;
    private static readonly Dictionary<(int Species, bool Shiny), Task<BitmapSource?>> Icons = new();

    /// <summary>Icono de 40×30 (o null si no hay). Llamar desde el hilo de la interfaz.</summary>
    public static Task<BitmapSource?> GetAsync(int species, bool shiny = false)
    {
        if (species <= 0) return Task.FromResult<BitmapSource?>(null);
        var key = (species, shiny);
        if (Icons.TryGetValue(key, out var cached)) return cached;
        var task = LoadAsync(species, shiny);
        Icons[key] = task;
        // Si falló (p. ej. sin conexión), que se reintente la próxima vez.
        task.ContinueWith(t => { if (t.Result == null) Icons.Remove(key); }, TaskScheduler.FromCurrentSynchronizationContext());
        return task;
    }

    private static async Task<BitmapSource?> LoadAsync(int species, bool shiny)
    {
        if (shiny)
        {
            var s = await LoadShinyAsync(species);
            if (s != null) return s;
        }
        var sheet = await (_sheet ??= LoadSheetAsync());
        if (sheet == null) { _sheet = null; return null; }
        int x = species % SheetColumns * CellWidth, y = species / SheetColumns * CellHeight;
        if (y + CellHeight > sheet.PixelHeight) return null;
        var cell = new CroppedBitmap(sheet, new Int32Rect(x, y, CellWidth, CellHeight));
        cell.Freeze();
        return cell;
    }

    private static async Task<BitmapSource?> LoadSheetAsync()
    {
        byte[]? bytes = null;
        try { if (File.Exists(SheetPath)) bytes = await File.ReadAllBytesAsync(SheetPath); } catch { bytes = null; }
        if (bytes == null || bytes.Length == 0)
        {
            try
            {
                bytes = await Http.GetByteArrayAsync(SheetUrl);
                Directory.CreateDirectory(CacheRoot);
                await File.WriteAllBytesAsync(SheetPath, bytes);
            }
            catch (Exception ex)
            {
                SystemLogger.Instance.Warning("SPRITES", $"No se pudo descargar la hoja de iconos: {ex.Message}");
                return null;
            }
        }
        return Decode(bytes);
    }

    /// <summary>
    /// Variocolor: icono de pokesprite (lienzo de 68×56). Los de 7.ª gen. (hasta Melmetal) caben en el marco de
    /// Showdown en una posición fija; los de Espada/Escudo son algo más grandes y se encuadran sobre el dibujo.
    /// </summary>
    private static async Task<BitmapSource?> LoadShinyAsync(int species)
    {
        string? slug = PokeSpriteIcons.Slug(species);
        if (slug == null) return null;
        bool gen7 = species <= 809;
        string path = Path.Combine(ShinyDir, $"{species}.png");
        byte[]? bytes = null;
        try { if (File.Exists(path)) bytes = await File.ReadAllBytesAsync(path); } catch { bytes = null; }
        if (bytes == null || bytes.Length == 0)
        {
            string url = $"https://raw.githubusercontent.com/msikma/pokesprite/master/{(gen7 ? "pokemon-gen7x" : "pokemon-gen8")}/shiny/{slug}.png";
            try
            {
                bytes = await Http.GetByteArrayAsync(url);
                Directory.CreateDirectory(ShinyDir);
                await File.WriteAllBytesAsync(path, bytes);
            }
            catch { return null; }
        }
        var src = Decode(bytes);
        if (src == null) return null;

        int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        src.CopyPixels(px, stride, 0);
        int bx0 = w, by0 = h, bx1 = -1, by1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[y * stride + x * 4 + 3] != 0)
                {
                    if (x < bx0) bx0 = x;
                    if (x > bx1) bx1 = x;
                    if (y < by0) by0 = y;
                    if (y > by1) by1 = y;
                }
        if (bx1 < 0) return null;

        // Posición del marco de Showdown dentro del lienzo de pokesprite.
        int ox = gen7 ? 16 : 14, oy = 25;
        if (bx0 < ox || bx1 >= ox + CellWidth) ox = (bx0 + bx1 + 1) / 2 - CellWidth / 2;
        if (by1 >= oy + CellHeight) oy = by1 - CellHeight + 1;
        if (by0 < oy) oy = Math.Max(by0, by1 - CellHeight + 1);
        ox = Math.Clamp(ox, 0, w - CellWidth);
        oy = Math.Clamp(oy, 0, h - CellHeight);

        var cell = new CroppedBitmap(src, new Int32Rect(ox, oy, CellWidth, CellHeight));
        cell.Freeze();
        return cell;
    }

    private static BitmapSource? Decode(byte[] bytes)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            var bgra = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            var frozen = new WriteableBitmap(bgra);
            frozen.Freeze();
            return frozen;
        }
        catch { return null; }
    }

    // ── Propiedades adjuntas para Image ─────────────────────────────

    public static readonly DependencyProperty SpeciesProperty = DependencyProperty.RegisterAttached(
        "Species", typeof(int), typeof(PokeIcon), new PropertyMetadata(0, OnIconChanged));

    public static readonly DependencyProperty ShinyProperty = DependencyProperty.RegisterAttached(
        "Shiny", typeof(bool), typeof(PokeIcon), new PropertyMetadata(false, OnIconChanged));

    /// <summary>Píxeles de pantalla por píxel del icono (0 = no tocar el tamaño de la imagen).</summary>
    public static readonly DependencyProperty ScaleProperty = DependencyProperty.RegisterAttached(
        "Scale", typeof(int), typeof(PokeIcon), new PropertyMetadata(0, OnScaleChanged));

    public static int GetSpecies(DependencyObject o) => (int)o.GetValue(SpeciesProperty);
    public static void SetSpecies(DependencyObject o, int v) => o.SetValue(SpeciesProperty, v);
    public static bool GetShiny(DependencyObject o) => (bool)o.GetValue(ShinyProperty);
    public static void SetShiny(DependencyObject o, bool v) => o.SetValue(ShinyProperty, v);
    public static int GetScale(DependencyObject o) => (int)o.GetValue(ScaleProperty);
    public static void SetScale(DependencyObject o, int v) => o.SetValue(ScaleProperty, v);

    private static void OnScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Image img) return;
        ApplySize(img);
        img.Loaded -= OnImageLoaded;
        img.Loaded += OnImageLoaded;
    }

    private static void OnImageLoaded(object sender, RoutedEventArgs e) => ApplySize((Image)sender);

    private static void OnImageDpiChanged(object sender, DpiChangedEventArgs e) => ApplySize((Image)sender);

    private static void ApplySize(Image img)
    {
        int scale = GetScale(img);
        if (scale <= 0) return;
        double dpi = VisualTreeHelper.GetDpi(img).DpiScaleX;
        img.Width = CellWidth * scale / dpi;
        img.Height = CellHeight * scale / dpi;
        img.Stretch = Stretch.Fill;
        img.DpiChanged -= OnImageDpiChanged;
        img.DpiChanged += OnImageDpiChanged;
    }

    private static async void OnIconChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Image img) return;
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        int species = GetSpecies(img);
        bool shiny = GetShiny(img);
        if (species <= 0) { img.Source = null; return; }
        var task = GetAsync(species, shiny);
        if (task.IsCompleted) { img.Source = task.Result; return; }
        img.Source = null;
        var icon = await task;
        if (GetSpecies(img) == species && GetShiny(img) == shiny) img.Source = icon;
    }
}
