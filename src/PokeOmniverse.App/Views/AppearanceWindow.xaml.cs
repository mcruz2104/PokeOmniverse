using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PokeOmniverse.App.Services;
using PokeOmniverse.Core.Models;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Views;

/// <summary>
/// Ventana "Personalizar": tema base, colores (con selector arrastrable), tinte,
/// cabecera, escala, redondeo y fuente. Todo se ve en directo; "Cancelar" lo deshace.
/// </summary>
public partial class AppearanceWindow : Window
{
    private enum ColorTarget { Accent, Secondary, Success }

    private static readonly string[] WindowsFonts =
    {
        "Segoe UI", "Segoe UI Variable Display", "Bahnschrift", "Calibri", "Candara", "Corbel",
        "Trebuchet MS", "Verdana", "Tahoma", "Georgia", "Cascadia Code", "Consolas", "Comic Sans MS"
    };

    private readonly AppearanceSettings _snapshot;
    private AppearanceSettings _work;
    private ColorTarget _target = ColorTarget.Accent;
    private bool _loading;
    private bool _closingHandled;
    private readonly Dictionary<string, Border> _themeCards = new();
    private readonly Random _rng = new();

    public AppearanceWindow()
    {
        InitializeComponent();
        _snapshot = ThemeService.Instance.Current.Clone();
        _work = _snapshot.Clone();

        // Primero las fuentes pixel que lleva la app (cada una escrita con su propia letra) y
        // después las de Windows; los dos títulos no se pueden elegir.
        AddFontHeader("Loc_Ui_PixelFonts");
        foreach (var font in AppFonts.Bundled)
            AddFont(font.Name);
        AddFontHeader("Loc_Ui_WindowsFonts");
        foreach (var font in WindowsFonts)
            AddFont(font);

        BuildSwatches();
        Picker.ColorChanged += Picker_ColorChanged;
        LoadFromWork();

        ThemeService.Instance.ThemeChanged += UpdateFontInfo;
        Closed += (_, _) => ThemeService.Instance.ThemeChanged -= UpdateFontInfo;
        UpdateFontInfo();
    }

    private void AddFont(string font) =>
        CmbFont.Items.Add(new ComboBoxItem { Content = font, FontFamily = AppFonts.Create(font), Tag = font, Style = (Style)FindResource("ModernComboBoxItem") });

    private void AddFontHeader(string key)
    {
        var header = new ComboBoxItem { IsEnabled = false, Focusable = false, FontWeight = FontWeights.Bold, Style = (Style)FindResource("ModernComboBoxItem") };
        header.SetResourceReference(ContentControl.ContentProperty, key);
        header.SetResourceReference(ForegroundProperty, "BrushTextSecondary");
        CmbFont.Items.Add(header);
    }

    // ---------- Carga de controles ----------

