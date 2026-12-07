using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PokeOmniverse.Core.Services;

namespace PokeOmniverse.App.Controls;

/// <summary>
/// Selector de color arrastrable: cuadrado de saturación/brillo con barra de tono,
/// o rueda de tono/saturación con barra de brillo. También acepta código HEX.
/// </summary>
public partial class ColorPicker : UserControl
{
    private const int WheelSize = 256;
    private static WriteableBitmap? _wheelBitmap;

    private double _h, _s = 1, _v = 1;
    private Color _original = Colors.Red;

    /// <summary>Se lanza mientras el usuario cambia el color (también al arrastrar).</summary>
    public event Action<Color>? ColorChanged;

    public ColorPicker()
    {
        InitializeComponent();
        WheelImage.Source = GetWheelBitmap();
        Loaded += (_, _) => UpdateVisuals();
    }

    public Color SelectedColor
    {
        get => ThemeServiceColor(ThemeColor.FromHsv(_h, _s, _v));
        set => SetColor(value, raise: false);
    }

    /// <summary>Cambia el color mostrado y lo recuerda como "color inicial" de la comparación.</summary>
    public void SetInitialColor(Color color)
    {
        _original = color;
        PreviewOriginal.Background = new SolidColorBrush(color);
        SetColor(color, raise: false);
    }

    private void SetColor(Color color, bool raise)
    {
        var (h, s, v) = new ThemeColor(color.R, color.G, color.B).ToHsv();
        // Conserva el tono si el color es gris o negro (si no, el cursor saltaría al rojo)
        if (s > 0.001 && v > 0.001) _h = h;
        if (v > 0.001) _s = s;
        _v = v;
        UpdateVisuals();
        if (raise) RaiseChanged();
    }

    private static Color ThemeServiceColor(ThemeColor c) => Color.FromRgb(c.R, c.G, c.B);

    private void RaiseChanged()
    {
        ColorChanged?.Invoke(SelectedColor);
    }

