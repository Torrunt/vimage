using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ImageMagick;
using SFML.Graphics;
using vimage.Display;

namespace vimage.Loading
{
    /// <summary>
    /// Graphics Manager.
    /// Loads and stores Textures and AnimatedImageDatas.
    /// </summary>
    internal sealed class Graphics
    {
        private static readonly OrderedDictionary<string, TextureType> Textures = [];
        private static readonly OrderedDictionary<string, AnimatedImageData> AnimatedImageDatas =
        [];

        /// <summary>Textures being preloaded in the background.</summary>
        private static readonly Dictionary<string, Task<TextureType?>> PendingTextures = [];

        public static uint MaxTextures = 40;
        public static uint MaxAnimations = 8;
        public static uint TextureMaxSize = Texture.MaximumSize;
        public static bool Mipmap = true;

        /// <summary>
        /// Loads an image (static or animated) for display.
        /// Cached images are returned without touching the file; new images are probed only once.
        /// </summary>
        public static LoadedImage? LoadImage(string fileName, MagickImageInfo? info = null)
        {
            if (TryGetCachedImage(fileName, out var cached))
                return cached;

            info ??= MagickUtils.GetMagickImageInfo(fileName);

            if (MagickUtils.IsAnimatedImage(fileName, info))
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
            Task<TextureType?>? pending;
            lock (Textures)
            {
                if (TryGetAndMarkUsed(Textures, fileName, out var texture))
                {
                    result = new LoadedImage(ToDisplayable(texture), texture.DefaultRotation);
                    return true;
                }
                _ = PendingTextures.TryGetValue(fileName, out pending);
            }

            // Being preloaded - wait for it instead of reading the file again
            if (pending is not null)
            {
                var texture = pending.GetAwaiter().GetResult();
                result = texture is null
                    ? null // failed to load
                    : new LoadedImage(ToDisplayable(texture), texture.DefaultRotation);
                return true;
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
                SingleTexture tex => new Sprite(WithMipmap(tex)),
                SplitTexture split => split.DisplayObject,
                _ => throw new ArgumentOutOfRangeException(nameof(texture)),
            };

        private static Texture WithMipmap(SingleTexture texture)
        {
            if (Mipmap)
                texture.EnsureMipmap();
            return texture.Texture;
        }

        public static TextureType? GetTexture(
            string fileName,
            MagickReadSettings? settings = null,
            bool cache = true,
            MagickImageInfo? info = null
        )
        {
            var texture = cache
                ? GetCachedTexture(fileName, settings, info)
                : CreateTexture(fileName, settings, info);
            if (texture is SingleTexture single)
                WithMipmap(single);
            return texture;
        }

        private static TextureType? GetCachedTexture(
            string fileName,
            MagickReadSettings? settings,
            MagickImageInfo? info
        )
        {
            Task<TextureType?>? pending;
            TaskCompletionSource<TextureType?>? load = null;
            lock (Textures)
            {
                if (TryGetAndMarkUsed(Textures, fileName, out var cached))
                    return cached;
                if (!PendingTextures.TryGetValue(fileName, out pending))
                {
                    load = new TaskCompletionSource<TextureType?>(
                        TaskCreationOptions.RunContinuationsAsynchronously
                    );
                    PendingTextures.Add(fileName, load.Task);
                }
            }
            if (pending is not null)
                return pending.GetAwaiter().GetResult();

            TextureType? output = null;
            try
            {
                output = CreateTexture(fileName, settings, info);
            }
            finally
            {
                lock (Textures)
                {
                    PendingTextures.Remove(fileName);
                    if (output is not null)
                    {
                        Textures.Add(fileName, output);
                        // Limit amount of textures in memory
                        if (Textures.Count > MaxTextures)
                            RemoveTexture();
                    }
                }
                load!.SetResult(output); // null if failed
            }
            return output;
        }

        private static TextureType? CreateTexture(
            string fileName,
            MagickReadSettings? settings,
            MagickImageInfo? info
        )
        {
            using var image = MagickUtils.GetMagickImage(fileName, settings, info);
            if (image is null)
                return null;

            var rotation = MagickUtils.GetDefaultRotation(image);

            TextureType output;

            if (image.Width > TextureMaxSize || image.Height > TextureMaxSize)
            {
                // Image is too large -> split it up into multiple textures
                output = new SplitTexture(TextureBuilder.GetLargeTexture(image, TextureMaxSize))
                {
                    DefaultRotation = rotation,
                };
            }
            else
            {
                using var pixels = image.GetPixelsUnsafe();
                var texture = new Texture((image.Width, image.Height));
                TextureBuilder.UpdateTexture(
                    texture,
                    image,
                    pixels,
                    0,
                    0,
                    image.Width,
                    image.Height
                );
                output = new SingleTexture(texture) { DefaultRotation = rotation };
            }

            return output;
        }

        /// <summary>Loads an image into memory but doesn't set it as the displayed image (thread safe).</summary>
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
                var info = MagickUtils.GetMagickImageInfo(fileName);
                if (
                    MagickUtils.IsAnimatedImage(fileName, info)
                    && GetAnimatedImageData(fileName, info) is not null
                )
                    return true;

                // Not animated (or couldn't be loaded as an animation) - load as a normal image
                return GetCachedTexture(fileName, null, info) is not null;
            }
            catch (Exception)
            {
                // Skip errors when preloading (corrupt/unsupported images)
                return false;
            }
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
                    data = new AnimatedImageData { Mipmap = Mipmap };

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
            ThreadStart loadFrames = info?.Format switch
            {
                // Use System.Drawing (faster)
                MagickFormat.Gif => new GifFrameLoader(fileName, data).LoadFrames,
                // Use custom Apng loader
                // (faster than plain ImageMagick and avoids its use of ffmpeg which the user might not have installed)
                MagickFormat.Png or MagickFormat.APng => new ApngFrameLoader(
                    fileName,
                    data,
                    info
                ).LoadFrames,
                // Use ImageMagick
                _ => new MagickFrameLoader(fileName, data, info).LoadFrames,
            };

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
            lock (Textures)
            {
                var index = Textures.IndexOf(fileName);
                if (index != -1)
                {
                    RemoveTexture(index);
                    return;
                }
            }
            lock (AnimatedImageDatas)
            {
                var index = AnimatedImageDatas.IndexOf(fileName);
                if (index != -1)
                    RemoveAnimatedImage(index);
            }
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
}
