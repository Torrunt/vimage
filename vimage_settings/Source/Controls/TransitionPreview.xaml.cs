using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using vimage.Common;
using Action = System.Action;

namespace vimage_settings
{
    /// <summary>A looping canvas preview of a transition.</summary>
    public sealed partial class TransitionPreview : UserControl
    {
        /// <summary>Called every frame.</summary>
        public event Action? Rendered;

        private const float Interval = 1500;
        private const float ScreenWidth = 1920;
        private const float ScreenHeight = 1080;
        private readonly Stopwatch Timer = new();
        private Transition? Transition;
        private int Iteration = 1;
        private readonly Border[] Images;

        public TransitionPreview()
        {
            InitializeComponent();
            Images = [ImageA, ImageB, ImageC];
            UpdateImageSize();
            Loaded += (s, e) => CompositionTarget.Rendering += OnRendering;
            Unloaded += (s, e) => CompositionTarget.Rendering -= OnRendering;
        }

        private void FitToHeight_Changed(object sender, RoutedEventArgs e) => UpdateImageSize();

        private void UpdateImageSize()
        {
            var fitToHeight = FitToHeightButton.IsChecked == true;
            var height = fitToHeight ? ScreenHeight : 880;
            var width = height * 1.6;
            foreach (var image in Images)
            {
                image.Width = width;
                image.Height = height;
                Canvas.SetLeft(image, (ScreenWidth - width) / 2);
                Canvas.SetTop(image, (ScreenHeight - height) / 2);
            }
            FitToHeightIcon.Text = fitToHeight ? "\uE73F" : "\uE740";
        }

        public void Play(TransitionConfig? transition)
        {
            Transition = transition?.ToTransition();
            Visibility = Transition is null ? Visibility.Hidden : Visibility.Visible;
            Timer.Restart();
        }

        /// <summary>Changes the transition without starting it again.</summary>
        public void Update(TransitionConfig? transition) => Transition = transition?.ToTransition();

        /// <summary>How far through the showing layer the new image is.</summary>
        public float ShowingProgress =>
            Transition?.Showing?.GetProgress(Time, Iteration, ShowingLength) ?? 0;

        /// <summary>How far through the showing layer the previous image is.</summary>
        public float? PreviousShowingProgress =>
            Transition is { Showing: { } showing } && Time < Transition.Duration
                ? showing.GetProgress(
                    Transition.Duration + Interval + Time,
                    Iteration - 1,
                    ShowingLength
                )
                : null;

        /// <summary>Milliseconds since the transition started.</summary>
        public float TransitionTime => Math.Min(Time, Transition?.Duration ?? 0);

        private float Time => (float)Timer.Elapsed.TotalMilliseconds;

        /// <summary>Milliseconds an image is shown for (including it's outgoing transition).</summary>
        private float ShowingLength =>
            Transition is null ? 0 : Transition.Duration + Interval + Transition.Duration;

        private void OnRendering(object? sender, EventArgs e)
        {
            if (Transition is null)
                return;

            var time = Time;
            var length = Transition.Duration + Interval;
            if (time >= length)
            {
                Iteration++;
                time = 0;
                Timer.Restart();
            }

            var current = Images[Iteration % Images.Length];
            var previous = Images[(Iteration - 1) % Images.Length];
            foreach (var image in Images)
            {
                if (image != current && image != previous)
                    image.Opacity = 0;
            }
            Panel.SetZIndex(current, 1);
            Panel.SetZIndex(previous, Transition.OutgoingOnTop ? 2 : 0);

            Show(current, Transition.Incoming, time, Iteration, time);
            if (time < Transition.Duration)
                Show(previous, Transition.Outgoing, time, Iteration - 1, length + time);
            else
                previous.Opacity = 0;
            Rendered?.Invoke();
        }

        private void Show(
            Border image,
            TransitionLayer? layer,
            float time,
            int iteration,
            float shownTime
        )
        {
            var transition = Transition!;
            var state = layer?.Evaluate(time, Iteration) ?? LayerState.Visible;
            var showing = transition.Showing?.Evaluate(shownTime, iteration, ShowingLength)
                ?? LayerState.Visible;

            var a = state.Transform;
            var b = showing.Transform;
            var matrix = Matrix.Identity;
            matrix.Scale(a.ScaleX * b.ScaleX, a.ScaleY * b.ScaleY);
            matrix.Rotate(a.Rotate + b.Rotate);
            matrix.Translate(
                ToPixels(a.X, image.Width, ScreenWidth) + ToPixels(b.X, image.Width, ScreenWidth),
                ToPixels(a.Y, image.Height, ScreenHeight)
                    + ToPixels(b.Y, image.Height, ScreenHeight)
            );
            image.RenderTransform = new MatrixTransform(matrix);
            image.Opacity = state.Opacity * showing.Opacity;
            image.Clip = GetClip(image, state.Crop, showing);
        }

        /// <summary>The part of an image that isn't cropped (null if it's all visible).</summary>
        private static RectangleGeometry? GetClip(Border image, CropValue crop, LayerState showing)
        {
            if (crop == default && showing.Crop == default)
                return null;

            var (width, height) = ((float)image.Width, (float)image.Height);
            var transform = showing.Transform;
            var (left, right) = ToImage(ScreenWidth, width, transform.X, transform.ScaleX);
            var (top, bottom) = ToImage(ScreenHeight, height, transform.Y, transform.ScaleY);
            var bounds = new Edges(0, 0, width, height);
            var screen = new Edges(left, top, right, bottom);
            var visible = crop.Apply(bounds, screen).Intersect(showing.Crop.Apply(bounds, screen));
            return new RectangleGeometry(
                visible.IsEmpty
                    ? Rect.Empty
                    : new Rect(
                        new Point(visible.Left, visible.Top),
                        new Point(visible.Right, visible.Bottom)
                    )
            );

            // Where the screen is relative to the image
            static (float Start, float End) ToImage(
                float screenSize,
                float imageSize,
                Length offset,
                float scale
            )
            {
                var center = imageSize / 2;
                var moved = offset.ToPixels(imageSize, screenSize);
                scale = scale == 0 ? 1 : Math.Abs(scale);
                return (
                    center + (((-screenSize / 2) - moved) / scale),
                    center + (((screenSize / 2) - moved) / scale)
                );
            }
        }

        private static float ToPixels(Length length, double imageSize, float screenSize) =>
            length.ToPixels((float)imageSize, screenSize);
    }
}
