using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace vimage_settings
{
    /// <summary>Integer input with spin buttons, arrow keys and mouse wheel support.</summary>
    public sealed partial class NumberBox : UserControl
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            nameof(Value),
            typeof(int?),
            typeof(NumberBox),
            new FrameworkPropertyMetadata(
                0,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                (d, _) => ((NumberBox)d).UpdateText(),
                (d, v) => ((NumberBox)d).Clamp((int?)v)
            )
        );

        public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
            nameof(Minimum),
            typeof(int),
            typeof(NumberBox),
            new PropertyMetadata(int.MinValue, OnRangeChanged)
        );

        public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
            nameof(Maximum),
            typeof(int),
            typeof(NumberBox),
            new PropertyMetadata(int.MaxValue, OnRangeChanged)
        );

        public static readonly DependencyProperty IncrementProperty = DependencyProperty.Register(
            nameof(Increment),
            typeof(int),
            typeof(NumberBox),
            new PropertyMetadata(1)
        );

        public static readonly DependencyProperty SuffixProperty = DependencyProperty.Register(
            nameof(Suffix),
            typeof(string),
            typeof(NumberBox),
            new PropertyMetadata("", (d, e) => ((NumberBox)d).SuffixText.Text = (string)e.NewValue)
        );

        public bool Optional { get; set; } = false;
        public int? DefaultValue
        {
            get;
            set
            {
                field = value;
                Placeholder.Text = value?.ToString(CultureInfo.CurrentCulture) ?? "";
            }
        }

        public int? Value
        {
            get => (int?)GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        public int Minimum
        {
            get => (int)GetValue(MinimumProperty);
            set => SetValue(MinimumProperty, value);
        }

        public int Maximum
        {
            get => (int)GetValue(MaximumProperty);
            set => SetValue(MaximumProperty, value);
        }

        /// <summary>Amount to step by with the arrow keys, spin buttons and mouse wheel.</summary>
        public int Increment
        {
            get => (int)GetValue(IncrementProperty);
            set => SetValue(IncrementProperty, value);
        }

        public string Suffix
        {
            get => (string)GetValue(SuffixProperty);
            set => SetValue(SuffixProperty, value);
        }

        public NumberBox()
        {
            InitializeComponent();
            UpdateText();
        }

        private static void OnRangeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            d.CoerceValue(ValueProperty);
        }

        private int? Clamp(int? value) =>
            value is int v ? Math.Max(Minimum, Math.Min(Maximum, v)) : null;

        private void UpdateText()
        {
            Input.Text = Value?.ToString(CultureInfo.CurrentCulture) ?? "";
        }

        private void Commit()
        {
            var text = Input.Text.Trim();
            if (Suffix.Length > 0 && text.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
                text = text[..^Suffix.Length].Trim();

            if (text.Length == 0 && Optional)
                Value = null;
            else if (
                long.TryParse(
                    text,
                    NumberStyles.Integer,
                    CultureInfo.CurrentCulture,
                    out var parsed
                )
            )
                Value = (int)Math.Clamp(parsed, Minimum, Maximum);
            UpdateText();
        }

        private void Step(int amount)
        {
            Commit();
            Value = (int)Math.Clamp((long)(Value ?? DefaultValue ?? 0) + amount, Minimum, Maximum);
            UpdateText();
            Input.CaretIndex = Input.Text.Length;
        }

        private void Input_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    Commit();
                    Input.SelectAll();
                    break;
                case Key.Up:
                    Step(Increment);
                    break;
                case Key.Down:
                    Step(-Increment);
                    break;
                case Key.PageUp:
                    Step(Increment * 10);
                    break;
                case Key.PageDown:
                    Step(-Increment * 10);
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }

        private void Input_TextChanged(object sender, TextChangedEventArgs e) =>
            Placeholder.Visibility =
                Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        private void Input_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            Commit();
        }

        private void Input_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!Input.IsKeyboardFocusWithin)
                return;
            Step(e.Delta > 0 ? Increment : -Increment);
            e.Handled = true;
        }

        private void Up_Click(object sender, RoutedEventArgs e) => Step(Increment);

        private void Down_Click(object sender, RoutedEventArgs e) => Step(-Increment);
    }
}
