using System.Globalization;
using System.Text.Json;

namespace PokeOmniverse.Core.Services;

/// <summary>Color RGB sin dependencias de WPF, con las operaciones que usa el sistema de temas.</summary>
public readonly record struct ThemeColor(byte R, byte G, byte B)
{
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    public static bool TryParse(string? text, out ThemeColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim().TrimStart('#');
        if (s.Length == 3) s = string.Concat(s.Select(c => new string(c, 2)));
        if (s.Length == 8) s = s[2..]; // #AARRGGBB: se ignora la transparencia
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return false;
        color = new ThemeColor((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    public static ThemeColor Parse(string text) =>
        TryParse(text, out var c) ? c : throw new FormatException($"Color no válido: {text}");

    /// <summary>Tono 0-360, saturación y brillo 0-1.</summary>
    public static ThemeColor FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);
        double c = v * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = v - c;
        (double r, double g, double b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return new ThemeColor(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    public (double H, double S, double V) ToHsv()
    {
        double r = R / 255d, g = G / 255d, b = B / 255d;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }
        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }

    /// <summary>Mezcla con otro color: amount 0 = este color, 1 = el otro.</summary>
    public ThemeColor Mix(ThemeColor other, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return new ThemeColor(
            ToByte((R + (other.R - R) * amount) / 255d),
            ToByte((G + (other.G - G) * amount) / 255d),
            ToByte((B + (other.B - B) * amount) / 255d));
    }

    public ThemeColor Lighten(double amount) => Mix(White, amount);
    public ThemeColor Darken(double amount) => Mix(Black, amount);

    /// <summary>Luminancia relativa (WCAG), 0 = negro, 1 = blanco.</summary>
    public double Luminance
    {
        get
        {
            static double Lin(byte c)
            {
                double v = c / 255d;
                return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Lin(R) + 0.7152 * Lin(G) + 0.0722 * Lin(B);
        }
    }

    public static double Contrast(ThemeColor a, ThemeColor b)
    {
        double l1 = Math.Max(a.Luminance, b.Luminance), l2 = Math.Min(a.Luminance, b.Luminance);
        return (l1 + 0.05) / (l2 + 0.05);
    }

    /// <summary>
    /// Texto legible sobre este color: blanco siempre que se lea bien (queda mejor sobre
    /// rojos, naranjas oscuros o azules), y casi negro sobre colores claros como el amarillo.
    /// </summary>
    public ThemeColor ReadableText() =>
        Contrast(this, White) >= 3.0 || Contrast(this, White) >= Contrast(this, NearBlack) ? White : NearBlack;

    public static readonly ThemeColor White = new(255, 255, 255);
    public static readonly ThemeColor Black = new(0, 0, 0);
    public static readonly ThemeColor NearBlack = new(0x0f, 0x17, 0x2a);

    private static byte ToByte(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
}

/// <summary>Colores de fondo, texto y bordes de un tema base (Oscuro, Claro, Sepia...).</summary>
public sealed record ThemeBase(
    string Id,
    string NameEs,
    string NameEn,
    bool IsDark,
    string BgDarkest,
    string BgMain,
    string Card,
    string CardHover,
    string CardBorder,
    string ControlBg,
    string ControlBorder,
    string TextPrimary,
    string TextSecondary,
    string TextMuted,
    string ScrollThumb,
    string ScrollThumbHover,
    string BadgeSuccessBg,
    string BadgeWarningBg,
    string Amber,
    string Rose);

/// <summary>Color de acento predefinido (con nombre de Pokémon para elegir rápido).</summary>
public sealed record AccentPreset(string NameEs, string NameEn, string Hex);

/// <summary>Personalización visual guardada en settings.json.</summary>
public class AppearanceSettings
{
    public const string DefaultAccent = "#6366F1";
    public const string DefaultSecondary = "#8B5CF6";
    public const string DefaultSuccess = "#10B981";
    public const string DefaultFont = "Pixel Operator 8";
    public const double MinFontScale = 0.7, MaxFontScale = 1.6;

    /// <summary>Id del tema base (ver <see cref="ThemePresets.Bases"/>).</summary>
    public string BaseTheme { get; set; } = "dark";

    /// <summary>Color principal (botones, selección, bordes activos).</summary>
    public string AccentColor { get; set; } = DefaultAccent;

    /// <summary>Si es true, el color secundario se calcula a partir del principal.</summary>
    public bool SecondaryAuto { get; set; } = true;

    /// <summary>Color secundario (segundo tono del degradado y detalles).</summary>
    public string SecondaryColor { get; set; } = DefaultSecondary;

    /// <summary>Color de éxito (botones verdes de confirmar, indicadores OK).</summary>
    public string SuccessColor { get; set; } = DefaultSuccess;

    /// <summary>Si es true, los botones de confirmar y los indicadores de "todo bien" usan el color secundario en vez del de éxito.</summary>
    public bool SuccessUsesSecondary { get; set; }

    /// <summary>Cuánto se tiñen los fondos con el color principal (0 - 0.35).</summary>
    public double BackgroundTint { get; set; }

    /// <summary>Intensidad del degradado de la cabecera (0 = plana, 1 = máximo).</summary>
    public double HeaderGlow { get; set; } = 1.0;

    /// <summary>Escala de la interfaz (0.8 - 1.4).</summary>
    public double UiScale { get; set; } = 1.0;

    /// <summary>Multiplicador del redondeo de esquinas (0 = cuadradas, 2 = muy redondeadas).</summary>
    public double Roundness { get; set; } = 1.0;

    /// <summary>Sube cuando cambia la fuente por defecto: los ajustes guardados antes pasan a la nueva.</summary>
    public int FontVersion { get; set; }
    public string FontFamily { get; set; } = DefaultFont;

    /// <summary>Tamaño de la letra sobre el que toca por pantalla y fuente (0.7 - 1.6; 1 = automático).</summary>
    public double FontScale { get; set; } = 1.0;

    public AppearanceSettings Clone() => (AppearanceSettings)MemberwiseClone();

    /// <summary>Corrige valores fuera de rango o colores no válidos (p. ej. tras editar el JSON a mano).</summary>
    public AppearanceSettings Normalize()
    {
        if (ThemePresets.FindBase(BaseTheme) == null) BaseTheme = "dark";
        AccentColor = NormalizeHex(AccentColor, DefaultAccent);
        SecondaryColor = NormalizeHex(SecondaryColor, DefaultSecondary);
        SuccessColor = NormalizeHex(SuccessColor, DefaultSuccess);
        BackgroundTint = Clamp(BackgroundTint, 0, 0.35, 0);
        HeaderGlow = Clamp(HeaderGlow, 0, 1, 1);
        UiScale = Clamp(UiScale, 0.8, 1.4, 1);
        Roundness = Clamp(Roundness, 0, 2, 1);
        FontScale = Clamp(FontScale, MinFontScale, MaxFontScale, 1);
        if (FontVersion < 1) { if (string.IsNullOrWhiteSpace(FontFamily) || FontFamily == "Segoe UI") FontFamily = DefaultFont; FontVersion = 1; }
        if (string.IsNullOrWhiteSpace(FontFamily)) FontFamily = DefaultFont;
        return this;
    }

    private static string NormalizeHex(string? value, string fallback) =>
        ThemeColor.TryParse(value, out var c) ? c.ToHex() : fallback;

    private static double Clamp(double v, double min, double max, double fallback) =>
        double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;

    private static readonly JsonSerializerOptions CodeJson = new() { WriteIndented = false };

    /// <summary>Texto compacto para compartir el tema (se puede pegar en otro PC).</summary>
    public string ToShareCode() => "POTHEME:" + Convert.ToBase64String(
        System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this, CodeJson)));

    public static AppearanceSettings? FromShareCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        string s = code.Trim();
        try
        {
            if (s.StartsWith("POTHEME:", StringComparison.OrdinalIgnoreCase))
                s = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(s[8..]));
            if (!s.StartsWith('{')) return null;
            return JsonSerializer.Deserialize<AppearanceSettings>(s)?.Normalize();
        }
        catch
        {
            return null;
        }
    }
}

public static class ThemePresets
{
    public static readonly IReadOnlyList<ThemeBase> Bases = new[]
    {
        new ThemeBase("dark", "Oscuro", "Dark", true,
            "#070B14", "#0B1120", "#121C33", "#172440", "#23324D", "#0F172A", "#475569",
            "#F8FAFC", "#94A3B8", "#64748B", "#334155", "#475569", "#064E3B", "#451A03", "#F59E0B", "#F43F5E"),
        new ThemeBase("dim", "Oscuro suave", "Dim", true,
            "#1A1D24", "#22262E", "#2B3039", "#333944", "#3D4451", "#262A33", "#5A6372",
            "#ECEFF4", "#A3ACB9", "#7B8494", "#4A5262", "#5F6878", "#1F4D3D", "#4D3517", "#F5A524", "#F4566E"),
        new ThemeBase("amoled", "Negro total", "Pure black", true,
            "#000000", "#000000", "#0C0C0E", "#141417", "#26262B", "#08080A", "#3F3F46",
            "#FAFAFA", "#A1A1AA", "#71717A", "#27272A", "#3F3F46", "#052E1F", "#2E1503", "#F59E0B", "#F43F5E"),
        new ThemeBase("midnight", "Medianoche", "Midnight", true,
            "#05050F", "#0A0A1F", "#121233", "#1A1A45", "#2A2A5C", "#0E0E28", "#4A4A80",
            "#F0F0FF", "#A0A0CC", "#70709A", "#2F2F5C", "#45457A", "#0A3D33", "#3D2508", "#F5A524", "#F4566E"),
        new ThemeBase("softlight", "Claro suave", "Soft light", false,
            "#C9CED6", "#D5D9E0", "#E1E4EA", "#E8EAEF", "#B4BAC5", "#E6E9EE", "#8D95A3",
            "#1E2430", "#3D4553", "#5F6776", "#B0B6C1", "#8D95A3", "#C2E8D6", "#EFE1BD", "#C2680A", "#D0193F"),
        new ThemeBase("light", "Claro", "Light", false,
            "#E2E8F0", "#F1F5F9", "#FFFFFF", "#F8FAFC", "#CBD5E1", "#FFFFFF", "#94A3B8",
            "#0F172A", "#334155", "#64748B", "#CBD5E1", "#94A3B8", "#D1FAE5", "#FEF3C7", "#D97706", "#E11D48"),
        new ThemeBase("sepia", "Sepia", "Sepia", false,
            "#E6DCC8", "#EFE6D4", "#F8F1E3", "#FBF6EC", "#D6C7A8", "#FBF6EC", "#A8977A",
            "#3B2F22", "#5C4B38", "#857257", "#D6C7A8", "#B3A184", "#D5EAD0", "#F3E2B8", "#B45309", "#BE123C"),
    };

    public static readonly IReadOnlyList<AccentPreset> Accents = new[]
    {
        new AccentPreset("Índigo (original)", "Indigo (default)", "#6366F1"),
        new AccentPreset("Poké Ball", "Poké Ball", "#E3350D"),
        new AccentPreset("Pikachu", "Pikachu", "#F7C61C"),
        new AccentPreset("Charizard", "Charizard", "#F08030"),
        new AccentPreset("Bulbasaur", "Bulbasaur", "#3FB68B"),
        new AccentPreset("Squirtle", "Squirtle", "#3B9BE8"),
        new AccentPreset("Lapras", "Lapras", "#22B8CF"),
        new AccentPreset("Gengar", "Gengar", "#7B4FC9"),
        new AccentPreset("Mewtwo", "Mewtwo", "#B07CC6"),
        new AccentPreset("Sylveon", "Sylveon", "#EC6FA8"),
        new AccentPreset("Rayquaza", "Rayquaza", "#2FA36B"),
        new AccentPreset("Umbreon", "Umbreon", "#E8C547"),
        new AccentPreset("Lucario", "Lucario", "#3D6FC2"),
        new AccentPreset("Magikarp", "Magikarp", "#E8612C"),
        new AccentPreset("Pizarra", "Slate", "#64748B"),
        new AccentPreset("Blanco", "White", "#E5E7EB"),
    };

    public static ThemeBase? FindBase(string? id) =>
        Bases.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Paleta final: colores sólidos y degradados por nombre de recurso.</summary>
public sealed class ThemePalette
{
    public required ThemeBase Base { get; init; }
    public Dictionary<string, ThemeColor> Solids { get; } = new();
    public Dictionary<string, (ThemeColor Start, ThemeColor End)> Gradients { get; } = new();
    public Dictionary<string, double> Radii { get; } = new();
}

/// <summary>Calcula todos los colores de la aplicación a partir de la personalización.</summary>
public static class ThemePaletteBuilder
{
    /// <summary>Secundario automático: mismo color girado 20° en el círculo cromático.</summary>
    public static ThemeColor DeriveSecondary(ThemeColor accent)
    {
        var (h, s, v) = accent.ToHsv();
        if (s < 0.08) return accent.Mix(ThemeColor.White, 0.25); // grises: solo un poco más claro
        return ThemeColor.FromHsv(h + 20, Math.Min(1, s * 1.05), Math.Min(1, v * 1.02 + 0.02));
    }

    public static ThemePalette Build(AppearanceSettings input)
    {
        var settings = input.Clone().Normalize();
        var b = ThemePresets.FindBase(settings.BaseTheme)!;
        var p = new ThemePalette { Base = b };
        bool dark = b.IsDark;

        var accent = ThemeColor.Parse(settings.AccentColor);
        var secondary = settings.SecondaryAuto ? DeriveSecondary(accent) : ThemeColor.Parse(settings.SecondaryColor);
        var success = settings.SuccessUsesSecondary ? secondary : ThemeColor.Parse(settings.SuccessColor);
        double tint = settings.BackgroundTint;

        ThemeColor Bg(string hex, double weight = 1) => ThemeColor.Parse(hex).Mix(accent, tint * weight);

        var main = Bg(b.BgMain);
        var card = Bg(b.Card, 0.9);

        p.Solids["BrushBgDarkest"] = Bg(b.BgDarkest);
        p.Solids["BrushBgMain"] = main;
        p.Solids["BrushBgBase"] = main;
        p.Solids["BrushCardBg"] = card;
        p.Solids["BrushCardBgHover"] = Bg(b.CardHover, 0.9);
        p.Solids["BrushCardBorder"] = Bg(b.CardBorder, 1.2);
        p.Solids["BrushControlBg"] = Bg(b.ControlBg, 0.8);
        p.Solids["BrushControlBorder"] = Bg(b.ControlBorder, 0.8);
        p.Solids["BrushTextPrimary"] = ThemeColor.Parse(b.TextPrimary);
        p.Solids["BrushTextSecondary"] = ThemeColor.Parse(b.TextSecondary);
        p.Solids["BrushTextMuted"] = ThemeColor.Parse(b.TextMuted);
        p.Solids["BrushScrollTrack"] = main;
        p.Solids["BrushScrollThumb"] = Bg(b.ScrollThumb, 0.8);
        p.Solids["BrushScrollThumbHover"] = Bg(b.ScrollThumbHover, 0.8);
        p.Solids["BrushBadgeSuccessBg"] = ThemeColor.Parse(b.BadgeSuccessBg);
        p.Solids["BrushBadgeWarningBg"] = ThemeColor.Parse(b.BadgeWarningBg);
        p.Solids["BrushAmber"] = ThemeColor.Parse(b.Amber);
        p.Solids["BrushRose"] = ThemeColor.Parse(b.Rose);

        // Acento
        p.Solids["BrushBrandPrimary"] = accent;
        p.Solids["BrushBrandSecondary"] = secondary;
        p.Solids["BrushCardBorderHover"] = dark ? accent.Lighten(0.12) : accent;
        p.Solids["BrushControlBorderHover"] = dark ? accent.Lighten(0.3) : accent.Darken(0.1);
        p.Solids["BrushIconBoxBg"] = card.Mix(accent, dark ? 0.25 : 0.12);
        p.Solids["BrushIconBoxBorder"] = card.Mix(accent, 0.6);
        p.Solids["BrushBrandBorder"] = accent.Lighten(0.35);
        p.Solids["BrushBrandBorderHover"] = accent.Lighten(0.7);
        p.Solids["BrushOnBrand"] = accent.Mix(secondary, 0.5).ReadableText();
        p.Solids["BrushAccentSoft"] = card.Mix(accent, dark ? 0.4 : 0.22);
        p.Solids["BrushAccentText"] = dark ? accent.Lighten(0.45) : accent.Darken(0.25);
        p.Gradients["BrushBrandGradient"] = (accent, secondary);

        // Éxito
        var successDark = success.Darken(0.2);
        p.Solids["BrushEmerald"] = success;
        p.Solids["BrushEmeraldDark"] = successDark;
        p.Solids["BrushSuccessBorder"] = success.Lighten(0.35);
        p.Solids["BrushSuccessBorderHover"] = success.Lighten(0.7);
        p.Solids["BrushOnSuccess"] = successDark.Mix(success, 0.5).ReadableText();
        p.Gradients["BrushEmeraldGradient"] = (successDark, success);

        // Cabecera
        double glow = settings.HeaderGlow * (dark ? 0.22 : 0.12);
        p.Gradients["BrushHeaderGradient"] = (main.Mix(accent, glow), main);

        // Redondeo
        double r = settings.Roundness;
        p.Radii["RadiusCard"] = Math.Round(14 * r, 1);
        p.Radii["RadiusControl"] = Math.Round(10 * r, 1);
        p.Radii["RadiusSmall"] = Math.Round(8 * r, 1);

        return p;
    }
}
