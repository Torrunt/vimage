using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using vimage.Common;
using Action = System.Action;

namespace vimage_settings
{
    /// <summary>Shows the steps of an animation, for selecting and moving them.</summary>
    public sealed partial class StepTimeline : UserControl
    {
        /// <summary>Called when a step or layer (incoming/outgoing) is selected.</summary>
        public event Action? SelectionChanged;
        public event Action? StepMoved;
        public event Action<float>? StepAdded;
        public event Action? StepDeleted;

        /// <summary>Called with the new delay and duration when a handle is dragged.</summary>
        public event Action<int, int>? RangeChanged;
        public event Action? RangeDragEnded;

        public string Label { get; set; } = "";

        public bool IsActive
        {
            get;
            set
            {
                field = value;
                UpdateMarkers();
            }
        } = true;

        public KeyframeConfig Selected { get; private set; } = new();
        private IReadOnlyList<KeyframeConfig> Steps = [];
        private bool Enabled = false;

        private (int Delay, int Duration, float Total)? Range;
        private (int Delay, int Duration, float Total) DraggedRange;
        private const int RangeStep = 10;

        private const double PlayheadHeight = 14;

        private bool IsStep(KeyframeConfig step) => Steps.Contains(step);

        private bool Updating;
        private double GrabOffset;
        private Point GrabPosition;
        private bool Dragging;
        private bool DraggedOff;
        private const double DragOffDistance = 30;

        public StepTimeline()
        {
            InitializeComponent();
            JoinPlayhead(false, false);
            SetupDragHandle(StartHandle);
            SetupDragHandle(EndHandle);
        }

        /// <param name="steps">Null if there's no animation.</param>
        /// <param name="selected">Step to select (the first one if null).</param>
        public void Show(IReadOnlyList<KeyframeConfig>? steps, KeyframeConfig? selected = null)
        {
            var hadFocus = Markers.IsKeyboardFocusWithin;
            Enabled = steps is not null;
            Bar.Visibility = Playhead.Visibility = Enabled
                ? Visibility.Visible
                : Visibility.Collapsed;
            Steps = steps ??= [];
            KeyframeConfig start = new() { At = 0 };
            KeyframeConfig end = new() { At = 100 };
            Selected = selected ?? (steps.Count > 0 ? steps[0] : start);

            Markers.Children.Clear();
            foreach (var step in new[] { start, end }.Concat(steps))
                AddMarker(step);
            UpdateMarkers();
            if (hadFocus)
                _ = Markers.Children.OfType<RadioButton>().First(m => m.Tag == Selected).Focus();
        }

        /// <summary>Sets where the bar starts and ends.</summary>
        public void SetRange(int delay, int duration, float total)
        {
            Range = (delay, duration, total);
            UpdateMarkers();
        }

        private double BarLeft =>
            Range is { } range ? range.Delay / range.Total * Track.ActualWidth : 0;
        private double BarWidth =>
            Range is { } range
                ? range.Duration / range.Total * Track.ActualWidth
                : Track.ActualWidth;

        /// <summary>Joins the playhead up with the one on the timeline above/below.</summary>
        public void JoinPlayhead(bool above, bool below)
        {
            var center = Canvas.GetTop(Line) + (Line.Height / 2);
            var top = above ? 0 : center - PlayheadHeight;
            var bottom = below ? Height : center + PlayheadHeight;
            foreach (var playhead in new[] { Playhead, PreviousPlayhead })
            {
                Canvas.SetTop(playhead, top);
                playhead.Height = bottom - top;
            }
        }

        /// <summary>Moves the playhead (0-1).</summary>
        /// <param name="previous">Where the previous image is up to (null to hide its playhead).</param>
        public void SetProgress(float progress, float? previous = null)
        {
            Canvas.SetLeft(Playhead, (progress * Track.ActualWidth) - (Playhead.Width / 2));
            PreviousPlayhead.Visibility = previous is null
                ? Visibility.Collapsed
                : Visibility.Visible;
            if (previous is float p)
                Canvas.SetLeft(
                    PreviousPlayhead,
                    (p * Track.ActualWidth) - (PreviousPlayhead.Width / 2)
                );
        }

        private void AddMarker(KeyframeConfig step)
        {
            var marker = new RadioButton
            {
                Tag = step,
                Style = (Style)FindResource(IsStep(step) ? "StepMarker" : "EndMarker"),
            };
            marker.Checked += (s, e) =>
            {
                if (Updating)
                    return;
                Selected = step;
                IsActive = true;
                SelectionChanged?.Invoke();
            };
            if (IsStep(step))
            {
                marker.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    Dragging = false;
                    GrabPosition = e.GetPosition(Bar);
                    GrabOffset = GrabPosition.X - (step.At / 100 * BarWidth);
                };
                marker.PreviewMouseMove += (s, e) =>
                {
                    if (!marker.IsMouseCaptured)
                        return;
                    var x = e.GetPosition(Bar).X;
                    var y = e.GetPosition(Bar).Y - GrabPosition.Y;
                    DraggedOff = Math.Abs(y) >= DragOffDistance;
                    marker.RenderTransform = new TranslateTransform(0, DraggedOff ? y : 0);
                    marker.Opacity = DraggedOff ? 0.4 : 1;
                    if (DraggedOff)
                        return;
                    Dragging |=
                        Math.Abs(x - GrabPosition.X)
                        >= SystemParameters.MinimumHorizontalDragDistance;
                    if (Dragging)
                        MoveSelected(ToPercent(x - GrabOffset));
                };
                marker.PreviewMouseLeftButtonUp += (s, e) =>
                {
                    if (!DraggedOff)
                        return;
                    e.Handled = true;
                    marker.ReleaseMouseCapture();
                    StepDeleted?.Invoke();
                };
                marker.LostMouseCapture += (s, e) =>
                {
                    DraggedOff = false;
                    marker.RenderTransform = Transform.Identity;
                    marker.Opacity = 1;
                };
            }
            _ = Markers.Children.Add(marker);
        }

