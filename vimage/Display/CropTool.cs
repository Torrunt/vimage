using System;
using System.Collections.Generic;
using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Core;
using vimage.Input;
using vimage.Window;
using Action = vimage.Common.Action;

namespace vimage.Display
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
        private Vector2i MouseStartPos = new();

        /// <summary>How far the mouse has to move (in screen pixels) to start cropping.</summary>
        private const int MoveThreshold = 5;
        private bool Moved = false;

        private readonly List<ViewState> ViewStateHistory = [];

        public override void Setup()
        {
            AddModifier(
                Action.Crop,
                start: CropStart,
                end: CropEnd,
                cancel: CropCancel,
                blocksRelease: () => Moved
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

            UpdateMoved();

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

        public override void Draw(IRenderTarget target)
        {
            if (Cropping && Moved && CropRect != null)
                target.Draw(CropRect);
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
                    FillColor = ColourUtils.ParseHexColour(config.CropToolFillColour),
                };

                if (config.CropToolOutlineThickness > 0)
                {
                    CropRect.OutlineColor = ColourUtils.ParseHexColour(
                        config.CropToolOutlineColour
                    );
                }
            }
            CropRect.OutlineThickness =
                config.CropToolOutlineThickness * (1 / Transform.CurrentZoom);

            Moved = false;
            MouseStartPos = Mouse.GetPosition();
            CropStartPos = LimitToWindow(MouseStartPos);
            CropRect.Size = new Vector2f();
            CropRect.Position = Window.MapPixelToCoords(
                CropStartPos - WindowManager.ClientPosition
            );
        }

        public void CropEnd()
        {
            if (!Cropping || CropRect == null)
                return;
            Cropping = false;
            UpdateMoved();

            // Only tapped or too small - cancel
            if (!Moved || Math.Abs(CropRect.Size.X) < 10 || Math.Abs(CropRect.Size.Y) < 10)
            {
                Context.Redraw();
                return;
            }

            // Record view state
            ViewStateHistory.Add(GetCurrentViewState());

            // Get position
            var pos = LimitToWindow(Mouse.GetPosition());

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
            WindowManager.OffsetForTitleBar();

            CropRect.Size = new Vector2f();

            Context.Updated = true;
        }

        private void UpdateMoved()
        {
            var offset = Mouse.GetPosition() - MouseStartPos;
            Moved |= Math.Abs(offset.X) > MoveThreshold || Math.Abs(offset.Y) > MoveThreshold;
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
            Transform.SetView(state.View);

            ViewStateHistory.RemoveAt(ViewStateHistory.Count - 1);

            Context.Updated = true;
        }

        public ViewState GetCurrentViewState()
        {
            return new ViewState(
                Transform.View,
                Transform.Size,
                WindowManager.NextWindowPos,
                Transform.CurrentZoom,
                Transform.Rotation,
                Transform.FlippedX
            );
        }

        /// <summary>Limits a screen position to within the bounds of the window.</summary>
        private Vector2i LimitToWindow(Vector2i pos)
        {
            if (pos.X < Window.Position.X)
                pos.X = Window.Position.X;
            else if (pos.X > Window.Position.X + Window.Size.X)
                pos.X = (int)(Window.Position.X + Window.Size.X);
            if (pos.Y < Window.Position.Y)
                pos.Y = Window.Position.Y;
            else if (pos.Y > Window.Position.Y + Window.Size.Y)
                pos.Y = (int)(Window.Position.Y + Window.Size.Y);
            return pos;
        }
    }
}
