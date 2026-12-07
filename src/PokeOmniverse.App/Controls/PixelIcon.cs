using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Icono pixel de 16×16 (ver <see cref="PixelIconArt"/>). Se dibuja siempre a un número
/// entero de píxeles de pantalla por píxel del dibujo, así que se ve nítido a cualquier
/// tamaño. Tamaño: <see cref="Size"/> o, si no se da, el del texto que lo rodea.
/// </summary>
public sealed class PixelIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(PixelIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(PixelIcon),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(PixelIcon), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(
        typeof(PixelIcon), new FrameworkPropertyMetadata(SystemFonts.MessageFontSize, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Nombre del dibujo (home, save, dice...).</summary>
    public string? Kind { get => (string?)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>Tamaño deseado en píxeles lógicos (se redondea a múltiplos de 16 píxeles reales).</summary>
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

    static PixelIcon()
    {
        SnapsToDevicePixelsProperty.OverrideMetadata(typeof(PixelIcon), new FrameworkPropertyMetadata(true));
    }

    public PixelIcon()
    {
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        Focusable = false;
    }

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>Lado del icono en píxeles lógicos y píxeles de pantalla por píxel del dibujo.</summary>
    private (double side, int scale) Metrics()
    {
        double dpi = Dpi;
        double want = double.IsNaN(Size) ? FontSize * 1.15 : Size;
        int scale = Math.Max(1, (int)Math.Round(want * dpi / 16, MidpointRounding.AwayFromZero));
        return (16.0 * scale / dpi, scale);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Art(Kind) == null) return new Size(0, 0);
        var (side, _) = Metrics();
        return new Size(side, side);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var art = Art(Kind);
        if (art == null) return;
        var (side, scale) = Metrics();
        double cell = scale / Dpi;
        double ox = Math.Round((RenderSize.Width - side) / 2 * Dpi) / Dpi;
        double oy = Math.Round((RenderSize.Height - side) / 2 * Dpi) / Dpi;

        dc.PushTransform(new TranslateTransform(ox, oy));
        dc.PushTransform(new ScaleTransform(cell, cell));
        var brush = Foreground ?? Brushes.White;
        if (art.Soft != null)
        {
            dc.PushOpacity(0.42);
            dc.DrawGeometry(brush, null, art.Soft);
            dc.Pop();
        }
        if (art.Main != null) dc.DrawGeometry(brush, null, art.Main);
        if (art.Shine != null) dc.DrawGeometry(ShineBrush, null, art.Shine);
        dc.Pop();
        dc.Pop();
    }

    private static readonly Brush ShineBrush = Freeze(new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)));

    private static Brush Freeze(Brush b) { b.Freeze(); return b; }

    // ── Dibujos ya convertidos a geometría (uno por icono) ──────────────────────────
    private sealed record Shapes(Geometry? Main, Geometry? Soft, Geometry? Shine);
    private static readonly Dictionary<string, Shapes?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static bool Exists(string? kind) => Art(kind) != null;

    private static Shapes? Art(string? kind)
    {
        if (string.IsNullOrEmpty(kind)) return null;
        if (Cache.TryGetValue(kind, out var cached)) return cached;
        var rows = Rows(kind);
        var shapes = rows == null ? null : new Shapes(Build(rows, '#'), Build(rows, '+'), Build(rows, 'o'));
        Cache[kind] = shapes;
        return shapes;
    }

    private static string[]? Rows(string kind)
    {
        if (PixelIconArt.Art.TryGetValue(kind, out var rows)) return rows;
        if (!PixelIconArt.Derived.TryGetValue(kind, out var d) || !PixelIconArt.Art.TryGetValue(d.Source, out var src)) return null;
        var grid = new char[16, 16];
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                (int sx, int sy) = d.How switch
                {
                    PixelIconArt.Transform.FlipX => (15 - x, y),
                    PixelIconArt.Transform.RotateLeft => (15 - y, x),   // apunta hacia arriba
                    _ => (y, 15 - x),                                   // apunta hacia abajo
                };
                grid[y, x] = sx < src[sy].Length ? src[sy][sx] : '.';
            }
        var result = new string[16];
        for (int y = 0; y < 16; y++)
        {
            var sb = new StringBuilder(16);
            for (int x = 0; x < 16; x++) sb.Append(grid[y, x]);
            result[y] = sb.ToString();
        }
        return result;
    }

    private static Geometry? Build(string[] rows, char tone)
    {
        var geo = new StreamGeometry();
        bool any = false;
        using (var ctx = geo.Open())
        {
            for (int y = 0; y < rows.Length; y++)
            {
                string row = rows[y];
                int x = 0;
                while (x < row.Length)
                {
                    if (row[x] != tone) { x++; continue; }
                    int start = x;
                    while (x < row.Length && row[x] == tone) x++;
                    ctx.BeginFigure(new Point(start, y), true, true);
                    ctx.PolyLineTo(new[] { new Point(x, y), new Point(x, y + 1), new Point(start, y + 1) }, false, false);
                    any = true;
                }
            }
        }
        if (!any) return null;
        geo.Freeze();
        return geo;
    }
}

/// <summary>
/// Texto con iconos pixel en lugar de emojis: <c>controls:PixelText.Text="💾 Guardar"</c>
/// en un TextBlock pinta el disquete pixel y luego «Guardar». También vale desde código
/// con <see cref="SetText"/>.
/// </summary>
public static class PixelText
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(PixelText), new PropertyMetadata(null, (d, e) =>
        {
            if (d is TextBlock tb) Fill(tb, e.NewValue as string);
        }));

    public static string? GetText(TextBlock tb) => (string?)tb.GetValue(TextProperty);
    public static void SetText(TextBlock tb, string? value)
    {
        if (GetText(tb) == value) Fill(tb, value);
        else tb.SetValue(TextProperty, value);
    }

    /// <summary>Texto sin los emojis que se convierten en icono (para medir, copiar, etc.).</summary>
    public static string Plain(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var sb = new StringBuilder();
        foreach (var (piece, icon) in Split(text)) if (icon == null) sb.Append(piece);
        return sb.ToString().Trim();
    }

    private static void Fill(TextBlock tb, string? text)
    {
        tb.Inlines.Clear();
        if (string.IsNullOrEmpty(text)) return;
        foreach (var (piece, icon) in Split(text))
        {
            if (icon == null) { tb.Inlines.Add(new Run(piece)); continue; }
            tb.Inlines.Add(new InlineUIContainer(new PixelIcon { Kind = icon }) { BaselineAlignment = BaselineAlignment.Center });
        }
    }

    /// <summary>Trozos de texto normal y de icono, en orden.</summary>
    public static IEnumerable<(string Piece, string? Icon)> Split(string text)
    {
        var plain = new StringBuilder();
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            string element = e.GetTextElement();
            string key = element.Replace("️", "").Replace("︎", "");
            if (key.Length > 0 && PixelIconArt.Emoji.TryGetValue(key, out var kind))
            {
                if (plain.Length > 0) { yield return (plain.ToString(), null); plain.Clear(); }
                yield return (element, kind);
            }
            else plain.Append(element);
        }
        if (plain.Length > 0) yield return (plain.ToString(), null);
    }
}