        private void UpdateMarkers()
        {
            Updating = true;
            var width = BarWidth;
            Canvas.SetLeft(Bar, BarLeft);
            Line.Width = width;
            Canvas.SetLeft(StartHandle, -14 - StartHandle.Width);
            Canvas.SetLeft(EndHandle, width + 14);
            StartHandle.Visibility = EndHandle.Visibility = Range is null
                ? Visibility.Collapsed
                : Visibility.Visible;
            foreach (RadioButton marker in Markers.Children)
            {
                var step = (KeyframeConfig)marker.Tag;
                Canvas.SetLeft(marker, (step.At / 100 * width) - (marker.Width / 2));
                marker.IsTabStop = step == Selected;
                marker.IsChecked = step == Selected && IsActive;
                marker.Visibility =
                    IsStep(step) || !Steps.Any(s => s.At == step.At)
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                Panel.SetZIndex(marker, step == Selected ? 1 : 0);
                AutomationProperties.SetName(marker, $"{Label}: {GetName(step)}");
            }
            Updating = false;

            PositionText.Visibility = IsActive ? Visibility.Visible : Visibility.Collapsed;
            PositionText.Text = $"{ValueField.Format(Selected.At)}%";
            PositionText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(
                PositionText,
                (Selected.At / 100 * width) - (PositionText.DesiredSize.Width / 2)
            );
        }

        private string GetName(KeyframeConfig step) =>
            IsStep(step)
                ? string.Format(
                    Translations.Get("TransitionEditor.Step"),
                    ValueField.Format(step.At)
                )
            : step.At == 0 ? Translations.Get("TransitionEditor.Start")
            : Translations.Get("TransitionEditor.End");

        public string SelectedName => GetName(Selected);

        private void SetupDragHandle(FrameworkElement handle)
        {
            var dragging = false;
            var grabbed = 0.0;
            handle.MouseLeftButtonDown += (s, e) =>
            {
                if (Range is not { } range || e.ClickCount > 1)
                    return;
                DraggedRange = range;
                grabbed = e.GetPosition(Track).X;
                _ = handle.CaptureMouse();
            };
            handle.MouseMove += (s, e) =>
            {
                if (!handle.IsMouseCaptured || Track.ActualWidth <= 0)
                    return;
                var x = e.GetPosition(Track).X - grabbed;
                dragging |= Math.Abs(x) >= SystemParameters.MinimumHorizontalDragDistance;
                if (!dragging)
                    return;
                var (delay, duration, total) = DraggedRange;
                var time = x / Track.ActualWidth * total;
                if (handle == EndHandle)
                {
                    // End handle - adjust duration
                    duration = Math.Max(RangeStep, Snap(duration + time));
                }
                else
                {
                    // Start handle - adjust delay and duration (so end handle stays put)
                    var end = delay + duration;
                    delay = Math.Max(0, Math.Min(Snap(delay + time), end - RangeStep));
                    duration = end - delay;
                }
                if (Range is { } range && (range.Delay, range.Duration) != (delay, duration))
                    RangeChanged?.Invoke(delay, duration);
            };
            handle.MouseLeftButtonUp += (s, e) => handle.ReleaseMouseCapture();
            handle.LostMouseCapture += (s, e) =>
            {
                if (dragging)
                    RangeDragEnded?.Invoke();
                dragging = false;
            };

            static int Snap(double time) => (int)Math.Round(time / RangeStep) * RangeStep;
        }

        private void MoveSelected(float at)
        {
            at = Math.Clamp(at, 0, 100);
            if (!IsStep(Selected) || Selected.At == at)
                return;
            Selected.At = at;
            UpdateMarkers();
            StepMoved?.Invoke();
        }

        private float ToPercent(double x) =>
            BarWidth <= 0 ? 0 : (float)Math.Clamp(Math.Round(x / BarWidth * 100), 0, 100);

        private void Track_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateMarkers();

        private void Background_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!IsActive)
                SelectionChanged?.Invoke();
            if (e.ClickCount == 2 && Enabled)
                StepAdded?.Invoke(ToPercent(e.GetPosition(Bar).X));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Delete))
                return;
            e.Handled = true;
            if (!IsActive)
                SelectionChanged?.Invoke();
            switch (e.Key)
            {
                case Key.Left:
                    MoveSelected(Selected.At - 1);
                    break;
                case Key.Right:
                    MoveSelected(Selected.At + 1);
                    break;
                case Key.Up:
                    SelectNext(-1);
                    break;
                case Key.Down:
                    SelectNext(1);
                    break;
                case Key.Delete when IsStep(Selected):
                    StepDeleted?.Invoke();
                    break;
            }
        }

        private void SelectNext(int direction)
        {
            List<RadioButton> markers =
            [
                .. Markers
                    .Children.OfType<RadioButton>()
                    .Where(m => m.Visibility == Visibility.Visible)
                    .OrderBy(m => ((KeyframeConfig)m.Tag).At),
            ];
            var index = markers.FindIndex(m => m.Tag == Selected) + direction;
            if (index < 0 || index >= markers.Count)
                return;
            markers[index].IsChecked = true;
            _ = markers[index].Focus();
        }
    }
}