    private void LoadFromWork()
    {
        _loading = true;
        BuildThemeCards();
        ChkSecondaryAuto.IsChecked = _work.SecondaryAuto;
        ChkSuccessSecondary.IsChecked = _work.SuccessUsesSecondary;
        SldTint.Value = Math.Round(_work.BackgroundTint * 100);
        SldGlow.Value = Math.Round(_work.HeaderGlow * 100);
        SldScale.Value = Math.Round(_work.UiScale * 100);
        SldRound.Value = Math.Round(_work.Roundness * 100);
        SldFontSize.Value = Math.Round(_work.FontScale * 100);
        CmbFont.SelectedItem = CmbFont.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is string tag && string.Equals(tag, _work.FontFamily, StringComparison.OrdinalIgnoreCase))
                               ?? CmbFont.Items.OfType<ComboBoxItem>().First(i => i.Tag is string);
        UpdateSliderLabels();
        LoadPickerForTarget();
        _loading = false;
    }

    private void LoadPickerForTarget()
    {
        string hex = _target switch
        {
            ColorTarget.Secondary => CurrentSecondaryHex(),
            ColorTarget.Success => CurrentSuccessHex(),
            _ => _work.AccentColor
        };
        Picker.SetInitialColor(ToColor(hex));

        TxtColorTargetHint.Text = _target switch
        {
            ColorTarget.Secondary => "Segundo tono del degradado de los botones principales y algunos detalles.",
            ColorTarget.Success => "Botones de confirmar (Guardar, Aplicar...) e indicadores de que todo va bien.",
            _ => "Botones principales, pestaña activa, casillas marcadas, bordes al pasar el ratón y la cabecera."
        };
        ChkSecondaryAuto.Visibility = _target == ColorTarget.Secondary ? Visibility.Visible : Visibility.Collapsed;
        ChkSuccessSecondary.Visibility = _target == ColorTarget.Success ? Visibility.Visible : Visibility.Collapsed;
        Picker.IsEnabled = !(_target == ColorTarget.Secondary && _work.SecondaryAuto)
                           && !(_target == ColorTarget.Success && _work.SuccessUsesSecondary);
        Picker.Opacity = Picker.IsEnabled ? 1 : 0.45;
        UpdateDots();
    }

    private string CurrentSecondaryHex() =>
        _work.SecondaryAuto
            ? ThemePaletteBuilder.DeriveSecondary(ThemeColor.Parse(_work.AccentColor)).ToHex()
            : _work.SecondaryColor;

    private void UpdateDots()
    {
        DotAccent.Fill = new SolidColorBrush(ToColor(_work.AccentColor));
        DotSecondary.Fill = new SolidColorBrush(ToColor(CurrentSecondaryHex()));
        DotSuccess.Fill = new SolidColorBrush(ToColor(CurrentSuccessHex()));
    }

    private void BuildThemeCards()
    {
        ThemeCardsPanel.Children.Clear();
        _themeCards.Clear();
        var accent = ToColor(_work.AccentColor);
        bool english = LocalizationService.Instance.CurrentLanguage == AppLanguage.English;

        foreach (var theme in ThemePresets.Bases)
        {
            var mini = new Grid { Width = 116, Height = 66 };
            mini.Children.Add(new Border { Background = new SolidColorBrush(ToColor(theme.BgMain)), CornerRadius = new CornerRadius(6) });
            var card = new Border
            {
                Background = new SolidColorBrush(ToColor(theme.Card)),
                BorderBrush = new SolidColorBrush(ToColor(theme.CardBorder)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(10, 10, 10, 10)
            };
            var lines = new StackPanel { Margin = new Thickness(7, 7, 7, 0) };
            lines.Children.Add(new Border { Height = 5, Width = 54, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(ToColor(theme.TextPrimary)) });
            lines.Children.Add(new Border { Height = 4, Width = 38, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(ToColor(theme.TextSecondary)) });
            lines.Children.Add(new Border { Height = 8, Width = 30, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(accent) });
            card.Child = lines;
            mini.Children.Add(card);

            var stack = new StackPanel();
            stack.Children.Add(mini);
            stack.Children.Add(new TextBlock
            {
                Text = english ? theme.NameEn : theme.NameEs,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            });

            bool selected = string.Equals(theme.Id, _work.BaseTheme, StringComparison.OrdinalIgnoreCase);
            var outer = new Border
            {
                Child = stack,
                Padding = new Thickness(6),
                Margin = new Thickness(0, 0, 10, 10),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand,
                Tag = theme.Id,
                ToolTip = theme.IsDark ? "Tema oscuro" : "Tema claro"
            };
            outer.SetResourceReference(Border.BorderBrushProperty, selected ? "BrushBrandPrimary" : "BrushCardBorder");
            outer.SetResourceReference(Border.BackgroundProperty, selected ? "BrushCardBgHover" : "BrushCardBg");
            outer.MouseLeftButtonUp += ThemeCard_Click;
            _themeCards[theme.Id] = outer;
            ThemeCardsPanel.Children.Add(outer);
        }
    }

    private void BuildSwatches()
    {
        bool english = LocalizationService.Instance.CurrentLanguage == AppLanguage.English;
        foreach (var preset in ThemePresets.Accents)
        {
            var swatch = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Margin = new Thickness(0, 0, 8, 8),
                Background = new SolidColorBrush(ToColor(preset.Hex)),
                BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand,
                ToolTip = $"{(english ? preset.NameEn : preset.NameEs)}  ({preset.Hex})",
                Tag = preset.Hex
            };
            swatch.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");
            swatch.MouseEnter += (_, _) => swatch.SetResourceReference(Border.BorderBrushProperty, "BrushTextPrimary");
            swatch.MouseLeave += (_, _) => swatch.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                if (!Picker.IsEnabled) return;
                Picker.SelectedColor = ToColor(preset.Hex);
                Picker_ColorChanged(Picker.SelectedColor);
            };
            SwatchPanel.Children.Add(swatch);
        }
    }

    // ---------- Eventos ----------

    private void ThemeCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: string id }) return;
        _work.BaseTheme = id;
        ApplyLive();
        _loading = true;
        BuildThemeCards();
        _loading = false;
    }

    private void ColorTarget_Checked(object sender, RoutedEventArgs e)
    {
        if (Picker == null) return;
        _target = RbEditSecondary.IsChecked == true ? ColorTarget.Secondary
                : RbEditSuccess.IsChecked == true ? ColorTarget.Success
                : ColorTarget.Accent;
        LoadPickerForTarget();
    }

    private string CurrentSuccessHex() => _work.SuccessUsesSecondary ? CurrentSecondaryHex() : _work.SuccessColor;

    private void ChkSuccessSecondary_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _work.SuccessUsesSecondary = ChkSuccessSecondary.IsChecked == true;
        LoadPickerForTarget();
        ApplyLive();
    }

    private void ChkSecondaryAuto_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool auto = ChkSecondaryAuto.IsChecked == true;
        if (!auto && _work.SecondaryAuto)
            _work.SecondaryColor = CurrentSecondaryHex(); // empieza desde el que se estaba viendo
        _work.SecondaryAuto = auto;
        LoadPickerForTarget();
        ApplyLive();
    }

    private void Picker_ColorChanged(Color color)
    {
        if (_loading) return;
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        switch (_target)
        {
            case ColorTarget.Accent:
                _work.AccentColor = hex;
                break;
            case ColorTarget.Secondary:
                if (_work.SecondaryAuto) return;
                _work.SecondaryColor = hex;
                break;
            case ColorTarget.Success:
                _work.SuccessColor = hex;
                break;
        }
        UpdateDots();
        ApplyLive();
        if (_target == ColorTarget.Accent) RefreshThemeCardAccents();
    }

    private void RefreshThemeCardAccents()
    {
        // Solo cambia la pastilla de color de las miniaturas, sin reconstruirlas
        var brush = new SolidColorBrush(ToColor(_work.AccentColor));
        foreach (var outer in _themeCards.Values)
        {
            if (outer.Child is StackPanel { Children: [Grid mini, ..] } &&
                mini.Children.Count > 1 && mini.Children[1] is Border { Child: StackPanel lines } && lines.Children.Count > 2 &&
                lines.Children[2] is Border pill)
            {
                pill.Background = brush;
            }
        }
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtRound == null || CmbFont == null || TxtFontInfo == null) return; // todavía construyendo la ventana
        UpdateSliderLabels();
        if (_loading) return;
        _work.BackgroundTint = SldTint.Value / 100;
        _work.HeaderGlow = SldGlow.Value / 100;
        _work.UiScale = SldScale.Value / 100;
        _work.Roundness = SldRound.Value / 100;
        _work.FontScale = SldFontSize.Value / 100;
        ApplyLive();
    }

    private void UpdateSliderLabels()
    {
        TxtTint.Text = $"{Math.Round(SldTint.Value)} %";
        TxtGlow.Text = $"{Math.Round(SldGlow.Value)} %";
        TxtScale.Text = $"{Math.Round(SldScale.Value)} %";
        TxtRound.Text = $"{Math.Round(SldRound.Value)} %";
        TxtFontSize.Text = $"{Math.Round(SldFontSize.Value)} %";
    }

    /// <summary>
    /// Debajo de "Tamaño de la letra": a cuántos píxeles queda el texto y, con las fuentes pixel,
    /// si se ve nítida o con qué valores de la barra se vería nítida.
    /// </summary>
    private void UpdateFontInfo()
    {
        var theme = ThemeService.Instance;
        bool english = LocalizationService.Instance.CurrentLanguage == AppLanguage.English;
        string px = theme.BodyPixels.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        string text = english ? $"Body text: {px} px" : $"Texto normal: {px} px";
        if (theme.BodyIsCrisp)
            text += " · " + LocalizationService.Instance.GetString("Loc_Ui_Sharp");
        else if (theme.CrispTextPercents.Count > 0)
        {
            var values = theme.CrispTextPercents.Select(p => $"{p} %").ToList();
            string list = values.Count == 1 ? values[0]
                : string.Join(", ", values.Take(values.Count - 1)) + (english ? " or " : " o ") + values[^1];
            text += english ? $" · sharp at {list}" : $" · nítida al {list}";
        }
        TxtFontInfo.Text = text;
    }

    private void CmbFont_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || CmbFont.SelectedItem is not ComboBoxItem { Tag: string font }) return;
        _work.FontFamily = font;
        ApplyLive();
    }

    private bool _applyPending;

    /// <summary>
    /// Aplica los cambios como mucho una vez por fotograma: al arrastrar el selector llegan
    /// decenas de eventos por segundo y aplicar cada uno se notaba como tirones.
    /// </summary>
    private void ApplyLive()
    {
        if (_applyPending) return;
        _applyPending = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
        {
            _applyPending = false;
            if (_closingHandled) return; // ya se guardó o se canceló
            ThemeService.Instance.Apply(_work);
        });
    }

    private void CopyCode_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_work.Clone().Normalize().ToShareCode());
            MessageBox.Show(this, "Código del tema copiado al portapapeles.\n\nPuedes guardarlo en un archivo de texto o pasárselo a otra persona: con «Pegar código» se aplica igual.",
                "Personalizar", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No se pudo copiar: {ex.Message}", "Personalizar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PasteCode_Click(object sender, RoutedEventArgs e)
    {
        string text = "";
        try { text = Clipboard.GetText(); } catch { }
        var parsed = AppearanceSettings.FromShareCode(text);
        if (parsed == null)
        {
            MessageBox.Show(this, "El portapapeles no contiene un código de tema válido.\n\nCópialo primero con «Copiar código del tema» (empieza por POTHEME:).",
                "Personalizar", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _work = parsed;
        ApplyLive();
        LoadFromWork();
    }

    private void Random_Click(object sender, RoutedEventArgs e)
    {
        double hue = _rng.NextDouble() * 360;
        _work.AccentColor = ThemeColor.FromHsv(hue, 0.55 + _rng.NextDouble() * 0.35, 0.8 + _rng.NextDouble() * 0.2).ToHex();
        if (!_work.SecondaryAuto)
            _work.SecondaryColor = ThemeColor.FromHsv(hue + 25 + _rng.NextDouble() * 50, 0.6 + _rng.NextDouble() * 0.3, 0.85).ToHex();
        ApplyLive();
        LoadFromWork();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _work = new AppearanceSettings();
        ApplyLive();
        LoadFromWork();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ThemeService.Instance.Save(_work);
        _closingHandled = true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_closingHandled) return;
        _closingHandled = true;
        ThemeService.Instance.Apply(_snapshot); // deshace la vista previa
    }

    private static Color ToColor(string hex)
    {
        var c = ThemeColor.TryParse(hex, out var parsed) ? parsed : ThemeColor.Parse(AppearanceSettings.DefaultAccent);
        return Color.FromRgb(c.R, c.G, c.B);
    }
}
