using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Services;

/// <summary>
/// Aplica la personalización (tema base, colores, fuente, escala y redondeo) a los
/// recursos globales de la aplicación. Todo lo que usa DynamicResource cambia al momento.
/// </summary>
public class ThemeService
{
    private static readonly Lazy<ThemeService> _instance = new(() => new ThemeService());
    public static ThemeService Instance => _instance.Value;

    /// <summary>Personalización aplicada ahora mismo (puede no estar guardada aún: vista previa).</summary>
    public AppearanceSettings Current { get; private set; } = new();

    public bool IsDark { get; private set; } = true;

    /// <summary>Se lanza cada vez que cambia algo de la apariencia.</summary>
    public event Action? ThemeChanged;

    /// <summary>Aplica la personalización guardada en settings.json (al arrancar).</summary>
    public void ApplySaved()
    {
        var saved = AppSettingsService.Instance.Settings.Appearance ?? new AppearanceSettings();
        Apply(saved);
    }

    /// <summary>Aplica una personalización sin guardarla (vista previa en vivo).</summary>
    public void Apply(AppearanceSettings settings)
    {
        Current = settings.Clone().Normalize();
        var palette = ThemePaletteBuilder.Build(Current);
        IsDark = palette.Base.IsDark;

        var res = Application.Current?.Resources;
        if (res == null) return;

        // Rendimiento: cambiar un recurso de Application.Resources obliga a WPF a recorrer
        // todas las ventanas buscando quién lo usa. Por eso cada pincel se crea una sola vez
        // (sin congelar) y después solo se le cambia el color: los controles que lo usan se
        // repintan sin búsquedas. Así arrastrar el selector de color va fluido.
        foreach (var (key, color) in palette.Solids)
        {
            var wpf = ToWpf(color);
            if (_solids.TryGetValue(key, out var brush) && !brush.IsFrozen)
            {
                if (brush.Color != wpf) brush.Color = wpf;
            }
            else
            {
                brush = new SolidColorBrush(wpf);
                _solids[key] = brush;
                res[key] = brush;
            }
        }

        foreach (var (key, (start, end)) in palette.Gradients)
        {
            if (_gradients.TryGetValue(key, out var grad) && !grad.IsFrozen)
            {
                SetStop(grad.GradientStops[0], ToWpf(start));
                SetStop(grad.GradientStops[1], ToWpf(end));
            }
            else
            {
                bool horizontal = key == "BrushHeaderGradient";
                grad = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = horizontal ? new Point(1, 0) : new Point(1, 1)
                };
                grad.GradientStops.Add(new GradientStop(ToWpf(start), 0));
                grad.GradientStops.Add(new GradientStop(ToWpf(end), 1));
                _gradients[key] = grad;
                res[key] = grad;
            }
        }

        // Estos no se pueden modificar por dentro: solo se reemplazan si cambian de verdad
        foreach (var (key, radius) in palette.Radii)
        {
            var cr = new CornerRadius(radius);
            if (res[key] is not CornerRadius old || old != cr) res[key] = cr;
        }

        if (_scale == null)
        {
            _scale = new ScaleTransform(Current.UiScale, Current.UiScale);
            res["AppUiScale"] = _scale;
        }
        else if (_scale.ScaleX != Current.UiScale)
        {
            _scale.ScaleX = Current.UiScale;
            _scale.ScaleY = Current.UiScale;
        }

