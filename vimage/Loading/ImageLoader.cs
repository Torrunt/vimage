using System;
using System.IO;
using System.Threading;
using SFML.Graphics;
using vimage.Core;

namespace vimage.Loading
{
    /// <summary>Loads images (from a file or the clipboard).</summary>
    internal sealed class ImageLoader(ViewerContext context) : Module(context)
    {
        /// <summary>Bitmap of image loaded via Clipboard (used to copy it back into clipboard).</summary>
        public System.Drawing.Bitmap? ClipboardBitmap;

        /// <summary>Rotation the current image should have by default (from its EXIF data).</summary>
        public int DefaultRotation { get; private set; } = 0;

        /// <summary>Called after a new image has been loaded successfully.</summary>
        public event Action? ImageChanged;

        private bool LoadedClipboardImage = false;

        public override void Setup()
        {
            Graphics.MaxTextures = (uint)Config.MaxTextures;
            Graphics.MaxAnimations = (uint)Config.MaxAnimations;
            Graphics.TextureMaxSize = Math.Min(Graphics.TextureMaxSize, 8192);
            Graphics.Mipmap = Config.Mipmapping;

            AddArgument("-clearMemory", ClearMemory);
        }

        public override void OnConfigReloaded() => Graphics.Mipmap = Config.Mipmapping;

        public override void OnResetImage()
        {
            if (Config.ClearMemoryOnResetImage)
                ClearMemory();
        }

        private void ClearMemory() => Graphics.ClearMemory(Context.Image, Context.File);

        private bool LoadImage(string fileName, ImageMagick.MagickImageInfo? info)
        {
            Context.File = fileName;

            // Check if file still exists
            if (!File.Exists(fileName))
            {
                Graphics.RemoveFileFromMemory(fileName);
                return false;
            }

            var loaded = Graphics.LoadImage(fileName, info);
            Context.Image = loaded?.Image;

            if (Context.Image is null)
                return false;

            DefaultRotation = loaded!.Value.DefaultRotation;

            return true;
        }

        private bool LoadImageFromClipboard()
        {
            Context.File = "";
            LoadedClipboardImage = false;

            var thread = new Thread(() =>
            {
                if (!System.Windows.Forms.Clipboard.ContainsImage())
                {
                    LoadedClipboardImage = false;
                    return;
                }

                var image = System.Windows.Forms.Clipboard.GetImage();
                if (image == null)
                {
                    LoadedClipboardImage = false;
                    return;
                }

                var stream = new MemoryStream();
                try
                {
                    image.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
                }
                catch
                {
                    LoadedClipboardImage = false;
                    return;
                }

                ClipboardBitmap = new System.Drawing.Bitmap(image);
                var texture = new Texture(stream);
                if (Config.Mipmapping)
                    texture.GenerateMipmap();
                Context.Image = new Sprite(texture);

                if (Context.Image == null)
                {
                    LoadedClipboardImage = false;
                    return;
                }

                DefaultRotation = 0;

                LoadedClipboardImage = true;
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join(); // wait for thread to finish

            return LoadedClipboardImage;
        }

        /// <summary>Changes to a different image. Returns false if it couldn't be loaded.</summary>
        /// <param name="fileName">Attempts to load an image from the clipboard if empty.</param>
        /// <param name="info">The file's info if it has already been read.</param>
        public bool ChangeImage(string fileName, ImageMagick.MagickImageInfo? info = null)
        {
            // Dispose of previous image
            Context.Image?.Dispose();
            Context.Image = null;

            // Load new image
            var loaded = fileName == "" ? LoadImageFromClipboard() : LoadImage(fileName, info);
            if (!loaded)
                return false;

            ImageChanged?.Invoke();
            return true;
        }
    }
}
