using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using ImageMagick;
using SFML.Graphics;
using SFML.System;

namespace vimage.Display
{
    public abstract record TextureType
    {
        /// <summary>Rotation from the image's EXIF orientation (0, 90, 180 or 270).</summary>
        public int DefaultRotation { get; init; }
    }

    public record SingleTexture(Texture Texture) : TextureType;

    public record SplitTexture(DisplayObject DisplayObject) : TextureType;

    public readonly record struct LoadedImage(SFML.ObjectBase Image, int DefaultRotation);

    /// <summary>
    /// Graphics Manager.
    /// Loads and stores Textures and AnimatedImageDatas.
    /// </summary>
    internal sealed class Graphics
    {
        private static readonly OrderedDictionary<string, TextureType> Textures = [];
        private static readonly OrderedDictionary<string, AnimatedImageData> AnimatedImageDatas =
        [];

        public static uint MaxTextures = 40;
        public static uint MaxAnimations = 8;
        public static uint TextureMaxSize = Texture.MaximumSize;

        /// <summary>
        /// Loads an image (static or animated) for display.
        /// Cached images are returned without touching the file; new images are probed only once.
        /// </summary>
        public static LoadedImage? LoadImage(string fileName)
        {
            if (TryGetCachedImage(fileName, out var cached))
                return cached;

            var info = Utils.ImageViewerUtils.GetMagickImageInfo(fileName);

            if (Utils.ImageViewerUtils.IsAnimatedImage(fileName, info))
            {
                var data = GetAnimatedImageData(fileName, info);
                if (data is not null)
                    return new LoadedImage(new AnimatedImage(data), data.DefaultRotation);
                // Couldn't load it as an animation? - try loading it as a normal image instead
            }

            TextureType? texture = null;
            try
            {
                texture = GetTexture(fileName, info: info);
            }
            catch (Exception) { }

            return texture is null
                ? null
                : new LoadedImage(ToDisplayable(texture), texture.DefaultRotation);
        }

        private static bool TryGetCachedImage(string fileName, out LoadedImage? result)
        {
            lock (Textures)
            {
                if (TryGetAndMarkUsed(Textures, fileName, out var texture))
                {
                    result = new LoadedImage(ToDisplayable(texture), texture.DefaultRotation);
                    return true;
                }
            }

            AnimatedImageData? data;
            lock (AnimatedImageDatas)
            {
                if (!TryGetAndMarkUsed(AnimatedImageDatas, fileName, out data))
                {
                    result = null;
                    return false;
                }
            }

            result = WaitForFirstFrame(fileName, data)
                ? new LoadedImage(new AnimatedImage(data), data.DefaultRotation)
                : null;
            return true;
        }

        /// <summary>Looks up a cached item and moves it to the end (most recently used).</summary>
        private static bool TryGetAndMarkUsed<T>(
            OrderedDictionary<string, T> cache,
            string fileName,
            [MaybeNullWhen(false)] out T value
        )
        {
            int index = cache.IndexOf(fileName);
            if (index < 0)
            {
                value = default;
                return false;
            }

            value = cache.GetAt(index).Value;
            cache.RemoveAt(index);
            cache.Add(fileName, value);
            return true;
        }

        private static SFML.ObjectBase ToDisplayable(TextureType texture) =>
            texture switch
            {
                SingleTexture tex => new Sprite(tex.Texture),
                SplitTexture split => split.DisplayObject,
                _ => throw new ArgumentOutOfRangeException(nameof(texture)),
            };

