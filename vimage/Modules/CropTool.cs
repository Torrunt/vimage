using System;
using System.Collections.Generic;
using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Display;
using vimage.Input;
using vimage.Utils;
using Action = vimage.Common.Action;

namespace vimage.Modules
{
    /// <summary>Allows the user to visually crop the image.</summary>
    internal sealed class CropTool(
        ViewerContext context,
        InputHandler input,
        ImageTransform transform,
        WindowManager windowManager
    ) : Module(context)
    {
        private readonly InputHandler Input = input;
        private readonly ImageTransform Transform = transform;
        private readonly WindowManager WindowManager = windowManager;

        private bool Cropping
        {
            get;
            set
            {
                field = value;
                Transform.DisableZooming = value;
            }
        }
        private RectangleShape? CropRect;
        private Vector2i CropStartPos = new();
        private readonly List<ViewState> ViewStateHistory = [];

        public override void Setup()
        {
            AddModifier(
                Action.Crop,
                start: CropStart,
                end: CropEnd,
                cancel: CropCancel,
                blocksRelease: true
            );
            AddAction(Action.UndoCrop, UndoCrop);
        }

        public override void OnChangeImage() => ViewStateHistory.Clear();

        public override void OnResetImage() => ViewStateHistory.Clear();

        public override bool NeedsTick => Cropping;

        /// <summary>Resizes the crop rectangle to the mouse position (called every tick while cropping).</summary>
        public override bool Update(float deltaTime)
        {
            if (!Cropping || WindowManager.Dragging)
                return false;

            Input.MousePos = Mouse.GetPosition(Window);
            if (Input.MousePos.X < 0)
                Input.MousePos.X = 0;
            else if (Input.MousePos.X > Window.Size.X)
                Input.MousePos.X = (int)Window.Size.X;
            if (Input.MousePos.Y < 0)
                Input.MousePos.Y = 0;
            else if (Input.MousePos.Y > Window.Size.Y)
                Input.MousePos.Y = (int)Window.Size.Y;
            var m = Window.MapPixelToCoords(Input.MousePos);
            CropRect?.Size = new Vector2f(m.X - CropRect.Position.X, m.Y - CropRect.Position.Y);

            return true;
        }

        public override void Draw()
        {
            if (Cropping && CropRect != null)
                Window.Draw(CropRect);
        }

        public void CropStart()
        {
            if (Cropping)
                return;
            Cropping = true;

            var config = Config;
            if (CropRect == null)
            {
                CropRect = new RectangleShape
                {
                    FillColor = ImageViewerUtils.ParseHexColour(config.CropToolFillColour),
                };

                if (config.CropToolOutlineThickness > 0)
                {
                    CropRect.OutlineColor = ImageViewerUtils.ParseHexColour(
                        config.CropToolOutlineColour
                    );
                }
            }
            CropRect.OutlineThickness =
                config.CropToolOutlineThickness * (1 / Transform.CurrentZoom);

            CropStartPos = ImageViewerUtils.LimitToWindow(Mouse.GetPosition(), Window);
            CropRect.Position = Window.MapPixelToCoords(
                CropStartPos
                    - (
                        WindowManager.ShowTitleBar
                            ? DWM.GetWindowClientPos(Window.NativeHandle)
                            : Window.Position
                    )
            );
        }

        public void CropEnd()
        {
            if (!Cropping || CropRect == null)
                return;
            Cropping = false;

            // Too small - cancel
            if (Math.Abs(CropRect.Size.X) < 10 || Math.Abs(CropRect.Size.Y) < 10)
            {
                Context.Redraw();
                return;
            }

            // Record view state
            ViewStateHistory.Add(GetCurrentViewState());

            // Get position
            var pos = ImageViewerUtils.LimitToWindow(Mouse.GetPosition(), Window);

            // Apply crop
            Transform.Size = new Vector2u(
                (uint)Math.Abs(CropRect.Size.X),
                (uint)Math.Abs(CropRect.Size.Y)
            );
            Transform.ApplyView(
                new Vector2f(
                    CropRect.Position.X + (CropRect.Size.X / 2f),
                    CropRect.Position.Y + (CropRect.Size.Y / 2f)
                )
            );

            // Re-apply current zoom
            if (Transform.CurrentZoom != 1 || WindowManager.ShowTitleBar)
                Transform.Zoom(Transform.CurrentZoom);

            // Position
            WindowManager.NextWindowPos = new Vector2i(
                pos.X < CropStartPos.X ? pos.X : CropStartPos.X,
                pos.Y < CropStartPos.Y ? pos.Y : CropStartPos.Y
            );
            if (WindowManager.ShowTitleBar)
                WindowManager.NextWindowPos -= DWM.GetTitleBarDifference(Window.NativeHandle);

            CropRect.Size = new Vector2f();

            Context.Updated = true;
        }

        private void CropCancel()
        {
            if (!Cropping)
                return;
            Cropping = false;
            Context.Redraw();
        }

        public void UndoCrop()
        {
            if (ViewStateHistory.Count == 0)
                return;

            var state = ViewStateHistory[^1];

            Transform.Size = state.Size;
            Transform.Rotation = state.Rotation;
            Transform.CurrentZoom = state.Zoom;
            Transform.FlippedX = state.FlippedX;
            WindowManager.NextWindowSize = Transform.ZoomedWindowSize();
            WindowManager.NextWindowPos = state.Position;
            Window.SetView(state.View);

            ViewStateHistory.RemoveAt(ViewStateHistory.Count - 1);

            Context.Updated = true;
        }

        public ViewState GetCurrentViewState()
        {
            return new ViewState(
                Window.GetView(),
                Transform.Size,
                WindowManager.NextWindowPos,
                Transform.CurrentZoom,
                Transform.Rotation,
                Transform.FlippedX
            );
        }
    }
}
