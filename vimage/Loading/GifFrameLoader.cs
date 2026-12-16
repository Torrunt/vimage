using System.Linq;
using SFML.Graphics;
using SFML.System;
using vimage.Display;

namespace vimage.Loading
{
    /// <summary>Loads the frames of a gif using System.Drawing (faster than ImageMagick).</summary>
    internal sealed class GifFrameLoader(string fileName, AnimatedImageData data)
    {
        private readonly string FileName = fileName;
        private readonly AnimatedImageData Data = data;

        public void LoadFrames() => Graphics.RunFrameLoader(Data, Load);

        private void Load()
        {
            using var image = (System.Drawing.Bitmap)System.Drawing.Image.FromFile(FileName);

            // Get Frame Count
            var frameDimension = new System.Drawing.Imaging.FrameDimension(
                image.FrameDimensionsList[0]
            );
            Data.FrameCount = image.GetFrameCount(frameDimension);
            Data.Frames = new Texture[Data.FrameCount];
            Data.FrameDelays = new int[Data.FrameCount];

            // Get Frame Delays
            byte[]? frameDelays = null;
            try
            {
                var frameDelaysItem = image.GetPropertyItem(0x5100);
                if (frameDelaysItem is not null)
                {
                    frameDelays = frameDelaysItem.Value;
                    if (
                        frameDelays is null
                        || frameDelays.Length == 0
                        || (frameDelays[0] == 0 && frameDelays.All(d => d == 0))
                    )
                        frameDelays = null;
                }
            }
            catch { }
            int defaultFrameDelay = AnimatedImage.DEFAULT_FRAME_DELAY;
            if (frameDelays != null && frameDelays.Length > 1)
                defaultFrameDelay = (frameDelays[0] + frameDelays[1] * 256) * 10;

            var size = new Vector2u((uint)image.Width, (uint)image.Height);
            // Every frame is the full image size, so one buffer is reused for all of them
            var pixels = new byte[image.Width * image.Height * 4];

            for (int i = 0; i < Data.FrameCount; i++)
            {
                if (Data.CancelLoading)
                    return;

                int fd = i * 4;
                Data.FrameDelays[i] =
                    frameDelays != null && frameDelays.Length > fd
                        ? (frameDelays[fd] + frameDelays[fd + 1] * 256) * 10
                        : defaultFrameDelay;

                _ = image.SelectActiveFrame(frameDimension, i);
                CopyFrameToRgba(image, pixels);
                var texture = new Texture(size);
                texture.Update(pixels);
                texture.Smooth = Data.Smooth;
                if (Data.Mipmap)
                    texture.GenerateMipmap();

                lock (Data.LoadLock)
                {
                    if (Data.CancelLoading)
                    {
                        // Removed from memory while loading this frame - don't add it to the disposed frames
                        texture.Dispose();
                        return;
                    }
                    Data.Frames[i] = texture;
                }

                if (i == 0)
                    Data.FirstFrameLoaded.Set();
            }
            Data.FullyLoaded = true;
        }

        /// <summary>Copies the active frame into destination as RGBA bytes.</summary>
        private static unsafe void CopyFrameToRgba(System.Drawing.Bitmap frame, byte[] destination)
        {
            int width = frame.Width;
            int height = frame.Height;
            var data = frame.LockBits(
                new System.Drawing.Rectangle(0, 0, width, height),
                System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb
            );
            try
            {
                fixed (byte* pDestination = destination)
                {
                    for (int y = 0; y < height; y++)
                    {
                        uint* src = (uint*)((byte*)data.Scan0 + (long)y * data.Stride);
                        uint* dst = (uint*)(pDestination + (long)y * width * 4);
                        for (int x = 0; x < width; x++)
                        {
                            // GDI+ stores pixels as B,G,R,A bytes; SFML wants R,G,B,A
                            uint p = src[x];
                            dst[x] = (p & 0xFF00FF00u) | ((p >> 16) & 0xFFu) | ((p & 0xFFu) << 16);
                        }
                    }
                }
            }
            finally
            {
                frame.UnlockBits(data);
            }
        }
    }
}
