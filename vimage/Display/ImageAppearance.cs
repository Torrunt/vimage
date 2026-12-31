using System;
using System.Collections.Generic;
using SFML.Graphics;
using vimage.Core;
using vimage.Window;
using Action = vimage.Common.Action;

namespace vimage.Display
{
    /// <summary>Controls the appearance of the image (smoothing, colour/transparency and the background).</summary>
    internal sealed class ImageAppearance(
        ViewerContext context,
        ImageTransform transform,
        WindowManager windowManager
    ) : Module(context)
    {
        private readonly ImageTransform Transform = transform;
        private readonly WindowManager WindowManager = windowManager;

        public Color ImageColor = Color.White;
        public bool BackgroundsForImagesWithTransparency = context
            .Config
            .BackgroundForImagesWithTransparencyDefault;

        private bool BackgroundsDefault = context.Config.BackgroundForImagesWithTransparencyDefault;
        public Color BackgroundColour = ColourUtils.ParseHexColour(context.Config.BackgroundColour);

        /// <summary>Colour to clear the window with before drawing the image.</summary>
        public Color ClearColour
        {
            get
            {
                // Can't be transparent if there's a title bar
                if (WindowManager.ShowTitleBar)
                    return new Color(BackgroundColour.R, BackgroundColour.G, BackgroundColour.B);
                return BackgroundsForImagesWithTransparency
                    ? BackgroundColour
                    : new Color(0, 0, 0, 0);
            }
        }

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
            var oldClearColour = ClearColour;
            BackgroundColour = ColourUtils.ParseHexColour(Config.BackgroundColour);

            if (BackgroundsDefault != Config.BackgroundForImagesWithTransparencyDefault)
            {
                BackgroundsDefault = Config.BackgroundForImagesWithTransparencyDefault;
                BackgroundsForImagesWithTransparency = BackgroundsDefault;
            }

            if (ClearColour != oldClearColour)
                Context.Update();
        }

        public override void OnChangeImage() => ApplyToImage();

        public override bool Update(float deltaTime)
        {
            // Animated images get mipmaps for their frames as they're shown (if downscaled)
            if (Context.Image is AnimatedImage animatedImage)
                animatedImage.NeedsMipmaps = Transform.IsDownscaled;
            return false;
        }

        public override void OnResetImage()
        {
            if (ImageColor != Color.White)
                SetImageColor(Color.White);
        }

        public override IEnumerable<string> GetStateArguments()
        {
            if (ImageColor == Color.White)
                yield break;
            var (a, r, g, b) = (ImageColor.A, ImageColor.R, ImageColor.G, ImageColor.B);
            yield return $"-colour #{a:X2}{r:X2}{g:X2}{b:X2}";
        }

        /// <summary>Applies the default smoothing and the current colour to a new image.</summary>
        public void ApplyToImage()
        {
            var size = Transform.Size;
            var smooth =
                Config.SmoothingDefault && Math.Min(size.X, size.Y) >= Config.SmoothingMinImageSize;

            if (Context.Image is AnimatedImage animatedImage)
            {
                animatedImage.Data.Smooth = smooth;
                animatedImage.Data.Mipmap = Config.Mipmapping;
                animatedImage.NeedsMipmaps = Transform.IsDownscaled;
            }
            else if (Context.Image is Sprite sprite)
            {
                sprite.Texture.Smooth = smooth;
            }

            if (ImageColor != Color.White)
                SetImageColor(ImageColor);
        }

        public bool ToggleSmoothing(int val = -1)
        {
            var image = Context.Image;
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
            Context.Updated = true;

            return Smoothing();
        }

        public bool Smoothing()
        {
            var image = Context.Image;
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
            Context.Updated = true;

            return BackgroundsForImagesWithTransparency;
        }

        public bool ToggleImageTransparency(int val = -1)
        {
            if ((val == -1 && ImageColor == Color.White) || val == 1)
            {
                ImageColor = ColourUtils.ParseHexColour(Config.TransparencyToggleValue);
            }
            else
                ImageColor = Color.White;
            SetImageColor(ImageColor);
            Context.Updated = true;

            return true;
        }

        public void AdjustImageTransparency(int amount = 1)
        {
            var adjustment = amount * 255 * Transform.ZoomStep;
            SetImageColor(
                new Color(
                    ImageColor.R,
                    ImageColor.G,
                    ImageColor.B,
                    (byte)Math.Clamp(ImageColor.A + adjustment, 2, 255)
                )
            );
            Context.Updated = true;
        }

        public void SetImageTransparency(byte alpha = 255)
        {
            SetImageColor(new Color(ImageColor.R, ImageColor.G, ImageColor.B, alpha));
            Context.Updated = true;
        }

        private void SetImageColorFromHex(string hex)
        {
            SetImageColor(ColourUtils.ParseHexColour(hex));
            Context.Updated = true;
        }

        public void SetImageColor(Color color)
        {
            ImageColor = color;
            if (Context.Image is DisplayObject obj)
                obj.Color = color;
            else if (Context.Image is Sprite sprite)
                sprite.Color = color;
        }
    }
}
