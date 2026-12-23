using System;
using System.Buffers;
using ImageMagick;

namespace vimage.Loading
{
    /// <summary>
    /// Builds each frame of an animation by drawing it on top of the frames before it.
    /// Works the same as ImageMagick's Coalesce method but without putting every frame into memory at once.
    /// </summary>
    internal sealed class FrameCompositor : IDisposable
    {
        private MagickImage Canvas;
        private MagickImage? Restore;
        private bool IsFirstFrame = true;

        public FrameCompositor(IMagickImage<byte> firstFrame)
        {
            var page = firstFrame.Page;
            var width = page.Width > 0 ? page.Width : firstFrame.Width + (uint)Math.Max(0, page.X);
            var height =
                page.Height > 0 ? page.Height : firstFrame.Height + (uint)Math.Max(0, page.Y);
            Canvas = new MagickImage(MagickColors.Transparent, width, height);
        }

        public FrameCompositor(uint width, uint height)
        {
            Canvas = new MagickImage(MagickColors.Transparent, width, height);
        }

        /// <summary>Draws a new frame and returns the result.</summary>
        public IMagickImage<byte> Add(IMagickImage<byte> frame) =>
            Add(frame, frame.Page.X, frame.Page.Y, frame.GifDisposeMethod, GetBlendOperator(frame));

        /// <summary>Draws a new frame and returns the result.</summary>
        public IMagickImage<byte> Add(
            IMagickImage<byte> frame,
            int x,
            int y,
            GifDisposeMethod disposeMethod,
            CompositeOperator blend
        )
        {
            // Restore canvas (if previous frame's dispose method is "Previous")
            if (Restore is not null)
            {
                Canvas.Dispose();
                Canvas = Restore;
                Restore = null;
            }

            if (disposeMethod == GifDisposeMethod.Previous)
                Restore = (MagickImage)Canvas.Clone();

            Canvas.Composite(
                frame,
                x,
                y,
                IsFirstFrame ? CompositeOperator.Copy : blend,
                Channels.All
            );
            IsFirstFrame = false;
            return Canvas;
        }

        /// <summary>Clears part of the canvas if the frame's dispose method is "Background".</summary>
        public void DisposeFrame(IMagickImage<byte> frame) =>
            DisposeFrame(
                frame.Page.X,
                frame.Page.Y,
                frame.Width,
                frame.Height,
                frame.GifDisposeMethod
            );

        /// <summary>Clears the given area of the canvas if the dispose method is "Background".</summary>
        public void DisposeFrame(
            int x,
            int y,
            uint width,
            uint height,
            GifDisposeMethod disposeMethod
        )
        {
            if (disposeMethod == GifDisposeMethod.Background)
                ClearAlpha(x, y, width, height);
        }

        private static CompositeOperator GetBlendOperator(IMagickImage<byte> frame)
        {
            var webpBlend = frame.GetAttribute("webp:mux-blend");
            if (webpBlend is not null)
            {
                return webpBlend == "AtopBackgroundAlphaBlend"
                    ? CompositeOperator.Over
                    : CompositeOperator.Copy;
            }
            return frame.HasAlpha ? CompositeOperator.Over : CompositeOperator.Copy;
        }

        private void ClearAlpha(int x, int y, uint width, uint height)
        {
            long left = Math.Max(0, x);
            long top = Math.Max(0, y);
            long right = Math.Min(Canvas.Width, x + width);
            long bottom = Math.Min(Canvas.Height, y + height);
            if (right <= left || bottom <= top)
                return;
            var w = (uint)(right - left);
            var h = (uint)(bottom - top);

            using var pixels = Canvas.GetPixelsUnsafe();
            if (pixels.GetChannelIndex(PixelChannel.Alpha) is not uint alpha)
                return;
            var channels = (int)pixels.Channels;

            var source = pixels.GetReadOnlyArea((int)left, (int)top, w, h);
            if (source.IsEmpty)
                return;
            var buffer = ArrayPool<byte>.Shared.Rent(source.Length);
            try
            {
                var area = buffer.AsSpan(0, source.Length);
                source.CopyTo(area);
                for (int i = (int)alpha; i < area.Length; i += channels)
                    area[i] = 0;
                pixels.SetArea((int)left, (int)top, w, h, area);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        public void Dispose()
        {
            Canvas.Dispose();
            Restore?.Dispose();
        }
    }
}
