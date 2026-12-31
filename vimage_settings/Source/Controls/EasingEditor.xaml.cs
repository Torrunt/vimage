using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using vimage.Common;
using Action = System.Action;

namespace vimage_settings
{
    /// <summary>Editor for a cubic Bézier easing curve (a graph with handles, and inputs for the numbers).</summary>
    public sealed partial class EasingEditor : UserControl
    {
        public event Action? Changed;

        public BezierCurve Curve { get; private set; }

        private const float MinY = -1;
        private const float MaxY = 2;
        private const float MaxTypedY = 100;
        private const float KeyStep = 0.02f;

        private readonly ValueField CurveField;

        /// <summary>The slider and input for each number.</summary>
        private readonly List<(
            Slider Slider,
            ValueField Field,
            Func<BezierCurve, float> Get
        )> Numbers = [];
        private bool Updating = false;

        private Vector GrabOffset;

        /// <param name="brush">Colour of the curve.</param>
        public EasingEditor(BezierCurve curve, Brush brush)
        {
            InitializeComponent();
            CurveLine.Stroke = Handle1.Foreground = Handle2.Foreground = brush;
            Guides.Data = new GeometryGroup
            {
                Children =
                {
                    new LineGeometry(ToGraph(0, 0), ToGraph(1, 0)),
                    new LineGeometry(ToGraph(0, 1), ToGraph(1, 1)),
                },
            };
            StraightLine.Data = new LineGeometry(ToGraph(0, 0), ToGraph(1, 1));

            CurveField = new ValueField(
                "cubic-bezier",
                240,
                () => $"{Curve}",
                text =>
                {
                    if (
                        Easing.Parse(text) is not { } parsed
                        || !IsValidX(parsed.X1)
                        || !IsValidX(parsed.X2)
                        || MathF.Abs(parsed.Y1) > MaxTypedY
                        || MathF.Abs(parsed.Y2) > MaxTypedY
                    )
                        return false;
                    Change(parsed, CurveField);
                    return true;
                },
                showLabel: false
            );
            Fields.Children.Add(CurveField);
            AddNumber("X1", 0, 1, c => c.X1, (c, v) => c with { X1 = v });
            AddNumber("Y1", MinY, MaxY, c => c.Y1, (c, v) => c with { Y1 = v });
            AddNumber("X2", 0, 1, c => c.X2, (c, v) => c with { X2 = v });
            AddNumber("Y2", MinY, MaxY, c => c.Y2, (c, v) => c with { Y2 = v });
            Set(curve);
        }

        private static bool IsValidX(float x) => x is >= 0 and <= 1;

        private void AddNumber(
            string name,
            float min,
            float max,
            Func<BezierCurve, float> get,
            Func<BezierCurve, float, BezierCurve> with
        )
        {
            var isX = min == 0;
            ValueField? field = null;
            field = new ValueField(
                name,
                76,
                () => ValueField.Format(get(Curve)),
                text =>
                {
                    if (
                        !ValueField.TryParse(
                            text,
                            isX ? 0 : -MaxTypedY,
                            isX ? 1 : MaxTypedY,
                            out float? number
                        ) || number is not { } value
                    )
                        return false;
                    Change(with(Curve, value), field);
                    return true;
                },
                showLabel: false
            )
            {
                Margin = default,
                VerticalAlignment = VerticalAlignment.Center,
            };

            var slider = new Slider
            {
                Minimum = min,
                Maximum = max,
                IsSnapToTickEnabled = true,
                TickFrequency = 0.01,
                SmallChange = 0.01,
                LargeChange = 0.1,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0),
            };
            AutomationProperties.SetName(slider, name);
            slider.ValueChanged += (s, e) =>
            {
                if (!Updating)
                    Change(with(Curve, Round(slider.Value)));
            };

            var label = new TextBlock
            {
                Text = name,
                Width = 20,
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(field, Dock.Right);
            Fields.Children.Add(
                new DockPanel { MinHeight = 36, Children = { label, field, slider } }
            );
            Numbers.Add((slider, field, get));
        }

        public void Set(BezierCurve curve) => Set(curve, null);

        private void Set(BezierCurve curve, ValueField? typedIn)
        {
            Curve = curve;

            Updating = true;
            if (CurveField != typedIn)
                CurveField.UpdateText();
            foreach (var (slider, field, get) in Numbers)
            {
                slider.Value = get(curve);
                if (field != typedIn)
                    field.UpdateText();
            }
            Updating = false;
            UpdateGraph();
        }

        private void Change(BezierCurve curve, ValueField? typedIn = null)
        {
            Set(curve, typedIn);
            Changed?.Invoke();
        }

        private Point ToGraph(double x, double y) =>
            new(x * Graph.Width, (MaxY - y) / (MaxY - MinY) * Graph.Height);

        private void UpdateGraph()
        {
            var start = ToGraph(0, 0);
            var end = ToGraph(1, 1);
            CurveLine.Data = new PathGeometry([
                new PathFigure(
                    start,
                    [
                        new BezierSegment(
                            ToGraph(Curve.X1, Curve.Y1),
                            ToGraph(Curve.X2, Curve.Y2),
                            end,
                            isStroked: true
                        ),
                    ],
                    closed: false
                ),
            ]);

            var handle1 = ToGraph(Curve.X1, Math.Clamp(Curve.Y1, MinY, MaxY));
            var handle2 = ToGraph(Curve.X2, Math.Clamp(Curve.Y2, MinY, MaxY));
            MoveTo(Handle1, handle1);
            MoveTo(Handle2, handle2);
            Arms.Data = new GeometryGroup
            {
                Children = { new LineGeometry(start, handle1), new LineGeometry(end, handle2) },
            };
        }

        private static void MoveTo(UIElement element, Point position)
        {
            Canvas.SetLeft(element, position.X);
            Canvas.SetTop(element, position.Y);
        }

        private static float Round(double value) => (float)Math.Round(value, 2);

        private void ChangeHandle(object handle, float x, float y) =>
            Change(
                handle == Handle1 ? Curve with { X1 = x, Y1 = y } : Curve with { X2 = x, Y2 = y }
            );

        private void Handle_DragStarted(object sender, DragStartedEventArgs e)
        {
            var handle = (Thumb)sender;
            handle.Focus();
            GrabOffset =
                Mouse.GetPosition(Graph) - new Point(Canvas.GetLeft(handle), Canvas.GetTop(handle));
        }

        private void Handle_DragDelta(object sender, DragDeltaEventArgs e)
        {
            var position = Mouse.GetPosition(Graph) - GrabOffset;
            var x = position.X / Graph.Width;
            var y = MaxY - (position.Y / Graph.Height * (MaxY - MinY));
            ChangeHandle(sender, Round(Math.Clamp(x, 0, 1)), Round(Math.Clamp(y, MinY, MaxY)));
        }

        private void Handle_KeyDown(object sender, KeyEventArgs e)
        {
            var (x, y) = sender == Handle1 ? (Curve.X1, Curve.Y1) : (Curve.X2, Curve.Y2);
            switch (e.Key)
            {
                case Key.Left:
                    x = Math.Max(0, Round(x - KeyStep));
                    break;
                case Key.Right:
                    x = Math.Min(1, Round(x + KeyStep));
                    break;
                case Key.Up:
                    y = Math.Clamp(Round(y + KeyStep), MinY, MaxY);
                    break;
                case Key.Down:
                    y = Math.Clamp(Round(y - KeyStep), MinY, MaxY);
                    break;
                default:
                    return;
            }
            e.Handled = true;
            ChangeHandle(sender, x, y);
        }
    }
}
