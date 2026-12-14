using System;
using SFML.Graphics;
using vimage.Display;

namespace vimage.Modules
{
    /// <summary>Controls the appearance of the image (smoothing, colour/transparency and the background).</summary>
    internal sealed class ImageAppearance
    {
        private readonly ImageViewer viewer;

        public Color ImageColor = Color.White;
        public bool BackgroundsForImagesWithTransparency = false;
        public Color BackgroundColour = new(230, 230, 230);

        public ImageAppearance(ImageViewer viewer)
        {
            this.viewer = viewer;

            BackgroundsForImagesWithTransparency = viewer
                .Config
                .BackgroundForImagesWithTransparencyDefault;
            var backColour = System.Drawing.ColorTranslator.FromHtml(
                viewer.Config.BackgroundColour
            );
            BackgroundColour = new Color(backColour.R, backColour.G, backColour.B, backColour.A);
        }

        public bool ToggleSmoothing(int val = -1)
        {
            var image = viewer.Image;
            if (image is AnimatedImage animatedImage)
                animatedImage.Data.Smooth = val == -1 ? !animatedImage.Data.Smooth : (val == 1);
            else if (image is Sprite sprite)
                sprite.Texture.Smooth = val == -1 ? !sprite.Texture.Smooth : (val == 1);
            else if (image is DisplayObject displayObject && displayObject.NumChildren > 0)
            {
                for (int i = 0; i < displayObject.NumChildren; i++)
                {
                    var child = displayObject.GetChildAt(i);
                    if (child is not Sprite childSprite)
                        continue;
                    childSprite.Texture.Smooth =
                        val == -1 ? !childSprite.Texture.Smooth : (val == 1);
                }
            }
            viewer.Updated = true;

            return Smoothing();
        }

        public bool Smoothing()
        {
            var image = viewer.Image;
            if (image is AnimatedImage animatedImage)
                return animatedImage.Data.Smooth;
            else if (image is Sprite sprite)
                return sprite.Texture.Smooth;
            else if (image is DisplayObject displayObject && displayObject.NumChildren > 0)
            {
                var child = displayObject.GetChildAt(0);
                if (child is Sprite childSprite)
                    return childSprite.Texture.Smooth;
            }
            return false;
        }

        public bool ToggleBackground(int val = -1)
        {
            BackgroundsForImagesWithTransparency =
                val == -1 ? !BackgroundsForImagesWithTransparency : val == 1;
            viewer.Updated = true;

            return BackgroundsForImagesWithTransparency;
        }

        public bool ToggleImageTransparency(int val = -1)
        {
            if ((val == -1 && ImageColor == Color.White) || val == 1)
            {
                var colour = System.Drawing.ColorTranslator.FromHtml(
                    viewer.Config.TransparencyToggleValue
                );
                ImageColor = new Color(colour.R, colour.G, colour.B, colour.A);
            }
            else
                ImageColor = Color.White;
            SetImageColor(ImageColor);
            viewer.Updated = true;

            return true;
        }

        public void AdjustImageTransparency(int amount = 1)
        {
            var config = viewer.Config;
            var adjustment =
                amount
                * (
                    255
                    * (
                        viewer.Input.ZoomFaster
                            ? (config.ZoomSpeedFast / 100f)
                            : (config.ZoomSpeed / 100f)
                    )
                );
            SetImageColor(
                new Color(
                    ImageColor.R,
                    ImageColor.G,
                    ImageColor.B,
                    (byte)Math.Clamp(ImageColor.A + adjustment, 2, 255)
                )
            );
            viewer.Updated = true;
        }

        public void SetImageTransparency(byte alpha = 255)
        {
            SetImageColor(new Color(ImageColor.R, ImageColor.G, ImageColor.B, alpha));
            viewer.Updated = true;
        }

        public void SetImageColor(Color color)
        {
            ImageColor = color;
            if (viewer.Image is DisplayObject obj)
                obj.Color = color;
            else if (viewer.Image is Sprite sprite)
                sprite.Color = color;
        }
    }
}
