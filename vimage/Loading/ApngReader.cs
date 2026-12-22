using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ImageMagick;
using Microsoft.Win32.SafeHandles;

namespace vimage.Loading
{
    /// <summary>Animated PNG frame (described by its fcTL chunk)</summary>
    internal sealed class ApngFrame
    {
        public uint Width;
        public uint Height;
        public int X;
        public int Y;

        /// <summary>Delay in milliseconds.</summary>
        public int Delay;
        public GifDisposeMethod DisposeMethod;
        public CompositeOperator Blend;

        public readonly List<(long Offset, int Length)> Data = [];
    }

    /// <summary>
    /// Reads animated PNGs one frame at a time.
    /// ImageMagick doesn't decode animated pngs itself (it uses ffmpeg), so this reads each frame as a normal png instead.
    /// </summary>
    internal sealed class ApngReader : IDisposable
    {
        private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

        private readonly FileStream Stream;

        /// <summary>For positional reads to make this thread safe.</summary>
        private readonly SafeFileHandle Handle;
        private byte[] Header = [];

        /// <summary>Chunks every frame needs (palette, transparency, colour profile).</summary>
        private readonly List<byte[]> SharedChunks = [];

        public uint Width { get; private set; }
        public uint Height { get; private set; }
        public readonly List<ApngFrame> Frames = [];

        public ApngReader(string fileName)
        {
            Stream = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                ReadChunks();
                if (Header.Length < 13 || Width == 0 || Height == 0)
                    throw new InvalidDataException("PNG header is missing");
                if (Frames.Count == 0)
                    throw new InvalidDataException("PNG has no animation frames");
                Handle = Stream.SafeFileHandle;
            }
            catch
            {
                Stream.Dispose();
                throw;
            }
        }

        /// <summary>Finds every frame in the file (without decoding them).</summary>
        private void ReadChunks()
        {
            Span<byte> chunkHeader = stackalloc byte[8];
            Stream.ReadExactly(chunkHeader);
            if (!chunkHeader.SequenceEqual(Signature))
                throw new InvalidDataException("Not a PNG file");

            ApngFrame? frame = null;
            bool seenImageData = false;
            while (Stream.Position + 8 <= Stream.Length)
            {
                Stream.ReadExactly(chunkHeader);
                var length = BinaryPrimitives.ReadUInt32BigEndian(chunkHeader);
                var type = Encoding.ASCII.GetString(chunkHeader[4..]);
                var dataStart = Stream.Position;
                if (dataStart + length + 4 > Stream.Length)
                    throw new InvalidDataException($"PNG chunk {type} is cut off");

                switch (type)
                {
                    case "IHDR":
                        Header = new byte[length];
                        Stream.ReadExactly(Header);
                        Width = BinaryPrimitives.ReadUInt32BigEndian(Header);
                        Height = BinaryPrimitives.ReadUInt32BigEndian(Header.AsSpan(4));
                        break;
                    case "fcTL":
                        frame = ReadFrameControl(length);
                        Frames.Add(frame);
                        break;
                    case "IDAT":
                        // IDAT is only part of the animation if an fcTL came before it
                        if (frame is not null && Frames.Count == 1)
                            frame.Data.Add((dataStart, (int)length));
                        seenImageData = true;
                        break;
                    case "fdAT":
                        // Same as IDAT, but starts with a sequence number
                        if (frame is not null && length > 4)
                            frame.Data.Add((dataStart + 4, (int)length - 4));
                        break;
                    case "IEND":
                        return;
                    case "acTL":
                        break;
                    default:
                        if (!seenImageData)
                        {
                            var chunk = new byte[length + 12];
                            chunkHeader.CopyTo(chunk);
                            Stream.ReadExactly(chunk.AsSpan(8));
                            SharedChunks.Add(chunk);
                        }
                        break;
                }

                // Skip to the next chunk (past the data and CRC)
                Stream.Position = dataStart + length + 4;
            }
        }

