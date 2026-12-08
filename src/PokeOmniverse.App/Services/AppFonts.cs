using System;
using System.Linq;
using System.Windows.Media;

namespace PokeOmniverse.App.Services;

/// <summary>
/// Fuente que va dentro de la app (Assets/Fonts).
/// </summary>
/// <param name="Name">Nombre de la familia tal y como viene en el archivo.</param>
/// <param name="Step">
/// Escalón de tamaño (px de pantalla): los tamaños automáticos son múltiplos de esto.
/// 0 = la fuente no está dibujada en una rejilla exacta y se pinta suavizada a cualquier tamaño.
/// </param>
/// <param name="PixelGrid">
/// Píxeles de la letra por em: si el tamaño en píxeles de pantalla es múltiplo de esto, cada
/// píxel de la letra ocupa un número entero de píxeles y se ve nítida.
/// </param>
/// <param name="BodyTarget">Tamaño aproximado (px lógicos) del texto normal con la letra al 100 %.</param>
public sealed record BundledFont(string Name, double Step, double PixelGrid, double BodyTarget, string License)
{
    public bool IsGrid => Step > 0;
}

/// <summary>
/// Fuentes pixel que van dentro de la app y cómo crear un <see cref="FontFamily"/> tanto para
/// ellas como para las del sistema.
/// </summary>
public static class AppFonts
{
    public const string Pixel8 = "Pixel Operator 8";
    public const string Pixel = "Pixel Operator";
    public const string PixelMono = "Pixel Operator Mono 8";
    public const string PressStart = "Press Start 2P";
    public const string Silkscreen = "Silkscreen";
    public const string Vt323 = "VT323";
    public const string PixelifySans = "Pixelify Sans";

    /// <summary>
    /// Las Pixel Operator (CC0) van en escalones de 8 como siempre (la normal está dibujada en
    /// una rejilla de 16 y las "8" en una de 8). Press Start 2P y Silkscreen (OFL) también son de
    /// rejilla 8; Silkscreen es más bajita, así que su texto normal va un escalón más grande.
    /// VT323 y Pixelify Sans (OFL) no tienen rejilla exacta y se pintan suavizadas.
    /// </summary>
    public static readonly BundledFont[] Bundled =
    {
        new(Pixel8, 8, 8, 13, "CC0"),
        new(Pixel, 8, 16, 13, "CC0"),
        new(PixelMono, 8, 8, 13, "CC0"),
        new(PressStart, 8, 8, 13, "OFL"),
        new(Silkscreen, 8, 8, 20, "OFL"),
        new(Vt323, 0, 0, 20, "OFL"),
        new(PixelifySans, 0, 0, 15, "OFL"),
    };

    public static BundledFont? Find(string? name) =>
        Bundled.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    private static readonly Uri BaseUri = new("pack://application:,,,/");

    /// <summary>
    /// Crea la familia indicada con Segoe UI de respaldo (por si falta algún símbolo).
    /// Las fuentes incluidas se cargan desde los recursos de la app.
    /// </summary>
    public static FontFamily Create(string name)
    {
        if (Find(name) is { } bundled)
            return new FontFamily(BaseUri, $"./Assets/Fonts/#{bundled.Name}, Segoe UI, Segoe UI Symbol");
        return new FontFamily($"{name}, Segoe UI");
    }
}
