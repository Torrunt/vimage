using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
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
            using (var readAhead = new FrameReadAhead(reader, ReadAheadFrames))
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
                    firstFrame = CreateFrame(reader, compositor, readAhead, 0);
                }
                catch (Exception ex)
                    when (ex is MagickException or InvalidDataException or EndOfStreamException)
                {
                    readAhead.Dispose();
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
                        texture = CreateFrame(reader, compositor, readAhead, i);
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
            FrameReadAhead readAhead,
            int index
        )
        {
            var info = reader.Frames[index];
            using var partialFrame = readAhead.Next();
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
            if (Data.Mipmap)
                texture.GenerateMipmap();

            compositor.DisposeFrame(info.X, info.Y, info.Width, info.Height, info.DisposeMethod);
            return texture;
        }

        /// <summary>Decodes frames in another thread.</summary>
        private sealed class FrameReadAhead(ApngReader reader, int maxPending) : IDisposable
        {
            private readonly Queue<Task<MagickImage>> Pending = new();
            private int NextIndex;

            /// <summary>Get the next frame.</summary>
            public MagickImage Next()
            {
                StartReading();
                var next = Pending.Dequeue();
                // Keep the other threads busy while this frame is being used
                StartReading();
                return next.GetAwaiter().GetResult();
            }

            private void StartReading()
            {
                while (Pending.Count < maxPending && NextIndex < reader.Frames.Count)
                {
                    var index = NextIndex++;
                    Pending.Enqueue(Task.Run(() => reader.ReadFrame(index)));
                }
            }

            /// <summary>Waits for any frames still being decoded and disposes them.</summary>
            public void Dispose()
            {
                while (Pending.TryDequeue(out var task))
                {
                    try
                    {
                        task.GetAwaiter().GetResult().Dispose();
                    }
                    catch
                    {
                        // Frame isn't needed anymore
                    }
                }
            }
        }
    }
}