        private ApngFrame ReadFrameControl(uint length)
        {
            if (length < 26)
                throw new InvalidDataException("APNG fcTL chunk is too small");

            Span<byte> b = stackalloc byte[26];
            Stream.ReadExactly(b);
            var delayNumerator = BinaryPrimitives.ReadUInt16BigEndian(b[20..]);
            var delayDenominator = BinaryPrimitives.ReadUInt16BigEndian(b[22..]);
            return new ApngFrame
            {
                Width = BinaryPrimitives.ReadUInt32BigEndian(b[4..]),
                Height = BinaryPrimitives.ReadUInt32BigEndian(b[8..]),
                X = (int)BinaryPrimitives.ReadUInt32BigEndian(b[12..]),
                Y = (int)BinaryPrimitives.ReadUInt32BigEndian(b[16..]),
                // Denominator of 0 means 1/100ths of a second
                Delay = (int)
                    Math.Round(
                        delayNumerator * 1000.0 / (delayDenominator == 0 ? 100 : delayDenominator)
                    ),
                DisposeMethod = b[24] switch
                {
                    1 => GifDisposeMethod.Background,
                    2 => GifDisposeMethod.Previous,
                    _ => GifDisposeMethod.None,
                },
                Blend = b[25] == 1 ? CompositeOperator.Over : CompositeOperator.Copy,
            };
        }

        /// <summary>
        /// Get a frame as a MagickImage in png format.
        /// Note: this is can be a partial frame so the FrameCompositor is required.
        /// </summary>
        public MagickImage ReadFrame(int index)
        {
            var frame = Frames[index];
            if (frame.Data.Count == 0)
                throw new InvalidDataException($"APNG frame {index} has no image data");

            var size = Signature.Length + Header.Length + 12;
            foreach (var chunk in SharedChunks)
                size += chunk.Length;
            foreach (var (_, length) in frame.Data)
                size += length + 12;
            size += 12; // IEND

            var buffer = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                var png = buffer.AsSpan(0, size);
                Signature.CopyTo(png);
                var position = Signature.Length;

                var header = png.Slice(position + 8, Header.Length);
                Header.CopyTo(header);
                BinaryPrimitives.WriteUInt32BigEndian(header, frame.Width);
                BinaryPrimitives.WriteUInt32BigEndian(header[4..], frame.Height);
                position += FinishChunk(png[position..], "IHDR", Header.Length);

                foreach (var chunk in SharedChunks)
                {
                    chunk.CopyTo(png[position..]);
                    position += chunk.Length;
                }

                foreach (var (offset, length) in frame.Data)
                {
                    ReadExactly(png.Slice(position + 8, length), offset);
                    position += FinishChunk(png[position..], "IDAT", length);
                }
                FinishChunk(png[position..], "IEND", 0);

                return new MagickImage(
                    buffer,
                    0,
                    (uint)size,
                    new MagickReadSettings { Format = MagickFormat.Png }
                );
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private void ReadExactly(Span<byte> buffer, long offset)
        {
            while (buffer.Length > 0)
            {
                var read = RandomAccess.Read(Handle, buffer, offset);
                if (read == 0)
                    throw new EndOfStreamException();
                buffer = buffer[read..];
                offset += read;
            }
        }

        private static int FinishChunk(Span<byte> chunk, string type, int dataLength)
        {
            BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)dataLength);
            Encoding.ASCII.GetBytes(type, chunk[4..8]);
            var crc = Crc32.Finish(Crc32.Update(Crc32.Start, chunk[4..(8 + dataLength)]));
            BinaryPrimitives.WriteUInt32BigEndian(chunk[(8 + dataLength)..], crc);
            return dataLength + 12;
        }

        public void Dispose() => Stream.Dispose();

        private static class Crc32
        {
            public const uint Start = 0xFFFFFFFF;
            private static readonly uint[] Table = CreateTable();

            private static uint[] CreateTable()
            {
                var table = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    var c = n;
                    for (int k = 0; k < 8; k++)
                        c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                    table[n] = c;
                }
                return table;
            }

            public static uint Update(uint crc, ReadOnlySpan<byte> data)
            {
                foreach (var b in data)
                    crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
                return crc;
            }

            public static uint Finish(uint crc) => crc ^ 0xFFFFFFFF;
        }
    }
}
