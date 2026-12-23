using System;
using System.IO;
using System.Linq;
using System.Runtime.Intrinsics;
using SFML.Graphics;
using SFML.System;
using vimage.Display;

namespace vimage.Loading
{
    /// <summary>
    /// Loads the frames of a gif.
    /// Frames are decoded in parallel with <see cref="GifReader"/> (falls back to System.Drawing if the file can't be read).
    /// </summary>
    internal sealed class GifFrameLoader(string fileName, AnimatedImageData data)
    {
        private readonly string FileName = fileName;
        private readonly AnimatedImageData Data = data;

        /// <summary>How many frames to decode in parallel.</summary>
        private static readonly int ReadAheadFrames = Math.Clamp(
            Environment.ProcessorCount / 2,
            1,
            4
        );

        public void LoadFrames() => Graphics.RunFrameLoader(Data, Load);

        private void Load()
        {
            GifReader reader;
            try
            {
                reader = new GifReader(FileName);
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
            {
                LoadWithSystemDrawing();
                return;
            }

            using (reader)
            using (
                var decoder = new ParallelFrameDecoder<GifIndices>(
                    reader.Frames.Count,
                    ReadAheadFrames,
                    reader.DecodeFrame
                )
            )
            {
                var frames = reader.Frames;
                Data.FrameCount = frames.Count;
                Data.Frames = new Texture[frames.Count];
                Data.FrameDelays = frames.Any(frame => frame.Delay > 0)
                    ? [.. frames.Select(frame => frame.Delay)]
                    : [.. frames.Select(_ => AnimatedImage.DEFAULT_FRAME_DELAY)];

                var size = new Vector2u((uint)reader.Width, (uint)reader.Height);
                var compositor = new GifCompositor(reader.Width, reader.Height);
                for (int i = 0; i < frames.Count; i++)
                {
                    if (Data.CancelLoading)
                        return;

                    using (var indices = decoder.Next())
                        compositor.Draw(frames[i], indices);
                    var texture = new Texture(size);
                    texture.Update(compositor.Canvas);
                    if (!AddFrame(i, texture))
                        return;
                }
            }
            Data.FullyLoaded = true;
        }

        /// <summary>Stores a loaded frame. Returns false if loading was cancelled.</summary>
        private bool AddFrame(int index, Texture texture)
        {
            texture.Smooth = Data.Smooth;
            lock (Data.LoadLock)
            {
                if (Data.CancelLoading)
                {
                    // Removed from memory while loading this frame - don't add it to the disposed frames
                    texture.Dispose();
                    return false;
                }
                Data.Frames[index] = texture;
            }

            if (index == 0)
                Data.FirstFrameLoaded.Set();
            return true;
        }

        private void LoadWithSystemDrawing()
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
                        || !frameDelays.AsSpan().ContainsAnyExcept((byte)0)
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
                if (!AddFrame(i, texture))
                    return;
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
                int rowBytes = width * 4;
                for (int y = 0; y < height; y++)
                {
                    var row = new ReadOnlySpan<byte>(
                        (byte*)data.Scan0 + (long)y * data.Stride,
                        rowBytes
                    );
                    BgraToRgba(row, destination.AsSpan(y * rowBytes, rowBytes));
                }
            }
            finally
            {
                frame.UnlockBits(data);
            }
        }

        /// <summary>Converts BGRA pixels (from GDI+) to RGBA (for SFML).</summary>
        private static void BgraToRgba(ReadOnlySpan<byte> source, Span<byte> destination)
        {
            int i = 0;
            if (Vector128.IsHardwareAccelerated)
            {
                // Swaps the red and blue of 4 pixels at a time
                // csharpier-ignore
                var shuffle = Vector128.Create(
                    (byte)2, 1, 0, 3,
                    6, 5, 4, 7,
                    10, 9, 8, 11,
                    14, 13, 12, 15
                );
                for (; i + 16 <= source.Length; i += 16)
                {
                    var pixels = Vector128.Shuffle(Vector128.Create(source.Slice(i, 16)), shuffle);
                    pixels.CopyTo(destination.Slice(i, 16));
                }
            }

            // The rest (or all of it if not hardware accelerated)
            for (; i + 4 <= source.Length; i += 4)
            {
                var pixel = source.Slice(i, 4);
                var output = destination.Slice(i, 4);
                output[0] = pixel[2];
                output[1] = pixel[1];
                output[2] = pixel[0];
                output[3] = pixel[3];
            }
        }
    }
}
