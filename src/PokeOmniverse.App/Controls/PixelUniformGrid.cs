using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// UniformGrid en el que todas las casillas miden exactamente los mismos píxeles de pantalla.
/// El UniformGrid normal reparte anchos con decimales y, con el escalado de Windows (125 %,
/// 175 %…), una columna o fila se queda con el píxel sobrante y se ve más separada. Aquí el
/// sobrante va repartido a los dos lados de la rejilla.
/// </summary>
public class PixelUniformGrid : UniformGrid
{
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        int cols = Math.Max(1, Columns), rows = Math.Max(1, Rows);
        var dpi = VisualTreeHelper.GetDpi(this);

        double cellW = Math.Floor(arrangeSize.Width * dpi.DpiScaleX / cols) / dpi.DpiScaleX;
        double cellH = Math.Floor(arrangeSize.Height * dpi.DpiScaleY / rows) / dpi.DpiScaleY;
        double offsetX = Math.Floor((arrangeSize.Width - cellW * cols) / 2 * dpi.DpiScaleX) / dpi.DpiScaleX;
        double offsetY = Math.Floor((arrangeSize.Height - cellH * rows) / 2 * dpi.DpiScaleY) / dpi.DpiScaleY;

        int i = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            int r = i / cols, c = i % cols;
            child.Arrange(new Rect(offsetX + c * cellW, offsetY + r * cellH, cellW, cellH));
            i++;
        }
        return arrangeSize;
    }
}