    private bool IsWheel => RbWheel?.IsChecked == true;

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (SquareLayer == null) return;
        SquareLayer.Visibility = IsWheel ? Visibility.Collapsed : Visibility.Visible;
        WheelLayer.Visibility = IsWheel ? Visibility.Visible : Visibility.Collapsed;
        SideBar.Cursor = Cursors.SizeNS;
        UpdateVisuals();
    }

    // ---------- Dibujo ----------

    private void UpdateVisuals()
    {
        if (!IsInitialized || PickArea == null) return;
        double w = PickArea.Width, hgt = PickArea.Height;
        var color = SelectedColor;
        var pureHue = ThemeServiceColor(ThemeColor.FromHsv(_h, 1, 1));

        if (IsWheel)
        {
            WheelShade.Opacity = 1 - _v;
            double r = w / 2;
            double angle = _h * Math.PI / 180;
            SetThumb(r + Math.Cos(angle) * _s * r, r - Math.Sin(angle) * _s * r);

            var full = ThemeServiceColor(ThemeColor.FromHsv(_h, _s, 1));
            SideBarFill.Background = new LinearGradientBrush(full, Colors.Black, 90);
            Canvas.SetTop(SideThumb, (1 - _v) * SideBar.Height - SideThumb.Height / 2);
        }
        else
        {
            SquareHue.Background = new SolidColorBrush(pureHue);
            SetThumb(_s * w, (1 - _v) * hgt);

            var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            for (int i = 0; i <= 6; i++)
                rainbow.GradientStops.Add(new GradientStop(ThemeServiceColor(ThemeColor.FromHsv(360 - i * 60, 1, 1)), i / 6.0));
            SideBarFill.Background = rainbow;
            Canvas.SetTop(SideThumb, (1 - _h / 360) * SideBar.Height - SideThumb.Height / 2);
        }

        AreaThumb.Fill = new SolidColorBrush(color);
        PreviewNew.Background = new SolidColorBrush(color);
        if (PreviewOriginal.Background == null) PreviewOriginal.Background = new SolidColorBrush(_original);

        if (!TxtHex.IsKeyboardFocusWithin)
            TxtHex.Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        TxtRgb.Text = $"RGB {color.R}, {color.G}, {color.B}   ·   H {Math.Round(_h)}° S {Math.Round(_s * 100)}% V {Math.Round(_v * 100)}%";
    }

    private void SetThumb(double x, double y)
    {
        Canvas.SetLeft(AreaThumb, x - AreaThumb.Width / 2);
        Canvas.SetTop(AreaThumb, y - AreaThumb.Height / 2);
    }

    private static WriteableBitmap GetWheelBitmap()
    {
        if (_wheelBitmap != null) return _wheelBitmap;
        var bmp = new WriteableBitmap(WheelSize, WheelSize, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[WheelSize * WheelSize * 4];
        double c = (WheelSize - 1) / 2.0;
        for (int y = 0; y < WheelSize; y++)
        {
            for (int x = 0; x < WheelSize; x++)
            {
                double dx = x - c, dy = c - y;
                double dist = Math.Sqrt(dx * dx + dy * dy) / c;
                int i = (y * WheelSize + x) * 4;
                if (dist > 1.01) continue;
                double hue = Math.Atan2(dy, dx) * 180 / Math.PI;
                var col = ThemeColor.FromHsv(hue, Math.Min(1, dist), 1);
                double alpha = Math.Clamp((1.01 - dist) / 0.02, 0, 1); // borde suavizado
                pixels[i] = col.B;
                pixels[i + 1] = col.G;
                pixels[i + 2] = col.R;
                pixels[i + 3] = (byte)(alpha * 255);
            }
        }
        bmp.WritePixels(new Int32Rect(0, 0, WheelSize, WheelSize), pixels, WheelSize * 4, 0);
        bmp.Freeze();
        _wheelBitmap = bmp;
        return bmp;
    }

    // ---------- Ratón ----------

    private void PickArea_MouseDown(object sender, MouseButtonEventArgs e)
    {
        PickArea.CaptureMouse();
        PickFromArea(e.GetPosition(PickArea));
        e.Handled = true;
    }

    private void PickArea_MouseMove(object sender, MouseEventArgs e)
    {
        if (PickArea.IsMouseCaptured) PickFromArea(e.GetPosition(PickArea));
    }

    private void SideBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        SideBar.CaptureMouse();
        PickFromSide(e.GetPosition(SideBar));
        e.Handled = true;
    }

    private void SideBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (SideBar.IsMouseCaptured) PickFromSide(e.GetPosition(SideBar));
    }

    private void Area_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement el) el.ReleaseMouseCapture();
    }

    private void PickFromArea(Point p)
    {
        double w = PickArea.Width, h = PickArea.Height;
        if (IsWheel)
        {
            double r = w / 2;
            double dx = p.X - r, dy = r - p.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy) / r;
            _s = Math.Min(1, dist);
            if (dist > 0.0001)
            {
                _h = Math.Atan2(dy, dx) * 180 / Math.PI;
                if (_h < 0) _h += 360;
            }
        }
        else
        {
            _s = Math.Clamp(p.X / w, 0, 1);
            _v = 1 - Math.Clamp(p.Y / h, 0, 1);
        }
        UpdateVisuals();
        RaiseChanged();
    }

    private void PickFromSide(Point p)
    {
        double t = Math.Clamp(p.Y / SideBar.Height, 0, 1);
        if (IsWheel) _v = 1 - t;
        else _h = Math.Min(359.999, (1 - t) * 360);
        UpdateVisuals();
        RaiseChanged();
    }

    // ---------- HEX ----------

    private void TxtHex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyHexText();
    }

    private void TxtHex_LostFocus(object sender, RoutedEventArgs e) => ApplyHexText();

    private void ApplyHexText()
    {
        if (ThemeColor.TryParse(TxtHex.Text, out var c))
        {
            SetColor(Color.FromRgb(c.R, c.G, c.B), raise: true);
            TxtHex.Text = c.ToHex();
        }
        else
        {
            var col = SelectedColor;
            TxtHex.Text = $"#{col.R:X2}{col.G:X2}{col.B:X2}";
        }
    }

    private void PreviewOriginal_Click(object sender, MouseButtonEventArgs e) => SetColor(_original, raise: true);
}
