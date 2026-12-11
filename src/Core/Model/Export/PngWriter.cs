using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Platosphere.Core.Model.Export
{
    /// <summary>
    /// Writes PNG images: 8-bit RGB for textures, RGBA for pictures with a transparent background, and 16-bit
    /// greyscale for heightmaps, which Windows' own encoder
    /// can't be reached for from here. Each row is filtered with Paeth or Up, whichever suits it better, then the
    /// image is deflated, so files stay small without any library.
    /// </summary>
    public static class PngWriter
    {
        private static readonly byte[] Signature = { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A };

        /// <summary>Writes an RGB image from BGRA pixels, top row first (alpha is dropped).</summary>
        public static void WriteRgbFromBgra(Stream stream, byte[] bgra, int width, int height)
        {
            ArgumentNullException.ThrowIfNull(bgra);
            CheckSize(width, height, bgra.LongLength, 4);
            Write(stream, width, height, bitDepth: 8, colourType: 2, bytesPerPixel: 3, (row, line) =>
            {
                long start = (long)row * width * 4;
                for (int x = 0; x < width; x++)
                {
                    line[3 * x] = bgra[start + 4 * x + 2];
                    line[3 * x + 1] = bgra[start + 4 * x + 1];
                    line[3 * x + 2] = bgra[start + 4 * x];
                }
            });
        }

        /// <summary>Writes an RGBA image from BGRA pixels, top row first, keeping their transparency.</summary>
        public static void WriteRgbaFromBgra(Stream stream, byte[] bgra, int width, int height)
        {
            ArgumentNullException.ThrowIfNull(bgra);
            CheckSize(width, height, bgra.LongLength, 4);
            Write(stream, width, height, bitDepth: 8, colourType: 6, bytesPerPixel: 4, (row, line) =>
            {
                long start = (long)row * width * 4;
                for (int x = 0; x < width; x++)
                {
                    line[4 * x] = bgra[start + 4 * x + 2];
                    line[4 * x + 1] = bgra[start + 4 * x + 1];
                    line[4 * x + 2] = bgra[start + 4 * x];
                    line[4 * x + 3] = bgra[start + 4 * x + 3];
                }
            });
        }

        /// <summary>Writes a 16-bit greyscale image, top row first.</summary>
        public static void WriteGrey16(Stream stream, ushort[] values, int width, int height)
        {
            ArgumentNullException.ThrowIfNull(values);
            CheckSize(width, height, values.LongLength, 1);
            Write(stream, width, height, bitDepth: 16, colourType: 0, bytesPerPixel: 2, (row, line) =>
            {
                long start = (long)row * width;
                for (int x = 0; x < width; x++)
                    BinaryPrimitives.WriteUInt16BigEndian(line.AsSpan(2 * x), values[start + x]); // PNG is big-endian.
            });
        }

        private static void CheckSize(int width, int height, long length, int perPixel)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
            if (length != (long)width * height * perPixel)
                throw new ArgumentException("The pixels don't fill the image's width and height.");
        }

        private static void Write(Stream stream, int width, int height, byte bitDepth, byte colourType, int bytesPerPixel, Action<int, byte[]> fillRow)
        {
            ArgumentNullException.ThrowIfNull(stream);
            stream.Write(Signature);

            byte[] header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
            header[8] = bitDepth;
            header[9] = colourType; // Compression, filter and interlace stay 0.
            WriteChunk(stream, "IHDR", header);

            int stride = width * bytesPerPixel;
            byte[] previous = new byte[stride], line = new byte[stride], paeth = new byte[stride + 1], up = new byte[stride + 1];
            paeth[0] = 4;
            up[0] = 2;
            using (MemoryStream compressed = new MemoryStream())
            {
                using (ZLibStream zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
                    for (int row = 0; row < height; row++)
                    {
                        fillRow(row, line);
                        long paethCost = 0, upCost = 0;
                        for (int i = 0; i < stride; i++)
                        {
                            int a = i >= bytesPerPixel ? line[i - bytesPerPixel] : 0, b = previous[i], c = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
                            paeth[i + 1] = (byte)(line[i] - Predict(a, b, c));
                            up[i + 1] = (byte)(line[i] - b);
                            // The usual heuristic: the filter whose bytes, read as signed, are smallest overall.
                            paethCost += Math.Abs((int)(sbyte)paeth[i + 1]);
                            upCost += Math.Abs((int)(sbyte)up[i + 1]);
                        }
                        zlib.Write(paethCost <= upCost ? paeth : up);
                        (previous, line) = (line, previous);
                    }
                // IDAT chunks of up to 1 MB, so no chunk is too large for a reader.
                byte[] data = compressed.GetBuffer();
                long length = compressed.Length;
                for (long offset = 0; offset < length; offset += 1 << 20)
                    WriteChunk(stream, "IDAT", data.AsSpan((int)offset, (int)Math.Min(1 << 20, length - offset)));
            }
            WriteChunk(stream, "IEND", ReadOnlySpan<byte>.Empty);
        }

        private static int Predict(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        private static void WriteChunk(Stream stream, string type, ReadOnlySpan<byte> data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            stream.Write(number);
            byte[] typeBytes = Encoding.ASCII.GetBytes(type);
            stream.Write(typeBytes);
            stream.Write(data);
            uint crc = Crc32.Update(Crc32.Update(0xFFFFFFFF, typeBytes), data) ^ 0xFFFFFFFF;
            BinaryPrimitives.WriteUInt32BigEndian(number, crc);
            stream.Write(number);
        }

        /// <summary>The CRC-32 PNG uses (ISO 3309), by table.</summary>
        internal static class Crc32
        {
            private static readonly uint[] Table = MakeTable();

            private static uint[] MakeTable()
            {
                uint[] table = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++)
                        c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                    table[n] = c;
                }
                return table;
            }

            public static uint Update(uint crc, ReadOnlySpan<byte> data)
            {
                foreach (byte b in data)
                    crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
                return crc;
            }
        }
    }
}