        public static TextureType? GetTexture(
            string fileName,
            MagickReadSettings? settings = null,
            bool cache = true,
            MagickImageInfo? info = null
        )
        {
            using var image = GetMagickImage(fileName, settings, info);
            if (image is null)
                return null;

            var rotation = Utils.ImageViewerUtils.GetDefaultRotation(image);

            TextureType output;

            if (image.Width > TextureMaxSize || image.Height > TextureMaxSize)
            {
                // Image is too large -> split it up into multiple textures
                output = new SplitTexture(GetLargeTexture(image, TextureMaxSize))
                {
                    DefaultRotation = rotation,
                };
            }
            else
            {
                using var pixels = image.GetPixelsUnsafe();
                var texture = new Texture((image.Width, image.Height));
                UpdateTexture(texture, image, pixels, 0, 0, image.Width, image.Height);
                output = new SingleTexture(texture) { DefaultRotation = rotation };
            }

            if (!cache)
                return output;

            lock (Textures)
            {
                Textures.Add(fileName, output);
                // Limit amount of textures in memory
                if (Textures.Count > MaxTextures)
                    RemoveTexture();
            }
            return output;
        }

        private static DisplayObject GetLargeTexture(MagickImage image, uint sectionSize)
        {
            var amount = new Vector2u(
                (uint)Math.Ceiling((float)image.Width / sectionSize),
                (uint)Math.Ceiling((float)image.Height / sectionSize)
            );
            var currentSize = new Vector2u(image.Width, image.Height);
            var pos = new Vector2u();

            var largeTexture = new DisplayObject();

            using var pixels = image.GetPixelsUnsafe();

            for (int iy = 0; iy < amount.Y; iy++)
            {
                var h = Math.Min(currentSize.Y, sectionSize);
                currentSize.Y -= h;
                currentSize.X = image.Width;

                for (int ix = 0; ix < amount.X; ix++)
                {
                    var w = Math.Min(currentSize.X, sectionSize);
                    currentSize.X -= w;

                    var texture = new Texture((w, h));
                    UpdateTexture(texture, image, pixels, (int)pos.X, (int)pos.Y, w, h);
                    var sprite = new Sprite(texture) { Position = new Vector2f(pos.X, pos.Y) };
                    largeTexture.AddChild(sprite);
                    pos.X += w;
                }
                pos.Y += h;
                pos.X = 0;
            }

            largeTexture.Texture.Size = new Vector2u(image.Width, image.Height);
            return largeTexture;
        }

        private const int UploadStripBytes = 4 * 1024 * 1024;

