using System;
using SFML.Graphics;
using vimage.Core;
using vimage.Loading;
using Action = vimage.Common.Action;

namespace vimage.Display
{
    /// <summary>Re-renders SVGs at different sizes.</summary>
    internal sealed class SVGRenderer(
        ViewerContext context,
        ImageTransform transform,
        ImageAppearance appearance
    ) : Module(context)
    {
        private readonly ImageTransform Transform = transform;
        private readonly ImageAppearance Appearance = appearance;

        public override void Setup()
        {
            AddAction(Action.RerenderSVG, RenderSVGAtCurrentZoom);
            AddArgument("-rerenderSVG", RenderSVGAtCurrentZoom);
        }

        /// <summary>Re-renders an SVG so it's sharp at the current zoom (becoming the new full size).</summary>
        private void RenderSVGAtCurrentZoom()
        {
            if (
                Transform.CurrentZoom == 1
                || Context.Image is null
                || !Context.File.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
            )
                return;

            var size = Transform.Size;
            var targetWidth = (uint)(size.X * Transform.CurrentZoom);
            var targetHeight = (uint)(size.Y * Transform.CurrentZoom);

            var densityX = targetWidth / (size.X / 72.0);
            var densityY = targetHeight / (size.Y / 72.0);

            var texture = Graphics.GetTexture(
                Context.File,
                new ImageMagick.MagickReadSettings
                {
                    Density = new ImageMagick.Density(densityX, densityY),
                    Width = targetWidth,
                    Height = targetHeight,
                    BackgroundColor = ImageMagick.MagickColors.None,
                },
                false
            );
            if (texture == null || texture is not SingleTexture tex)
                return;

            Context.Image = new Sprite(tex.Texture);
            Transform.ResetTransform();
            Appearance.ApplyToImage();
        }
    }
}
