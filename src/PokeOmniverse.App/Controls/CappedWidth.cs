using System;
using System.Windows;
using System.Windows.Controls;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Ocupa todo el ancho que haya hasta <see cref="Cap"/> y se queda pegado a la izquierda.
/// Sirve para barras como las de "Modificar nivel": con sitio miden lo mismo que antes
/// (un ancho fijo), pero en una columna estrecha encogen en vez de quedarse cortadas.
/// </summary>
public class CappedWidth : Decorator
{
    public static readonly DependencyProperty CapProperty = DependencyProperty.Register(
        nameof(Cap), typeof(double), typeof(CappedWidth),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Ancho máximo.</summary>
    public double Cap { get => (double)GetValue(CapProperty); set => SetValue(CapProperty, value); }

    protected override Size MeasureOverride(Size available)
    {
        if (Child == null) return default;
        double width = Math.Min(available.Width, Cap);
        Child.Measure(new Size(width, available.Height));
        return new Size(double.IsInfinity(width) ? Child.DesiredSize.Width : width, Child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        Child?.Arrange(new Rect(0, 0, Math.Min(final.Width, Cap), final.Height));
        return final;
    }
}
