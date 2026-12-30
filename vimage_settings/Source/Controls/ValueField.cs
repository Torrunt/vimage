using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace vimage_settings
{
    /// <summary>A labelled text input that can be left blank for optional values.</summary>
    public sealed class ValueField : StackPanel
    {
        public event Action? Changed;

        private readonly Func<string> GetText;
        private readonly Func<string, bool> TrySetText;
        private readonly Control Input;
        private readonly Border Outline;
        private readonly TextBlock? Placeholder;
        private bool Updating = false;

        /// <param name="getText">Gets the current value as text.</param>
        /// <param name="trySetText">Applies the text to the value (returns false if it isn't valid).</param>
        /// <param name="presets">Values to pick from in a dropdown (other values can still be typed in).</param>
        /// <param name="showLabel">Whether to show the label above the input.</param>
        /// <param name="suffix">Shown inside the input, after the text (for units).</param>
        /// <param name="placeholder">Shown inside the input while it's unset.</param>
        public ValueField(
            string label,
            double inputWidth,
            Func<string> getText,
            Func<string, bool> trySetText,
            IEnumerable<string>? presets = null,
            bool showLabel = true,
            string? suffix = null,
            string? placeholder = null
        )
        {
            GetText = getText;
            TrySetText = trySetText;
            Margin = new Thickness(0, 0, 8, 8);

            if (showLabel)
            {
                var labelText = new TextBlock { Text = label, Margin = new Thickness(2, 0, 0, 2) };
                labelText.SetResourceReference(StyleProperty, "SecondaryText");
                _ = Children.Add(labelText);
            }

            Input = presets is null
                ? new TextBox()
                : new ComboBox { IsEditable = true, ItemsSource = presets };
            Input.VerticalContentAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(Input, label);

            FrameworkElement content = suffix is null ? Input : AddSuffix(Input, suffix);
            content.Width = inputWidth;
            if (placeholder is not null)
            {
                Placeholder = new TextBlock
                {
                    Text = placeholder,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(13, 0, 0, 1),
                    IsHitTestVisible = false,
                };
                Placeholder.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    "TextFillColorTertiaryBrush"
                );
                System.Windows.Automation.AutomationProperties.SetHelpText(Input, placeholder);
                content = new Grid { Children = { content, Placeholder } };
            }

            Outline = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = content,
            };
            _ = Children.Add(Outline);

            Input.AddHandler(
                TextBoxBase.TextChangedEvent,
                new TextChangedEventHandler((s, e) => Apply())
            );
            UpdateText();
            Input.LostKeyboardFocus += (s, e) =>
            {
                if (!Input.IsKeyboardFocusWithin)
                    UpdateText();
            };
        }

        private static Border AddSuffix(Control input, string suffix)
        {
            input.SetResourceReference(StyleProperty, "BareTextBox");
            var text = new TextBlock
            {
                Text = suffix,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 1),
                IsHitTestVisible = false,
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            DockPanel.SetDock(text, Dock.Right);
            var frame = new Border
            {
                Child = new DockPanel { Children = { text, input } },
                SnapsToDevicePixels = true,
            };
            frame.SetResourceReference(StyleProperty, "InputFrame");
            return frame;
        }

        public void SetText(string text) => Text = text;

        private string Text
        {
            get => Input is ComboBox combo ? combo.Text : ((TextBox)Input).Text;
            set
            {
                if (Input is ComboBox combo)
                    combo.Text = value;
                else
                    ((TextBox)Input).Text = value;
            }
        }

        private void Apply()
        {
            Placeholder?.Visibility = Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            if (Updating || Text.Trim() == GetText())
            {
                SetValid(true);
                return;
            }
            var valid = TrySetText(Text.Trim());
            SetValid(valid);
            if (valid)
                Changed?.Invoke();
        }

        public void UpdateText()
        {
            Updating = true;
            Text = GetText();
            Updating = false;
            SetValid(true);
        }

        private void SetValid(bool valid)
        {
            if (valid)
            {
                Outline.BorderBrush = System.Windows.Media.Brushes.Transparent;
            }
            else
            {
                Outline.SetResourceReference(
                    Border.BorderBrushProperty,
                    "SystemFillColorCriticalBrush"
                );
            }
        }

        public static string Format(float? value) =>
            value?.ToString("0.####", CultureInfo.InvariantCulture) ?? "";

        public static bool TryParse(string text, float min, float max, out float? value)
        {
            value = null;
            if (text.Length == 0)
                return true;
            if (
                !float.TryParse(
                    text,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var number
                ) || !(number >= min && number <= max)
            )
                return false;
            value = number;
            return true;
        }

        public static bool TryParse(string text, int min, int max, out int? value)
        {
            value = null;
            if (text.Length == 0)
                return true;
            if (
                !int.TryParse(
                    text,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var number
                )
                || number < min
                || number > max
            )
                return false;
            value = number;
            return true;
        }
    }
}
