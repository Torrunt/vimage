using System;
using System.Buffers;
using ImageMagick;
using SFML.Graphics;
using SFML.System;
using vimage.Display;

namespace vimage.Loading
{
    /// <summary>Creates and updates SFML textures.</summary>
    internal static class TextureBuilder
    {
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

        /// <summary>Splits an image that's too large for a single texture into multiple textures.</summary>
        public static DisplayObject GetLargeTexture(MagickImage image, uint sectionSize)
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
    }
}
