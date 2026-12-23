using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace vimage.Loading
{
    internal enum GifDisposal
    {
        None,
        Background,
        Previous,
    }

    /// <summary>Animated GIF frame</summary>
    internal sealed class GifFrame
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public bool Interlaced;

        /// <summary>Delay in milliseconds.</summary>
        public int Delay;
        public GifDisposal Disposal;

        /// <summary>Colours as RGBA</summary>
        public uint[] Palette = [];
        public int TransparentIndex = -1;

        public int MinCodeSize;

        public long DataStart;
        public int DataLength;
    }

    /// <summary>Reads animated GIFs one frame at a time using the GIF89a format spec.</summary>
    internal sealed class GifReader : IDisposable
    {
        private const int MaxCodes = 4096;

        private readonly FileStream Stream;

        /// <summary>For positional reads to make decoding thread safe.</summary>
        private readonly SafeFileHandle Handle;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public readonly List<GifFrame> Frames = [];

        public GifReader(string fileName)
        {
            Stream = new FileStream(
                fileName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 64 * 1024
            );
            try
            {
                ReadBlocks();
                if (Frames.Count == 0)
                    throw new InvalidDataException("GIF has no frames");
                Handle = Stream.SafeFileHandle;
            }
            catch
            {
                Stream.Dispose();
                throw;
            }
        }

        /// <summary>Finds every frame in the file (without decoding them).</summary>
        private void ReadBlocks()
        {
            Span<byte> header = stackalloc byte[13];
            Stream.ReadExactly(header);
            if (!header[..6].SequenceEqual("GIF87a"u8) && !header[..6].SequenceEqual("GIF89a"u8))
                throw new InvalidDataException("Not a GIF file");

            Width = header[6] | (header[7] << 8);
            Height = header[8] | (header[9] << 8);
            var globalPalette =
                (header[10] & 0x80) != 0 ? ReadPalette(2 << (header[10] & 0x07)) : null;

            int delay = 0;
            int transparentIndex = -1;
            var disposal = GifDisposal.None;

            Span<byte> block = stackalloc byte[9];
            try
            {
                while (true)
                {
                    int introducer = Stream.ReadByte();
                    if (introducer == 0x2C)
                    {
                        // Image descriptor (a frame)
                        var descriptor = block[..9];
                        Stream.ReadExactly(descriptor);
                        int flags = descriptor[8];
                        var palette =
                            (flags & 0x80) != 0
                                ? ReadPalette(2 << (flags & 0x07))
                                : globalPalette
                                    ?? throw new InvalidDataException(
                                        "GIF frame has no colour table"
                                    );

                        int minCodeSize = Stream.ReadByte();
                        if (minCodeSize < 0)
                            throw new EndOfStreamException();
                        if (minCodeSize is < 1 or > 11)
                            throw new InvalidDataException(
                                $"Invalid GIF LZW code size {minCodeSize}"
                            );

                        var frame = new GifFrame
                        {
                            X = descriptor[0] | (descriptor[1] << 8),
                            Y = descriptor[2] | (descriptor[3] << 8),
                            Width = descriptor[4] | (descriptor[5] << 8),
                            Height = descriptor[6] | (descriptor[7] << 8),
                            Interlaced = (flags & 0x40) != 0,
                            Delay = delay,
                            Disposal = disposal,
                            TransparentIndex = transparentIndex,
                            Palette = palette,
                            MinCodeSize = minCodeSize,
                            DataStart = Stream.Position,
                        };
                        bool complete = SkipSubBlocks();
                        frame.DataLength = (int)(Stream.Position - frame.DataStart);
                        if (frame.Width > 0 && frame.Height > 0)
                            Frames.Add(frame);
                        if (!complete)
                            break; // File is cut off

                        delay = 0;
                        transparentIndex = -1;
                        disposal = GifDisposal.None;
                    }
                    else if (introducer == 0x21)
                    {
                        // Extension
                        int label = Stream.ReadByte();
                        if (label == 0xF9)
                        {
                            var control = block[..5];
                            Stream.ReadExactly(control);
                            int flags = control[1];
                            disposal = ((flags >> 2) & 0x07) switch
                            {
                                2 => GifDisposal.Background,
                                3 => GifDisposal.Previous,
                                _ => GifDisposal.None,
                            };
                            delay = (control[2] | (control[3] << 8)) * 10;
                            transparentIndex = (flags & 0x01) != 0 ? control[4] : -1;
                            Stream.Position += Math.Max(0, control[0] - 4);
                        }
                        if (!SkipSubBlocks())
                            break;
                    }
                    else
                    {
                        break;
                    }
                }
            }
            catch (EndOfStreamException) when (Frames.Count > 0)
            {
                // File is cut off
            }

            // Get size from frames if it wasn't in the header
            if (Width == 0 || Height == 0)
            {
                foreach (var frame in Frames)
                {
                    Width = Math.Max(Width, frame.X + frame.Width);
                    Height = Math.Max(Height, frame.Y + frame.Height);
                }
            }

            // Make sure the buffers aren't too large
            if (!FitsInArray(Width, Height) || Frames.Exists(f => !FitsInArray(f.Width, f.Height)))
                throw new InvalidDataException("GIF is too large");
        }

        private static bool FitsInArray(int width, int height) =>
            (long)width * height * 4 <= Array.MaxLength;

        private uint[] ReadPalette(int count)
        {
            Span<byte> rgb = stackalloc byte[256 * 3];
            rgb = rgb[..(count * 3)];
            Stream.ReadExactly(rgb);

            var palette = new uint[256];
            Array.Fill(palette, 0xFF000000u);
            for (int i = 0; i < count; i++)
                palette[i] =
                    rgb[i * 3]
                    | (uint)rgb[i * 3 + 1] << 8
                    | (uint)rgb[i * 3 + 2] << 16
                    | 0xFF000000u;
            return palette;
        }

        private bool SkipSubBlocks()
        {
            while (true)
            {
                int length = Stream.ReadByte();
                if (length < 0)
                    return false;
                if (length == 0)
                    return true;
                if (Stream.Position + length > Stream.Length)
                {
                    Stream.Position = Stream.Length;
                    return false;
                }
                Stream.Position += length;
            }
        }

        /// <summary>
        /// Decodes a frame into palette indices (thread safe).
        /// Broken or cut off image data decodes as much as it can (the rest of the frame is left undrawn).
        /// </summary>
        public GifIndices DecodeFrame(int index)
        {
            var frame = Frames[index];
            var data = ArrayPool<byte>.Shared.Rent(Math.Max(1, frame.DataLength));
            var indices = new GifIndices(frame.Width * frame.Height);
            try
            {
                int read = ReadData(data.AsSpan(0, frame.DataLength), frame.DataStart);
                int length = JoinSubBlocks(data.AsSpan(0, read));
                indices.Count = Decompress(data.AsSpan(0, length), frame.MinCodeSize, indices.Span);
                return indices;
            }
            catch
            {
                indices.Dispose();
                throw;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(data);
            }
        }

        private int ReadData(Span<byte> buffer, long offset)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                var read = RandomAccess.Read(Handle, buffer[total..], offset + total);
                if (read == 0)
                    break;
                total += read;
            }
            return total;
        }

        private static int JoinSubBlocks(Span<byte> blocks)
        {
            int read = 0;
            int written = 0;
            while (read < blocks.Length)
            {
                int length = Math.Min(blocks[read++], blocks.Length - read);
                if (length == 0)
                    break;
                blocks.Slice(read, length).CopyTo(blocks[written..]);
                read += length;
                written += length;
            }
            return written;
        }

        /// <summary>Decompresses GIF LZW data into output. Returns the amount of pixels decoded.</summary>
        private static int Decompress(ReadOnlySpan<byte> data, int minCodeSize, Span<byte> output)
        {
            Span<int> start = stackalloc int[MaxCodes];
            Span<ushort> length = stackalloc ushort[MaxCodes];

            int clear = 1 << minCodeSize;
            int end = clear + 1;
            int codeSize = minCodeSize + 1;
            int codeMask = (1 << codeSize) - 1;
            int next = clear + 2;

            int previousStart = 0;
            int previousLength = 0;

            ulong bits = 0;
            int bitCount = 0;
            int position = 0;
            int written = 0;

            while (written < output.Length)
            {
                while (bitCount < codeSize)
                {
                    if (position >= data.Length)
                        return written;
                    bits |= (ulong)data[position++] << bitCount;
                    bitCount += 8;
                }
                int code = (int)bits & codeMask;
                bits >>= codeSize;
                bitCount -= codeSize;

                if (code == clear)
                {
                    codeSize = minCodeSize + 1;
                    codeMask = (1 << codeSize) - 1;
                    next = clear + 2;
                    previousLength = 0;
                    continue;
                }
                if (code == end)
                    return written;

                if (previousLength == 0)
                {
                    if (code >= clear)
                        return written;
                }
                else
                {
                    if (code > next)
                        return written;

                    if (next < MaxCodes)
                    {
                        start[next] = previousStart;
                        length[next] = (ushort)(previousLength + 1);
                        next++;
                        if (next == 1 << codeSize && codeSize < 12)
                        {
                            codeSize++;
                            codeMask = (1 << codeSize) - 1;
                        }
                    }
                }

                previousStart = written;
                if (code < clear)
                {
                    output[written++] = (byte)code;
                    previousLength = 1;
                }
                else
                {
                    int source = start[code];
                    previousLength = length[code];
                    int copyEnd = Math.Min(written + previousLength, output.Length);
                    while (written < copyEnd)
                        output[written++] = output[source++];
                }
            }
            return written;
        }

        public void Dispose() => Stream.Dispose();
    }

    /// <summary>A decoded frame's palette indices.</summary>
    internal sealed class GifIndices(int size) : IDisposable
    {
        private byte[]? Buffer = ArrayPool<byte>.Shared.Rent(Math.Max(1, size));
        private readonly int Size = size;
        public int Count;

        public Span<byte> Span => Buffer.AsSpan(0, Size);

        public void Dispose()
        {
            if (Buffer is null)
                return;
            ArrayPool<byte>.Shared.Return(Buffer);
            Buffer = null;
        }
    }

    /// <summary>
    /// Builds each frame of a GIF by drawing it on top of the frames before it.
    /// Like <see cref="FrameCompositor"/>, but draws <see cref="GifReader"/>'s decoded colour indices straight into an RGBA buffer, which is much faster than going through ImageMagick.
    /// </summary>
    internal sealed class GifCompositor(int width, int height)
    {
        private readonly int Width = width;
        private readonly int Height = height;

        /// <summary>The composed image as RGBA bytes.</summary>
        public readonly byte[] Canvas = new byte[width * height * 4];

        private uint[]? Saved;
        private GifFrame? LastFrame;

        public void Draw(GifFrame frame, GifIndices indices)
        {
            var canvas = MemoryMarshal.Cast<byte, uint>(Canvas.AsSpan());

            // Dispose of the last frame
            if (LastFrame is { } last)
            {
                if (last.Disposal == GifDisposal.Background)
                    ClearArea(canvas, last);
                else if (last.Disposal == GifDisposal.Previous && Saved is not null)
                    RestoreArea(canvas, last);
            }
            if (frame.Disposal == GifDisposal.Previous)
                SaveArea(canvas, frame);
            LastFrame = frame;

            var source = indices.Span[..indices.Count];
            var palette = frame.Palette;
            int transparent = frame.TransparentIndex;
            int skip = Math.Max(0, -frame.X);
            int width = Math.Min(Width, frame.X + frame.Width) - (frame.X + skip);
            if (width <= 0)
                return;

            for (int i = 0, rowStart = 0; rowStart < source.Length; i++, rowStart += frame.Width)
            {
                int y = frame.Y + (frame.Interlaced ? InterlacedRow(i, frame.Height) : i);
                if (y < 0 || y >= Height)
                    continue;

                var row = source[rowStart..];
                if (row.Length <= skip)
                    break;
                var rowIndices = row.Slice(skip, Math.Min(width, row.Length - skip));
                var destination = canvas.Slice(y * Width + frame.X + skip, rowIndices.Length);
                if (transparent < 0)
                {
                    for (int x = 0; x < rowIndices.Length; x++)
                        destination[x] = palette[rowIndices[x]];
                }
                else
                {
                    for (int x = 0; x < rowIndices.Length; x++)
                    {
                        int colour = rowIndices[x];
                        if (colour != transparent)
                            destination[x] = palette[colour];
                    }
                }
            }
        }

        private (int Left, int Top, int Width, int Height) Clip(GifFrame frame)
        {
            int left = Math.Max(0, frame.X);
            int top = Math.Max(0, frame.Y);
            int width = Math.Min(Width, frame.X + frame.Width) - left;
            int height = Math.Min(Height, frame.Y + frame.Height) - top;
            return width > 0 && height > 0 ? (left, top, width, height) : (0, 0, 0, 0);
        }

        private void ClearArea(Span<uint> canvas, GifFrame frame)
        {
            var (left, top, width, height) = Clip(frame);
            for (int y = top; y < top + height; y++)
                canvas.Slice(y * Width + left, width).Clear();
        }

        private void SaveArea(ReadOnlySpan<uint> canvas, GifFrame frame)
        {
            var (left, top, width, height) = Clip(frame);
            if (Saved is null || Saved.Length < width * height)
                Saved = new uint[width * height];
            if (width == Width)
            {
                canvas.Slice(top * Width, width * height).CopyTo(Saved);
                return;
            }
            for (int row = 0; row < height; row++)
                canvas.Slice((top + row) * Width + left, width).CopyTo(Saved.AsSpan(row * width));
        }

        private void RestoreArea(Span<uint> canvas, GifFrame frame)
        {
            var (left, top, width, height) = Clip(frame);
            if (width == Width)
            {
                Saved.AsSpan(0, width * height).CopyTo(canvas[(top * Width)..]);
                return;
            }
            for (int row = 0; row < height; row++)
                Saved.AsSpan(row * width, width).CopyTo(canvas.Slice((top + row) * Width + left));
        }

        private static int InterlacedRow(int i, int height)
        {
            int pass1 = (height + 7) / 8;
            if (i < pass1)
                return i * 8;
            i -= pass1;
            int pass2 = (height + 3) / 8;
            if (i < pass2)
                return i * 8 + 4;
            i -= pass2;
            int pass3 = (height + 1) / 4;
            if (i < pass3)
                return i * 4 + 2;
            i -= pass3;
            return i * 2 + 1;
        }
    }
}
