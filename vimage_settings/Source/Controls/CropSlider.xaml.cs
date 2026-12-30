using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace vimage_settings
{
    /// <summary>A multi-thumb slider for Crop X or Y (0-100%).</summary>
    public sealed partial class CropSlider : UserControl
    {
        public event Action? Changed;

        public float Start => (float)StartSlider.Value;
        public float End => (float)EndSlider.Value;

        private const double ThumbRadius = 10;
        private bool Updating = false;

        public CropSlider(string startName, string endName)
        {
            InitializeComponent();
            AutomationProperties.SetName(StartSlider, startName);
            AutomationProperties.SetName(EndSlider, endName);
        }

        /// <summary>Moves the thumbs (without calling Changed).</summary>
        public void Set(float start, float end)
        {
            Updating = true;
            StartSlider.Value = start;
            EndSlider.Value = Math.Min(end, 100 - StartSlider.Value);
            Updating = false;
            UpdateLine();
        }

        private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (Updating)
                return;
            var slider = (Slider)sender;
            var max = 100 - (slider == StartSlider ? EndSlider : StartSlider).Value;
            if (slider.Value > max)
            {
                slider.Value = max;
                return;
            }
            UpdateLine();
            Changed?.Invoke();
        }

        private double StartCenter => GetCenter(StartSlider);
        private double EndCenter => Root.ActualWidth - GetCenter(EndSlider);

        private static double GetCenter(Slider slider) =>
            ThumbRadius + (slider.Value / 100 * (slider.ActualWidth - (ThumbRadius * 2)));

        private void UpdateLine()
        {
            VisibleLine.Margin = new Thickness(StartCenter, 0, 0, 0);
            VisibleLine.Width =
                StartSlider.Value + EndSlider.Value < 100
                    ? Math.Max(0, EndCenter - StartCenter)
                    : 0;
        }

        private void Root_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateLine();

        private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var x = e.GetPosition(Root).X;
            if (Math.Abs(x - StartCenter) <= Math.Abs(x - EndCenter))
                StartSlider.Value +=
                    x > StartCenter ? StartSlider.LargeChange : -StartSlider.LargeChange;
            else
                EndSlider.Value += x < EndCenter ? EndSlider.LargeChange : -EndSlider.LargeChange;
        }
    }
}
