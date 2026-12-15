using System;
using System.IO;
using System.Threading;
using SFML.Graphics;
using vimage.Display;

namespace vimage.Modules
{
    /// <summary>Loads images (from a file or the clipboard).</summary>
    internal sealed class ImageLoader(ImageViewer viewer) : Module(viewer)
    {
        /// <summary>Bitmap of image loaded via Clipboard (used to copy it back into clipboard).</summary>
        public System.Drawing.Bitmap? ClipboardBitmap;

        /// <summary>Rotation the current image should have by default (from its EXIF data).</summary>
        public int DefaultRotation { get; private set; } = 0;

        private bool LoadedClipboardImage = false;

        public override void Setup()
        {
            Graphics.MaxTextures = (uint)Config.MaxTextures;
            Graphics.MaxAnimations = (uint)Config.MaxAnimations;
            Graphics.TextureMaxSize = Math.Min(Graphics.TextureMaxSize, 8192);

            AddArgument("-clearMemory", ClearMemory);
        }

        public override void OnResetImage()
        {
            if (Config.ClearMemoryOnResetImage)
                ClearMemory();
        }

        private void ClearMemory() => Graphics.ClearMemory(Viewer.Image, Viewer.File);

        private bool LoadImage(string fileName)
        {
            Viewer.File = fileName;

            // Check if file still exists
            if (!File.Exists(fileName))
            {
                Graphics.RemoveFileFromMemory(fileName);
                return false;
            }

            var loaded = Graphics.LoadImage(fileName);
            Viewer.Image = loaded?.Image;

            if (Viewer.Image is null)
                return false;

            DefaultRotation = loaded!.Value.DefaultRotation;

            return true;
        }

        private bool LoadImageFromClipboard()
        {
            Viewer.File = "";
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
                Viewer.Image = new Sprite(new Texture(stream));

                if (Viewer.Image == null)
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
        public bool ChangeImage(string fileName)
        {
            // Dispose of previous image
            Viewer.Image?.Dispose();
            Viewer.Image = null;

            // Load new image
            var loaded = fileName == "" ? LoadImageFromClipboard() : LoadImage(fileName);
            if (!loaded)
                return false;

            Viewer.OnChangeImage();
            return true;
        }
    }
}
