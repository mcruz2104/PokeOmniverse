using System;
using System.Windows;
using System.Windows.Controls;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Red de seguridad para ventanas muy estrechas: el contenido ocupa exactamente el ancho
/// visible (así sus paneles se recolocan solos), pero nunca menos de
/// <see cref="MinContentWidth"/>; por debajo de eso aparece una barra horizontal en vez de
/// apretar las pantallas hasta que se corten. En vertical no desplaza nada: cada pantalla
/// tiene ya sus propias barras.
/// </summary>
public class MinWidthScrollViewer : ScrollViewer
{
    public static readonly DependencyProperty MinContentWidthProperty = DependencyProperty.Register(
        nameof(MinContentWidth), typeof(double), typeof(MinWidthScrollViewer),
        new FrameworkPropertyMetadata(0.0, (d, _) => ((MinWidthScrollViewer)d).Fit()));

    /// <summary>Ancho por debajo del cual el contenido deja de encoger y aparece la barra horizontal.</summary>
    public double MinContentWidth { get => (double)GetValue(MinContentWidthProperty); set => SetValue(MinContentWidthProperty, value); }

    public MinWidthScrollViewer()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        SizeChanged += (_, _) => Fit();
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        Fit();
    }

    private void Fit()
    {
        if (Content is not FrameworkElement content || ActualWidth <= 0) return;
        double width = Math.Max(MinContentWidth, ActualWidth - Padding.Left - Padding.Right - BorderThickness.Left - BorderThickness.Right);
        if (double.IsNaN(content.Width) || Math.Abs(content.Width - width) > 0.5)
            content.Width = width;
    }
}