        /// <summary>
        /// Updates a texture (from 0,0) with an area of an image, as RGBA.
        /// Converts and uploads it in strips of rows through a pooled buffer, instead of copying the whole image into a new array.
        /// </summary>
        public static void UpdateTexture(
            Texture texture,
            IMagickImage<byte> image,
            IPixelCollection<byte> pixels,
            int x,
            int y,
            uint width,
            uint height
        )
        {
            if (width == 0 || height == 0)
                return;

            if (!TryGetRgbaChannelIndexes(image, pixels, out var channels))
            {
                // Uncommon layouts (ie: grayscale or CMYK) - fallback to using ImageMagick ToByteArray
                texture.Update(pixels.ToByteArray(x, y, width, height, PixelMapping.RGBA)!);
                return;
            }

            var rowBytes = (int)width * 4;
            var stripRows = (uint)Math.Clamp(UploadStripBytes / rowBytes, 1, (int)height);
            var buffer = ArrayPool<byte>.Shared.Rent(rowBytes * (int)stripRows);
            try
            {
                for (uint row = 0; row < height; row += stripRows)
                {
                    var rows = Math.Min(stripRows, height - row);
                    var source = pixels.GetReadOnlyArea(x, y + (int)row, width, rows);
                    CopyToRgba(source, buffer.AsSpan(0, rowBytes * (int)rows), channels);
                    texture.Update(buffer, new Vector2u(width, rows), new Vector2u(0, row));
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private readonly record struct RgbaChannelIndexes(
            int Count,
            int Red,
            int Green,
            int Blue,
            int Alpha
        );

        private static bool TryGetRgbaChannelIndexes(
            IMagickImage<byte> image,
            IPixelCollection<byte> pixels,
            out RgbaChannelIndexes channels
        )
        {
            channels = default;
            if (image.ColorSpace != ColorSpace.sRGB && image.ColorSpace != ColorSpace.RGB)
                return false;

            var red = pixels.GetChannelIndex(PixelChannel.Red);
            var green = pixels.GetChannelIndex(PixelChannel.Green);
            var blue = pixels.GetChannelIndex(PixelChannel.Blue);
            if (
                red is null
                || green is null
                || blue is null
                || red == green
                || green == blue
                || red == blue
            )
                return false;

            var alpha = image.HasAlpha ? pixels.GetChannelIndex(PixelChannel.Alpha) : null;
            channels = new RgbaChannelIndexes(
                (int)pixels.Channels,
                (int)red,
                (int)green,
                (int)blue,
                alpha is null ? -1 : (int)alpha
            );
            return true;
        }

        private static void CopyToRgba(
            ReadOnlySpan<byte> source,
            Span<byte> destination,
            RgbaChannelIndexes channels
        )
        {
            if (channels is { Count: 4, Red: 0, Green: 1, Blue: 2, Alpha: 3 })
            {
                source[..destination.Length].CopyTo(destination);
                return;
            }

            int count = channels.Count;
            for (int s = 0, d = 0; d < destination.Length; s += count, d += 4)
            {
                destination[d] = source[s + channels.Red];
                destination[d + 1] = source[s + channels.Green];
                destination[d + 2] = source[s + channels.Blue];
                destination[d + 3] =
                    channels.Alpha < 0 ? byte.MaxValue : source[s + channels.Alpha];
            }
        }

        /// <summary>Loads an image into memory but doesn't set it as the displayed image.</summary>
        public static bool PreloadImage(string fileName)
        {
            if (!File.Exists(fileName))
                return false;

            lock (Textures)
            {
                if (Textures.ContainsKey(fileName))
                    return true;
            }
            lock (AnimatedImageDatas)
            {
                if (AnimatedImageDatas.ContainsKey(fileName))
                    return true;
            }

            try
            {
                var info = Utils.ImageViewerUtils.GetMagickImageInfo(fileName);
                if (
                    Utils.ImageViewerUtils.IsAnimatedImage(fileName, info)
                    && GetAnimatedImageData(fileName, info) is not null
                )
                    return true;

                // Not animated (or couldn't be loaded as an animation) - load as a normal image
                return GetTexture(fileName, info: info) is not null;
            }
            catch (Exception)
            {
                // Skip errors when preloading (corrupt/unsupported images)
                return false;
            }
        }

        public static MagickImage? GetMagickImage(
            string fileName,
            MagickReadSettings? settings = null,
            MagickImageInfo? info = null
        )
        {
            info ??= Utils.ImageViewerUtils.GetMagickImageInfo(fileName);
            if (info is not null && info.Format == MagickFormat.Ico)
                return GetMagickImageIco(fileName);

            var image = settings is null
                ? new MagickImage(
                    fileName,
                    Utils.ImageViewerUtils.GetDefaultMagickReadSettings(s =>
                        s.BackgroundColor = MagickColors.None
                    )
                )
                : new MagickImage(fileName, settings);
            if (image is null)
                return null;
            image.Format = MagickFormat.Rgba;
            return image;
        }

        /// <summary>Gets the highest resolution image in the .ico</summary>
        private static MagickImage? GetMagickImageIco(string fileName)
        {
            using var images = new MagickImageCollection(fileName);
            var best = images.OrderByDescending(i => i.Width * i.Height).First();
            return new MagickImage(best);
        }

        /// <summary>
        /// Gets (or starts loading) the frames of an animated image (ie: animated gif).
        /// Returns once the first frame is available, or null if it couldn't be loaded.
        /// </summary>
        /// <param name="info">Already-read file info, to avoid reading the file header again.</param>
        public static AnimatedImageData? GetAnimatedImageData(
            string fileName,
            MagickImageInfo? info
        )
        {
            AnimatedImageData? data;
            lock (AnimatedImageDatas)
            {
                if (!TryGetAndMarkUsed(AnimatedImageDatas, fileName, out data))
                {
                    data = new AnimatedImageData
                    {
                        DefaultRotation = Utils.ImageViewerUtils.GetDefaultRotationFromEXIF(
                            fileName
                        ),
                    };

                    // Store AnimatedImageData
                    AnimatedImageDatas.Add(fileName, data);

                    // Limit amount of animations in memory
                    if (AnimatedImageDatas.Count > MaxAnimations)
                        RemoveAnimatedImage();

                    StartLoadingFrames(fileName, data, info);
                }
            }

            // Wait outside the lock so other images can still be loaded/preloaded
            return WaitForFirstFrame(fileName, data) ? data : null;
        }

        private static void StartLoadingFrames(
            string fileName,
            AnimatedImageData data,
            MagickImageInfo? info
        )
        {
            ThreadStart loadFrames =
                info is not null && info.Format == MagickFormat.Gif
                    // Use System.Drawing (faster)
                    ? new LoadingAnimatedImage(fileName, data).LoadFrames
                    // Use ImageMagick
                    : new LoadingAnimatedImageFromMagick(fileName, data, info).LoadFrames;

            var loadFramesThread = new Thread(loadFrames)
            {
                Name = "AnimationLoadThread - " + fileName,
                IsBackground = true,
            };
            loadFramesThread.Start();
        }

        /// <summary>
        /// Blocks until the first frame has loaded (or loading has failed).
        /// If it failed the data is removed from the cache so it can be retried later.
        /// </summary>
        private static bool WaitForFirstFrame(string fileName, AnimatedImageData data)
        {
            data.FirstFrameLoaded.Wait();

            if (data.Frames.Length > 0 && data.Frames[0] is not null)
                return true;

            lock (AnimatedImageDatas)
            {
                int index = AnimatedImageDatas.IndexOf(fileName);
                if (index >= 0 && ReferenceEquals(AnimatedImageDatas.GetAt(index).Value, data))
                    RemoveAnimatedImage(index);
            }
            return false;
        }

        /// <summary>
        /// Clears all images/textures from memory (except the currently viewed image).
        /// Called from `-clearMemory` command or by using reset image with `ClearMemoryOnResetImage` enabled.
        /// </summary>
        /// <param name="image">The currently viewed image.</param>
        /// <param name="file">The currently viewed image filepath.</param>
        public static void ClearMemory(object? image, string file = "")
        {
            bool isAnimated = image is AnimatedImage;

            // Remove all AnimatedImages (except the current image)
            lock (AnimatedImageDatas)
            {
                for (int i = AnimatedImageDatas.Count - 1; i >= 0; i--)
                {
                    if (!isAnimated || AnimatedImageDatas.GetAt(i).Key != file)
                        RemoveAnimatedImage(i);
                }
            }

            // Remove all Textures (except the one being used by the current image)
            lock (Textures)
            {
                for (int i = Textures.Count - 1; i >= 0; i--)
                {
                    if (isAnimated || Textures.GetAt(i).Key != file)
                        RemoveTexture(i);
                }
            }

            // Force garbage collection
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced);
            GC.WaitForPendingFinalizers();
        }

        public static void RemoveTexture(int index = 0)
        {
            var (_, texture) = Textures.GetAt(index);

            if (texture is SplitTexture splitTexture)
            {
                List<Sprite> sprites = [];
                for (int i = splitTexture.DisplayObject.NumChildren - 1; i >= 0; i--)
                {
                    var child = splitTexture.DisplayObject.GetChildAt(i);
                    if (child is not Sprite sprite)
                        continue;
                    sprites.Add(sprite);
                }
                splitTexture.DisplayObject.Clear();
                splitTexture.DisplayObject.Dispose();
                foreach (var sprite in sprites)
                {
                    sprite.Texture.Dispose();
                    sprite.Dispose();
                }
            }
            else if (texture is SingleTexture singleTexture)
            {
                singleTexture.Texture.Dispose();
            }
            Textures.RemoveAt(index);
        }

        public static void RemoveAnimatedImage(int index = 0)
        {
            var (_, data) = AnimatedImageDatas.GetAt(index);
            if (data != null)
            {
                lock (data.LoadLock)
                {
                    data.CancelLoading = true;
                    for (int i = 0; i < data.Frames.Length; i++)
                        data.Frames[i]?.Dispose();
                }
            }
            AnimatedImageDatas.RemoveAt(index);
        }

        public static void RemoveFileFromMemory(string fileName)
        {
            var index = Textures.IndexOf(fileName);
            if (index != -1)
            {
                RemoveTexture(index);
                return;
            }
            index = AnimatedImageDatas.IndexOf(fileName);
            if (index != -1)
                RemoveAnimatedImage(index);
        }

        /// <summary>Runs the frame loading on another thread and catches any errors.</summary>
        internal static void RunFrameLoader(AnimatedImageData data, Action load)
        {
            try
            {
                load();
            }
            catch (Exception ex)
            {
                Sentry.SentrySdk.CaptureException(ex);
            }
            finally
            {
                // Stop waiting for the first frame (ie: if it failed before loading it)
                data.FirstFrameLoaded.Set();
            }
        }
    }

    internal sealed class LoadingAnimatedImageFromMagick(
        string fileName,
        AnimatedImageData data,
        MagickImageInfo? info
    )
    {
        private readonly string FileName = fileName;
        private readonly AnimatedImageData Data = data;
        private readonly MagickImageInfo? Info = info;

        public void LoadFrames() => Graphics.RunFrameLoader(Data, Load);

        private void Load()
        {
            var settings = new MagickReadSettings { };

            if (
                Info is not null
                && (Info.Format == MagickFormat.APng || Info.Format == MagickFormat.Png)
            )
                settings.Format = MagickFormat.APng;

            // Load first frame (so it can be shown as soon as possible)
            var firstFrame = ReadFrame(0, settings.Format, out var firstFrameDelay);
            Data.FrameDelays = [firstFrameDelay];
            Data.Frames = [firstFrame];
            Data.FrameCount = 1;
            Data.FirstFrameLoaded.Set();

            // Process the rest
            using var collection = new MagickImageCollection(FileName, settings);
            collection.Coalesce(); // TODO: Find alternative that doesn't use as much resources

            var frames = new Texture[collection.Count];
            var frameDelays = new int[collection.Count];
            for (int i = 0; i < collection.Count; i++)
            {
                if (Data.CancelLoading)
                {
                    DisposeFrames(frames, firstFrame);
                    return;
                }

                using var frame = collection[i];
                frameDelays[i] = GetFrameDelay(frame);
                using var pixels = frame.GetPixelsUnsafe();

                // Update the first frame that's already being shown instead of making a new texture
                if (i == 0)
                {
                    lock (Data.LoadLock)
                    {
                        if (Data.CancelLoading)
                            return;

                        if (firstFrame.Size.X != frame.Width || firstFrame.Size.Y != frame.Height)
                        {
                            // Resize first frame place if needed (coalescing can change the size of frames)
                            firstFrame.Resize(new Vector2u(frame.Width, frame.Height));
                        }
                        Graphics.UpdateTexture(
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
                    continue;
                }

                frames[i] = CreateTexture(frame, pixels);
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

        private Texture ReadFrame(int index, MagickFormat? format, out int delay)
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
            Graphics.UpdateTexture(texture, frame, pixels, 0, 0, frame.Width, frame.Height);
            texture.Smooth = Data.Smooth;
            if (Data.Mipmap)
                texture.GenerateMipmap();
            return texture;
        }

        /// <summary>Disposes frames that were loaded but never got shown (the first frame gets disposed with the AnimatedImageData).</summary>
        private static void DisposeFrames(Texture?[] frames, Texture firstFrame)
        {
            foreach (var texture in frames)
            {
                if (texture is not null && !ReferenceEquals(texture, firstFrame))
                    texture.Dispose();
            }
        }
    }

    internal sealed class LoadingAnimatedImage(string fileName, AnimatedImageData data)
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
