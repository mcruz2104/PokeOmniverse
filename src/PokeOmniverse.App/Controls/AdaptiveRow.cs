using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Fila "contenido + acciones" que se adapta al ancho: si cabe, el primer hijo ocupa el
/// espacio libre y los demás van a la derecha en la misma línea; si no, las acciones bajan
/// a una línea nueva (y a varias si hace falta). Sustituye a las rejillas de dos columnas
/// (* y Auto) de cabeceras y barras de botones, que en una ventana estrecha se pisaban.
/// </summary>
public class AdaptiveRow : Panel
{
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(AdaptiveRow),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty LineSpacingProperty = DependencyProperty.Register(
        nameof(LineSpacing), typeof(double), typeof(AdaptiveRow),
        new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MainMinWidthProperty = DependencyProperty.Register(
        nameof(MainMinWidth), typeof(double), typeof(AdaptiveRow),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty WrappedAlignmentProperty = DependencyProperty.Register(
        nameof(WrappedAlignment), typeof(HorizontalAlignment), typeof(AdaptiveRow),
        new FrameworkPropertyMetadata(HorizontalAlignment.Left, FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>Separación horizontal entre el contenido y las acciones (y entre acciones).</summary>
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>Separación vertical cuando las acciones bajan de línea.</summary>
    public double LineSpacing { get => (double)GetValue(LineSpacingProperty); set => SetValue(LineSpacingProperty, value); }

    /// <summary>
    /// Ancho que necesita el primer hijo para compartir línea con las acciones. Sin indicar
    /// (NaN) se usa su ancho natural, el que ocuparía sin cortar ni partir el texto.
    /// </summary>
    public double MainMinWidth { get => (double)GetValue(MainMinWidthProperty); set => SetValue(MainMinWidthProperty, value); }

    /// <summary>Dónde van las acciones cuando bajan de línea.</summary>
    public HorizontalAlignment WrappedAlignment { get => (HorizontalAlignment)GetValue(WrappedAlignmentProperty); set => SetValue(WrappedAlignmentProperty, value); }

    /// <summary>True si ahora mismo las acciones van debajo del contenido.</summary>
    public bool IsWrapped { get; private set; }

    private readonly List<List<UIElement>> _lines = new();

    private IEnumerable<UIElement> Trailing()
    {
        for (int i = 1; i < InternalChildren.Count; i++)
            if (InternalChildren[i] is { Visibility: not Visibility.Collapsed } c)
                yield return c;
    }

    protected override Size MeasureOverride(Size available)
    {
        _lines.Clear();
        if (InternalChildren.Count == 0) return default;
        var main = InternalChildren[0];
        double width = available.Width;
        var unbounded = new Size(double.PositiveInfinity, available.Height);

        double trailingWidth = 0, trailingHeight = 0;
        int count = 0;
        foreach (var child in Trailing())
        {
            child.Measure(unbounded);
            trailingWidth += child.DesiredSize.Width;
            trailingHeight = Math.Max(trailingHeight, child.DesiredSize.Height);
            count++;
        }
        if (count > 1) trailingWidth += Spacing * (count - 1);
        double trailingBlock = count > 0 ? trailingWidth + Spacing : 0;

        double mainNeed;
        if (double.IsNaN(MainMinWidth))
        {
            main.Measure(unbounded);
            mainNeed = main.DesiredSize.Width;
        }
        else mainNeed = MainMinWidth;

        IsWrapped = count > 0 && !double.IsInfinity(width) && mainNeed + trailingBlock > width + 0.5;
        if (!IsWrapped)
        {
            double mainWidth = double.IsInfinity(width) ? double.PositiveInfinity : Math.Max(0, width - trailingBlock);
            main.Measure(new Size(mainWidth, available.Height));
            double w = double.IsInfinity(width) ? main.DesiredSize.Width + trailingBlock : width;
            return new Size(w, Math.Max(main.DesiredSize.Height, trailingHeight));
        }

        // Debajo: las acciones se reparten en líneas como en un WrapPanel.
        main.Measure(new Size(width, available.Height));
        double height = main.DesiredSize.Height;
        var line = new List<UIElement>();
        double lineWidth = 0;
        foreach (var child in Trailing())
        {
            if (child.DesiredSize.Width > width) child.Measure(new Size(width, available.Height));
            double add = (line.Count > 0 ? Spacing : 0) + child.DesiredSize.Width;
            if (line.Count > 0 && lineWidth + add > width + 0.5)
            {
                _lines.Add(line);
                line = new List<UIElement>();
                lineWidth = 0;
                add = child.DesiredSize.Width;
            }
            line.Add(child);
            lineWidth += add;
        }
        if (line.Count > 0) _lines.Add(line);
        foreach (var l in _lines)
            height += LineSpacing + LineHeight(l);
        return new Size(width, height);
    }

    private static double LineHeight(List<UIElement> line)
    {
        double h = 0;
        foreach (var c in line) h = Math.Max(h, c.DesiredSize.Height);
        return h;
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (InternalChildren.Count == 0) return final;
        var main = InternalChildren[0];
        if (!IsWrapped)
        {
            double x = final.Width;
            var trailing = new List<UIElement>(Trailing());
            for (int i = trailing.Count - 1; i >= 0; i--)
            {
                var c = trailing[i];
                x -= c.DesiredSize.Width;
                c.Arrange(new Rect(Math.Max(0, x), 0, c.DesiredSize.Width, final.Height));
                x -= Spacing;
            }
            main.Arrange(new Rect(0, 0, Math.Max(0, x), final.Height));
            return final;
        }

        main.Arrange(new Rect(0, 0, final.Width, main.DesiredSize.Height));
        double y = main.DesiredSize.Height;
        foreach (var line in _lines)
        {
            y += LineSpacing;
            double h = LineHeight(line);
            double total = 0;
            foreach (var c in line) total += c.DesiredSize.Width;
            total += Spacing * (line.Count - 1);
            double x = WrappedAlignment switch
            {
                HorizontalAlignment.Right => Math.Max(0, final.Width - total),
                HorizontalAlignment.Center => Math.Max(0, (final.Width - total) / 2),
                _ => 0
            };
            foreach (var c in line)
            {
                double w = Math.Min(c.DesiredSize.Width, final.Width);
                c.Arrange(new Rect(x, y, w, h));
                x += w + Spacing;
            }
            y += h;
        }
        return final;
    }
}
