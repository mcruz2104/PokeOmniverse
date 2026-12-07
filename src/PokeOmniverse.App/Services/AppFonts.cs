using System;
using System.Windows.Media;

namespace PokeOmniverse.App.Services;

/// <summary>
/// Fuentes pixel que van dentro de la app (Assets/Fonts, Pixel Operator, licencia CC0)
/// y cómo crear un <see cref="FontFamily"/> tanto para ellas como para las del sistema.
/// </summary>
public static class AppFonts
{
    public const string Pixel8 = "Pixel Operator 8";
    public const string Pixel = "Pixel Operator";
    public const string PixelMono = "Pixel Operator Mono 8";

    public static readonly string[] Bundled = { Pixel8, Pixel, PixelMono };

    private static readonly Uri BaseUri = new("pack://application:,,,/");

    /// <summary>
    /// Crea la familia indicada con Segoe UI de respaldo (por si falta algún símbolo).
    /// Las fuentes incluidas se cargan desde los recursos de la app.
    /// </summary>
    public static FontFamily Create(string name)
    {
        foreach (var bundled in Bundled)
            if (string.Equals(name, bundled, StringComparison.OrdinalIgnoreCase))
                return new FontFamily(BaseUri, $"./Assets/Fonts/#{bundled}, Segoe UI, Segoe UI Symbol");
        return new FontFamily($"{name}, Segoe UI");
    }
}
