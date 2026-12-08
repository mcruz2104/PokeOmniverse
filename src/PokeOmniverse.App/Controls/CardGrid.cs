using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Rejilla de tarjetas que se adapta al ancho: tantas columnas como quepan con al menos
/// <see cref="MinItemWidth"/> cada una, y las tarjetas estiradas para llenar la fila. Sustituye
/// a los WrapPanel con tarjetas de ancho fijo, que en una ventana estrecha se salían por la
/// derecha. El margen de cada tarjeta hace de separación.
/// </summary>
public class CardGrid : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(CardGrid),
        new FrameworkPropertyMetadata(320.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Ancho mínimo de cada tarjeta (con su margen).</summary>
    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }

    private int _columns = 1;
    private double _cellWidth;
    private readonly List<double> _rowHeights = new();

    private List<UIElement> Visible() => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();

    protected override Size MeasureOverride(Size available)
    {
        var kids = Visible();
        _rowHeights.Clear();
        double min = Math.Max(1, MinItemWidth);
        if (double.IsInfinity(available.Width))
        {
            _columns = Math.Max(1, kids.Count);
            _cellWidth = min;
        }
        else
        {
            _columns = Math.Max(1, (int)Math.Floor((available.Width + 0.5) / min));
            _cellWidth = available.Width / _columns;
        }

        double height = 0;
        for (int start = 0; start < kids.Count; start += _columns)
        {
            double rowH = 0;
            for (int i = start; i < Math.Min(kids.Count, start + _columns); i++)
            {
                kids[i].Measure(new Size(_cellWidth, double.PositiveInfinity));
                rowH = Math.Max(rowH, kids[i].DesiredSize.Height);
            }
            _rowHeights.Add(rowH);
            height += rowH;
        }
        double width = double.IsInfinity(available.Width) ? _cellWidth * Math.Min(_columns, kids.Count) : available.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var kids = Visible();
        double cell = _columns > 0 ? final.Width / _columns : final.Width;
        double y = 0;
        int row = 0;
        for (int start = 0; start < kids.Count; start += _columns, row++)
        {
            double h = row < _rowHeights.Count ? _rowHeights[row] : 0;
            for (int i = start; i < Math.Min(kids.Count, start + _columns); i++)
                kids[i].Arrange(new Rect((i - start) * cell, y, cell, h));
            y += h;
        }
        return final;
    }
}
