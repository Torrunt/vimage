using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>Colour picker with hex code input.</summary>
    public sealed partial class ColorPickerButton : UserControl
    {
        public static readonly DependencyProperty ColourProperty = DependencyProperty.Register(
            nameof(Colour),
            typeof(string),
            typeof(ColorPickerButton),
            new FrameworkPropertyMetadata(
                "#FF000000",
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                (d, _) => ((ColorPickerButton)d).OnColourChanged()
            )
        );

        public string Colour
        {
            get => (string)GetValue(ColourProperty);
            set => SetValue(ColourProperty, value);
        }

        private double Hue;
        private double Saturation;
        private double Brightness;
        private byte Alpha = 255;

        private bool UpdatingColour;

        public ColorPickerButton()
        {
            InitializeComponent();
            Flyout.CustomPopupPlacementCallback = PlaceFlyout;
            OnColourChanged();
        }

        private static CustomPopupPlacement[] PlaceFlyout(
            Size popupSize,
            Size targetSize,
            Point offset
        )
        {
            const double shadow = 10;
            var x = targetSize.Width - popupSize.Width + shadow;
            return
            [
                new(new Point(x, targetSize.Height + 4), PopupPrimaryAxis.Vertical),
                new(new Point(x, -popupSize.Height + shadow - 4), PopupPrimaryAxis.Vertical),
            ];
        }

        private Color CurrentColor => FromHsv(Hue, Saturation, Brightness, Alpha);

        private void OnColourChanged()
        {
            if (UpdatingColour)
                return;

            var color = Parse(Colour) ?? Colors.Black;
            ToHsv(color, out var h, out var s, out var v);
            if (s > 0 && v > 0)
                Hue = h;
            if (v > 0)
                Saturation = s;
            Brightness = v;
            Alpha = color.A;
            UpdateVisuals();
        }

        private void ApplyColour()
        {
            UpdatingColour = true;
            Colour = CurrentColor.ToString(CultureInfo.InvariantCulture);
            UpdatingColour = false;
            UpdateVisuals();
        }

        private void UpdateVisuals()
        {
            var color = CurrentColor;
            var hex = color.ToString(CultureInfo.InvariantCulture);
            var opaque = Color.FromRgb(color.R, color.G, color.B);

            SwatchColour.Background = new SolidColorBrush(color);
            HexLabel.Text = hex;
            if (!HexInput.IsKeyboardFocusWithin)
                HexInput.Text = hex;
            AlphaLabel.Text = Translations.Format("ColorPicker.Opacity", Math.Round(Alpha / 2.55));

            SvHue.Background = new SolidColorBrush(FromHsv(Hue, 1, 1, 255));
            AlphaStart.Color = Color.FromArgb(0, opaque.R, opaque.G, opaque.B);
            AlphaEnd.Color = opaque;

            PositionThumbs();
        }

        private void PositionThumbs()
        {
            PlaceThumb(SvThumb, SvArea, Saturation, 1 - Brightness);
            PlaceThumb(HueThumb, HueBar, Hue / 360, 0.5);
            PlaceThumb(AlphaThumb, AlphaBar, Alpha / 255.0, 0.5);
        }

        private static void PlaceThumb(
            FrameworkElement thumb,
            FrameworkElement area,
            double x,
            double y
        )
        {
            Canvas.SetLeft(thumb, (x * area.ActualWidth) - (thumb.Width / 2));
            Canvas.SetTop(thumb, (y * area.ActualHeight) - (thumb.Height / 2));
        }

        private void SwatchButton_Click(object sender, RoutedEventArgs e)
        {
            Flyout.IsOpen = true;
        }

        private void Flyout_Opened(object? sender, EventArgs e)
        {
            SwatchButton.IsHitTestVisible = false;
            HexInput.Text = CurrentColor.ToString(CultureInfo.InvariantCulture);
            PositionThumbs();
        }

        private void Flyout_Closed(object? sender, EventArgs e)
        {
            SwatchButton.IsHitTestVisible = true;
            CommitHex();
        }

        private void Area_SizeChanged(object sender, SizeChangedEventArgs e) => PositionThumbs();

        private void Area_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement area)
                return;
            _ = area.CaptureMouse();
            PickAt(area, e.GetPosition(area));
            e.Handled = true;
        }

        private void Area_MouseMove(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement area && area.IsMouseCaptured)
                PickAt(area, e.GetPosition(area));
        }

        private void Area_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement area)
                area.ReleaseMouseCapture();
        }

        private void PickAt(FrameworkElement area, Point p)
        {
            var x = area.ActualWidth > 0 ? Math.Clamp(p.X / area.ActualWidth, 0, 1) : 0;
            var y = area.ActualHeight > 0 ? Math.Clamp(p.Y / area.ActualHeight, 0, 1) : 0;

            if (area == SvArea)
            {
                Saturation = x;
                Brightness = 1 - y;
            }
            else if (area == HueBar)
                Hue = x * 360;
            else if (area == AlphaBar)
                Alpha = (byte)Math.Round(x * 255);

            ApplyColour();
        }

        private void HexInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;
            CommitHex();
            HexInput.SelectAll();
            e.Handled = true;
        }

        private void HexInput_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitHex();
        }

        private void CommitHex()
        {
            var color = Parse(HexInput.Text);
            if (color is not null && color.Value != CurrentColor)
            {
                Colour = color.Value.ToString(CultureInfo.InvariantCulture);
                OnColourChanged();
            }
            HexInput.Text = CurrentColor.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Parses #AARRGGBB, #RRGGBB (with or without the #).</summary>
        private static Color? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            var hex = text.Trim().TrimStart('#');
            if (
                (hex.Length != 6 && hex.Length != 8)
                || !uint.TryParse(
                    hex,
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out var v
                )
            )
                return null;
            if (hex.Length == 6)
                v |= 0xFF000000;
            return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        }

        private static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0,
                g = c.G / 255.0,
                b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            h = 0;
            if (delta > 0)
            {
                if (max == r)
                    h = 60 * (((g - b) / delta) % 6);
                else if (max == g)
                    h = 60 * (((b - r) / delta) + 2);
                else
                    h = 60 * (((r - g) / delta) + 4);
            }
            if (h < 0)
                h += 360;
            s = max == 0 ? 0 : delta / max;
            v = max;
        }

        private static Color FromHsv(double h, double s, double v, byte a)
        {
            h = ((h % 360) + 360) % 360;
            double c = v * s;
            double x = c * (1 - Math.Abs((h / 60 % 2) - 1));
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
            return Color.FromArgb(
                a,
                (byte)Math.Round((r + m) * 255),
                (byte)Math.Round((g + m) * 255),
                (byte)Math.Round((b + m) * 255)
            );
        }
    }
}
