using System;
using ImageMagick;
using SFML.Graphics;
using SFML.System;
using vimage.Display;

namespace vimage.Loading
{
    /// <summary>Loads the frames of an animated image using ImageMagick.</summary>
    internal sealed class MagickFrameLoader(
        string fileName,
        AnimatedImageData data,
        MagickImageInfo? info
    )
    {
        private readonly string FileName = fileName;
        private readonly AnimatedImageData Data = data;
        private readonly MagickImageInfo? Info = info;

        public void LoadFrames() => Graphics.RunFrameLoader(Data, Load);

        internal void Load()
        {
            var settings = new MagickReadSettings { };

            if (
                Info is not null
                && (Info.Format == MagickFormat.APng || Info.Format == MagickFormat.Png)
            )
                settings.Format = MagickFormat.APng;

            // Load first frame (so it can be shown as soon as possible)
            // (skipped for WebP since reading any frame decodes the whole animation)
            Texture? firstFrame = null;
            if (Info?.Format != MagickFormat.WebP)
            {
                firstFrame = ReadFrame(
                    0,
                    settings.Format,
                    out var firstFrameDelay,
                    out var rotation
                );
                Data.DefaultRotation = rotation;
                Data.FrameDelays = [firstFrameDelay];
                Data.Frames = [firstFrame];
                Data.FrameCount = 1;
                Data.FirstFrameLoaded.Set();
            }

            // Process the rest
            using var collection = new MagickImageCollection(FileName, settings);
            using var compositor = new FrameCompositor(collection[0]);

            var frames = new Texture[collection.Count];
            var frameDelays = new int[collection.Count];
            for (int i = 0; i < collection.Count; i++)
            {
                if (Data.CancelLoading)
                {
                    DisposeFrames(frames, firstFrame);
                    return;
                }

                using var partialFrame = collection[i];
                frameDelays[i] = GetFrameDelay(partialFrame);
                var frame = compositor.Add(partialFrame);

                using (var pixels = frame.GetPixelsUnsafe())
                {
                    if (i == 0 && firstFrame is not null)
                    {
                        // Update the first frame that's already being shown instead of making a new texture
                        lock (Data.LoadLock)
                        {
                            if (Data.CancelLoading)
                                return;

                            if (
                                firstFrame.Size.X != frame.Width
                                || firstFrame.Size.Y != frame.Height
                            )
                            {
                                // Resize first frame if needed
                                firstFrame.Resize(new Vector2u(frame.Width, frame.Height));
                            }
                            TextureBuilder.UpdateTexture(
                                firstFrame,
                                frame,
                                pixels,
                                0,
                                0,
                                frame.Width,
                                frame.Height
                            );
                            if (Data.Mipmap)
                                firstFrame.GenerateMipmap();
                        }
                        frames[0] = firstFrame;
                    }
                    else
                        frames[i] = CreateTexture(frame, pixels);
                }
                compositor.DisposeFrame(partialFrame);

                // Show first frame if it hasn't been already
                if (i == 0 && firstFrame is null)
                {
                    lock (Data.LoadLock)
                    {
                        if (Data.CancelLoading)
                        {
                            frames[0].Dispose();
                            return;
                        }
                        firstFrame = frames[0];
                        Data.DefaultRotation = MagickUtils.GetDefaultRotation(partialFrame);
                        Data.FrameDelays = [frameDelays[0]];
                        Data.Frames = [firstFrame];
                        Data.FrameCount = 1;
                    }
                    Data.FirstFrameLoaded.Set();
                }
            }

            lock (Data.LoadLock)
            {
                if (Data.CancelLoading)
                {
                    DisposeFrames(frames, firstFrame);
                    return;
                }

                // Switch over to all the frames (delays first so every frame always has a delay)
                Data.FrameDelays = frameDelays;
                Data.Frames = frames;
                Data.FrameCount = frames.Length;
                Data.FullyLoaded = true;
            }
        }

        private Texture ReadFrame(int index, MagickFormat? format, out int delay, out int rotation)
        {
            var settings = new MagickReadSettings
            {
                FrameIndex = (uint)index,
                FrameCount = 1,
                BackgroundColor = MagickColors.None,
            };
            if (format is not null)
                settings.Format = format.Value;

            using var frame = new MagickImage(FileName, settings);
            delay = GetFrameDelay(frame);
            rotation = MagickUtils.GetDefaultRotation(frame);
            using var pixels = frame.GetPixelsUnsafe();
            return CreateTexture(frame, pixels);
        }

        private static int GetFrameDelay(IMagickImage<byte> frame)
        {
            // Delay is in ticks, which depend on the format (ie: 100 per second for GIF, 1000 for APNG and WebP)
            var ticksPerSecond =
                frame.AnimationTicksPerSecond > 0 ? frame.AnimationTicksPerSecond : 100;
            var delay = (int)Math.Round(frame.AnimationDelay * 1000.0 / ticksPerSecond);
            return delay > 0 ? delay : AnimatedImage.DEFAULT_FRAME_DELAY;
        }

        private Texture CreateTexture(IMagickImage<byte> frame, IPixelCollection<byte> pixels)
        {
            var texture = new Texture((frame.Width, frame.Height));
            TextureBuilder.UpdateTexture(texture, frame, pixels, 0, 0, frame.Width, frame.Height);
            texture.Smooth = Data.Smooth;
            if (Data.Mipmap)
                texture.GenerateMipmap();
            return texture;
        }

        /// <summary>Disposes frames that were loaded but never got shown (the first frame gets disposed with the AnimatedImageData).</summary>
        private static void DisposeFrames(Texture?[] frames, Texture? firstFrame)
        {
            foreach (var texture in frames)
            {
                if (texture is not null && !ReferenceEquals(texture, firstFrame))
                    texture.Dispose();
            }
        }
    }
}