        ApplyTypeScale(res);
        ThemeChanged?.Invoke();
    }

    // ── Escala de texto ─────────────────────────────────────────────────────────────
    // Toda la app usa solo estos tamaños (FsSmall, FsBody, FsTitle, FsHeader, FsHero).
    // Con la fuente pixel, cada píxel de la letra tiene que caer en un número entero de
    // píxeles de pantalla o se ve borrosa: por eso los tamaños salen del DPI real.
    private double _dpi = SystemDpi();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    private static double SystemDpi()
    {
        try { uint d = GetDpiForSystem(); return d > 0 ? d / 96.0 : 1.0; } catch { return 1.0; }
    }
    private string? _typeKey;

    // En ventana el texto tiene que caber en menos sitio. La Pixel Operator 8 es el doble
    // de ancha que la Pixel Operator, que se ve igual de nítida, así que en una ventana
    // pequeña el texto normal pasa a esa y los títulos siguen con la 8, algo más pequeños.
    public const double RoomyWidth = 1800, RoomyHeight = 960;
    private bool _compact;

    /// <summary>Lo llama la ventana principal cuando cambia de tamaño (píxeles lógicos).</summary>
    public void SetViewport(double width, double height)
    {
        double s = Math.Max(0.1, Current.UiScale);
        bool compact = width / s < RoomyWidth || height / s < RoomyHeight;
        if (compact == _compact) return;
        _compact = compact;
        var res = Application.Current?.Resources;
        if (res != null) ApplyTypeScale(res);
        CompactChanged?.Invoke(compact);
    }

    public bool IsCompact => _compact;
    public event Action<bool>? CompactChanged;

    /// <summary>Lo llama la ventana principal al conocer (o cambiar) el DPI del monitor.</summary>
    public void SetDpi(double dpiScale)
    {
        if (dpiScale <= 0 || Math.Abs(dpiScale - _dpi) < 0.001) return;
        _dpi = dpiScale;
        var res = Application.Current?.Resources;
        if (res != null) ApplyTypeScale(res);
    }

    // En ventana, el texto normal (Pixel Operator, rejilla de 16) va un 25 % más grande: a 1:1 se quedaba pequeño.
    private const double BodyBoost = 1.25;

    private void ApplyTypeScale(ResourceDictionary res)
    {
        bool pixel = Array.Exists(AppFonts.Bundled, f => string.Equals(f, Current.FontFamily, StringComparison.OrdinalIgnoreCase));
        double device = _dpi * Current.UiScale;
        string key = $"{pixel}|{device:F3}|{_compact}|{Current.FontFamily}";
        if (_typeKey == key) return;
        _typeKey = key;

        double body, title, header, hero;
        FontFamily bodyFont = AppFonts.Create(Current.FontFamily);
        FontFamily displayFont = bodyFont;
        bool wide = string.Equals(Current.FontFamily, AppFonts.Pixel8, StringComparison.OrdinalIgnoreCase);
        if (pixel && _compact && wide)
        {
            // Texto: Pixel Operator (rejilla de 16 unidades) a m píxeles de pantalla por píxel.
            // Títulos: Pixel Operator 8 (rejilla de 8) a 2m, 2m+1 y 2m+2.
            int m = Math.Max(1, (int)Math.Round(13 * device / 16, MidpointRounding.AwayFromZero));
            double unit = 8 / device;
            body = 2 * m * unit * BodyBoost;
            title = 2 * m * unit;
            header = (2 * m + 1) * unit;
            hero = (2 * m + 2) * unit;
            bodyFont = AppFonts.Create(AppFonts.Pixel);
        }
        else if (pixel)
        {
            // Las Pixel Operator están dibujadas en una rejilla de 8 unidades por em.
            // k = píxeles de pantalla por píxel de la letra para el texto normal (~13 px lógicos).
            int k = Math.Max(1, (int)Math.Round(13 * device / 8, MidpointRounding.AwayFromZero));
            double unit = 8 / device;
            body = k * unit;
            title = (k + 1) * unit;
            header = (k + 2) * unit;
            hero = (k + 3) * unit;
        }
        else if (_compact)
        {
            body = 12; title = 15; header = 18; hero = 23;
        }
        else
        {
            body = 13; title = 17; header = 21; hero = 28;
        }

        // Separación entre opciones (casillas y botones de opción): más aire con sitio de sobra.
        res["OptionMargin"] = new Thickness(0, _compact ? 4 : 7, 0, _compact ? 4 : 7);
        res["AppFontFamily"] = bodyFont;
        res["AppDisplayFont"] = displayFont;

        res["FsSmall"] = pixel ? body : 10.0;
        res["FsBody"] = body;
        res["FsTitle"] = title;
        res["FsHeader"] = header;
        res["FsHero"] = hero;
        // Altura de una línea de texto normal, para controles que necesitan cuadrar con ella.
        res["FsLine"] = Math.Ceiling(body * 1.5);
        // Alto normal de botones, cajas de texto y desplegables: proporcional al texto.
        res["CtlHeight"] = Math.Max(32, Math.Round(body * 2.8));
        // La fuente pixel se dibuja sin suavizar para que se vea nítida; las normales, con ClearType.
        res["AppTextRendering"] = pixel ? TextRenderingMode.Aliased : TextRenderingMode.ClearType;
    }

    private readonly Dictionary<string, SolidColorBrush> _solids = new();
    private readonly Dictionary<string, LinearGradientBrush> _gradients = new();
    private ScaleTransform? _scale;

    private static void SetStop(GradientStop stop, Color color)
    {
        if (stop.Color != color) stop.Color = color;
    }

    /// <summary>Aplica y guarda en settings.json.</summary>
    public void Save(AppearanceSettings settings)
    {
        Apply(settings);
        AppSettingsService.Instance.Settings.Appearance = Current.Clone();
        AppSettingsService.Instance.Save();
    }

    public static Color ToWpf(ThemeColor c) => Color.FromRgb(c.R, c.G, c.B);
    public static ThemeColor FromWpf(Color c) => new(c.R, c.G, c.B);
}
