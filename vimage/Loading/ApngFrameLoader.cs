using System;
using System.IO;
using ImageMagick;
using SFML.Graphics;
using vimage.Display;

namespace vimage.Loading
{
    /// <summary>
    /// Loads the frames of an animated PNG.
    /// Frames are shown as they load, so the animation can start playing before the whole file is read.
    /// </summary>
    internal sealed class ApngFrameLoader(
        string fileName,
        AnimatedImageData data,
        MagickImageInfo? info
    )
    {
        private readonly string FileName = fileName;
        private readonly AnimatedImageData Data = data;
        private readonly MagickImageInfo? Info = info;

        /// <summary>How many frames to read in parallel.</summary>
        private static readonly int ReadAheadFrames = Environment.ProcessorCount >= 4 ? 2 : 1;

        public void LoadFrames() => Graphics.RunFrameLoader(Data, Load);

        private void Load()
        {
            ApngReader reader;
            try
            {
                reader = new ApngReader(FileName);
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
            {
                // Fallback to plain ImageMagick if failed to read file
                new MagickFrameLoader(FileName, Data, Info).Load();
                return;
            }

            using (reader)
            using (var compositor = new FrameCompositor(reader.Width, reader.Height))
            using (
                var decoder = new ParallelFrameDecoder<MagickImage>(
                    reader.Frames.Count,
                    ReadAheadFrames,
                    reader.ReadFrame
                )
            )
            {
                var count = reader.Frames.Count;
                var frameDelays = new int[count];
                for (int i = 0; i < count; i++)
                {
                    var delay = reader.Frames[i].Delay;
                    frameDelays[i] = delay > 0 ? delay : AnimatedImage.DEFAULT_FRAME_DELAY;
                }

                // Show the first frame as soon as possible
                Texture firstFrame;
                try
                {
                    firstFrame = CreateFrame(reader, compositor, decoder, 0);
                }
                catch (Exception ex)
                    when (ex is MagickException or InvalidDataException or EndOfStreamException)
                {
                    decoder.Dispose();
                    new MagickFrameLoader(FileName, Data, Info).Load();
                    return;
                }

                var frames = new Texture[count];
                frames[0] = firstFrame;
                lock (Data.LoadLock)
                {
                    if (Data.CancelLoading)
                    {
                        firstFrame.Dispose();
                        return;
                    }
                    Data.FrameDelays = frameDelays;
                    Data.Frames = frames;
                    Data.FrameCount = count;
                }
                Data.FirstFrameLoaded.Set();

                // Load the rest
                for (int i = 1; i < count; i++)
                {
                    if (Data.CancelLoading)
                        return;

                    Texture texture;
                    try
                    {
                        texture = CreateFrame(reader, compositor, decoder, i);
                    }
                    catch
                    {
                        lock (Data.LoadLock)
                        {
                            if (!Data.CancelLoading)
                            {
                                Data.Frames = frames[..i];
                                Data.FrameCount = i;
                                Data.FullyLoaded = true;
                            }
                        }
                        throw;
                    }

                    lock (Data.LoadLock)
                    {
                        if (Data.CancelLoading)
                        {
                            texture.Dispose();
                            return;
                        }
                        frames[i] = texture;
                    }
                }
                Data.FullyLoaded = true;
            }
        }

        private Texture CreateFrame(
            ApngReader reader,
            FrameCompositor compositor,
            ParallelFrameDecoder<MagickImage> decoder,
            int index
        )
        {
            var info = reader.Frames[index];
            using var partialFrame = decoder.Next();
            if (index == 0)
                Data.DefaultRotation = MagickUtils.GetDefaultRotation(partialFrame);
            var frame = compositor.Add(
                partialFrame,
                info.X,
                info.Y,
                info.DisposeMethod,
                info.Blend
            );

            var texture = new Texture((frame.Width, frame.Height));
            using (var pixels = frame.GetPixelsUnsafe())
            {
                TextureBuilder.UpdateTexture(
                    texture,
                    frame,
                    pixels,
                    0,
                    0,
                    frame.Width,
                    frame.Height
                );
            }
            texture.Smooth = Data.Smooth;

            compositor.DisposeFrame(info.X, info.Y, info.Width, info.Height, info.DisposeMethod);
            return texture;
        }
    }
}
