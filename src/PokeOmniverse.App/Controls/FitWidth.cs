using System.Windows;
using System.Windows.Controls;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Envoltorio para textos que pueden partirse en varias líneas (subtítulos, avisos): ocupa
/// el ancho que le den, pero no pide ancho propio. Así una cabecera decide si sus botones
/// caben al lado mirando solo el título, y el subtítulo se reparte en las líneas que hagan
/// falta en vez de cortarse.
/// </summary>
public class FitWidth : Decorator
{
    protected override Size MeasureOverride(Size available)
    {
        if (Child == null) return default;
        Child.Measure(available);
        var desired = Child.DesiredSize;
        return new Size(double.IsInfinity(available.Width) ? 0 : desired.Width, desired.Height);
    }
}
