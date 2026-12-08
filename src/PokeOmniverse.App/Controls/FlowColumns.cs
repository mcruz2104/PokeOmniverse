using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Columnas de opciones que se adaptan al ancho: cada hijo es una columna. Si caben todas
/// con al menos <see cref="MinColumnWidth"/> van una al lado de otra (con los pesos de
/// <see cref="Weights"/>, como "2,1"); si no, se usan menos columnas y las que sobran bajan
/// a la fila siguiente, en vez de apretarse hasta pisarse unas con otras.
/// </summary>
public class FlowColumns : Panel
{
    public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(
        nameof(MinColumnWidth), typeof(double), typeof(FlowColumns),
        new FrameworkPropertyMetadata(240.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ColumnSpacingProperty = DependencyProperty.Register(
        nameof(ColumnSpacing), typeof(double), typeof(FlowColumns),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty RowSpacingProperty = DependencyProperty.Register(
        nameof(RowSpacing), typeof(double), typeof(FlowColumns),
        new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty WeightsProperty = DependencyProperty.Register(
        nameof(Weights), typeof(string), typeof(FlowColumns),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Ancho mínimo de una columna (en la de más peso si hay pesos).</summary>
    public double MinColumnWidth { get => (double)GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }
    public double ColumnSpacing { get => (double)GetValue(ColumnSpacingProperty); set => SetValue(ColumnSpacingProperty, value); }
    public double RowSpacing { get => (double)GetValue(RowSpacingProperty); set => SetValue(RowSpacingProperty, value); }

    /// <summary>Pesos de las columnas cuando caben todas, p. ej. "2,1". Vacío: todas iguales.</summary>
    public string Weights { get => (string)GetValue(WeightsProperty); set => SetValue(WeightsProperty, value); }

    private int _columns = 1;
    private double[] _widths = Array.Empty<double>();
    private readonly List<double> _rowHeights = new();

    private List<UIElement> Visible() => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();

    private double[] WeightsFor(int cols, int total) =>
        cols == total ? ParseWeights(cols) : Enumerable.Repeat(1.0, cols).ToArray();

    private double[] ParseWeights(int count)
    {
        var parts = (Weights ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var w = new double[count];
        for (int i = 0; i < count; i++)
            w[i] = i < parts.Length && double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 ? v : 1;
        return w;
    }

    protected override Size MeasureOverride(Size available)
    {
        var kids = Visible();
        _rowHeights.Clear();
        if (kids.Count == 0) return default;
        double width = available.Width;

        if (double.IsInfinity(width))
        {
            // Sin límite de ancho: todas en una fila con su ancho natural.
            double total = 0, h = 0;
            foreach (var c in kids)
            {
                c.Measure(new Size(double.PositiveInfinity, available.Height));
                total += c.DesiredSize.Width;
                h = Math.Max(h, c.DesiredSize.Height);
            }
            _columns = kids.Count;
            _widths = kids.Select(c => c.DesiredSize.Width).ToArray();
            _rowHeights.Add(h);
            return new Size(total + ColumnSpacing * (kids.Count - 1), h);
        }

        // Cuántas columnas caben: todas (también la más estrecha) tienen que llegar al mínimo.
        // Si no caben todas, las que quedan tienen el mismo ancho.
        int cols = kids.Count;
        while (cols > 1)
        {
            var w = WeightsFor(cols, kids.Count);
            double usable = width - ColumnSpacing * (cols - 1);
            if (usable * w.Min() / w.Sum() >= MinColumnWidth) break;
            cols--;
        }
        _columns = cols;
        var weights = WeightsFor(cols, kids.Count);
        double usableWidth = Math.Max(0, width - ColumnSpacing * (cols - 1));
        _widths = weights.Select(x => usableWidth * x / weights.Sum()).ToArray();

        double height = 0;
        for (int start = 0; start < kids.Count; start += cols)
        {
            double rowH = 0;
            for (int i = start; i < Math.Min(kids.Count, start + cols); i++)
            {
                kids[i].Measure(new Size(_widths[i - start], available.Height));
                rowH = Math.Max(rowH, kids[i].DesiredSize.Height);
            }
            _rowHeights.Add(rowH);
            height += rowH + (start > 0 ? RowSpacing : 0);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var kids = Visible();
        if (kids.Count == 0 || _widths.Length == 0) return final;
        // Si al final hay otro ancho que el medido, las columnas se estiran o encogen a la par.
        double sum = _widths.Sum();
        double scale = sum > 0 ? Math.Max(0, final.Width - ColumnSpacing * (_columns - 1)) / sum : 1;

        double y = 0;
        int row = 0;
        for (int start = 0; start < kids.Count; start += _columns, row++)
        {
            double x = 0;
            double h = row < _rowHeights.Count ? _rowHeights[row] : 0;
            for (int i = start; i < Math.Min(kids.Count, start + _columns); i++)
            {
                double w = _widths[i - start] * scale;
                kids[i].Arrange(new Rect(x, y, w, h));
                x += w + ColumnSpacing;
            }
            y += h + RowSpacing;
        }
        return final;
    }
}
