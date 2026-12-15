using System;
using SFML.Graphics;
using vimage.Display;
using vimage.Utils;
using Action = vimage.Common.Action;

namespace vimage.Modules
{
    /// <summary>Controls the appearance of the image (smoothing, colour/transparency and the background).</summary>
    internal sealed class ImageAppearance(ImageViewer viewer) : Module(viewer)
    {
        public Color ImageColor = Color.White;
        public bool BackgroundsForImagesWithTransparency = viewer
            .Config
            .BackgroundForImagesWithTransparencyDefault;
        public Color BackgroundColour = ImageViewerUtils.ParseHexColour(
            viewer.Config.BackgroundColour
        );

        public override void Setup()
        {
            AddAction(Action.ToggleSmoothing, () => ToggleSmoothing(), isChecked: Smoothing);
            AddAction(
                Action.ToggleBackground,
                () => ToggleBackground(),
                isChecked: () => BackgroundsForImagesWithTransparency
            );
            AddAction(Action.TransparencyToggle, () => ToggleImageTransparency());
            AddAction(
                Action.TransparencyIncrease,
                () => AdjustImageTransparency(-1),
                whileHeld: true
            );
            AddAction(
                Action.TransparencyDecrease,
                () => AdjustImageTransparency(1),
                whileHeld: true
            );

            AddArgument<string>("-color", SetImageColorFromHex);
            AddArgument<string>("-colour", SetImageColorFromHex);
            AddArgument<byte>("-alpha", SetImageTransparency);
            AddToggleArgument("-smoothing", ToggleSmoothing);
            AddToggleArgument("-background", ToggleBackground);
            AddToggleArgument("-defaultTransparency", ToggleImageTransparency);
        }

        public override void OnConfigReloaded()
        {
            var newBackColour = ImageViewerUtils.ParseHexColour(Config.BackgroundColour);
            if (BackgroundColour == newBackColour)
                return;
            BackgroundColour = newBackColour;
            if (BackgroundsForImagesWithTransparency)
                Viewer.Update();
        }

        public bool ToggleSmoothing(int val = -1)
        {
            var image = Viewer.Image;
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
            Viewer.Updated = true;

            return Smoothing();
        }

        public bool Smoothing()
        {
            var image = Viewer.Image;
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
            Viewer.Updated = true;

            return BackgroundsForImagesWithTransparency;
        }

        public bool ToggleImageTransparency(int val = -1)
        {
            if ((val == -1 && ImageColor == Color.White) || val == 1)
            {
                ImageColor = ImageViewerUtils.ParseHexColour(Config.TransparencyToggleValue);
            }
            else
                ImageColor = Color.White;
            SetImageColor(ImageColor);
            Viewer.Updated = true;

            return true;
        }

        public void AdjustImageTransparency(int amount = 1)
        {
            var adjustment = amount * 255 * Viewer.Transform.ZoomStep;
            SetImageColor(
                new Color(
                    ImageColor.R,
                    ImageColor.G,
                    ImageColor.B,
                    (byte)Math.Clamp(ImageColor.A + adjustment, 2, 255)
                )
            );
            Viewer.Updated = true;
        }

        public void SetImageTransparency(byte alpha = 255)
        {
            SetImageColor(new Color(ImageColor.R, ImageColor.G, ImageColor.B, alpha));
            Viewer.Updated = true;
        }

        private void SetImageColorFromHex(string hex)
        {
            SetImageColor(ImageViewerUtils.ParseHexColour(hex));
            Viewer.Updated = true;
        }

        public void SetImageColor(Color color)
        {
            ImageColor = color;
            if (Viewer.Image is DisplayObject obj)
                obj.Color = color;
            else if (Viewer.Image is Sprite sprite)
                sprite.Color = color;
        }
    }
}
