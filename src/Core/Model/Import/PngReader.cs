using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using Platosphere.Core.Model.Export;

namespace Platosphere.Core.Model.Import
{
    /// <summary>
    /// Reads PNG images into maps, with no library and no operating system codec, so it runs wherever .NET does.
    /// Every PNG colour type and bit depth is read, interlaced (Adam7) or not. A height map is kept as grey, 16 bits
    /// if the image has 16 bits a channel and 8 otherwise, and a colour map as BGRA. Gamma, colour profiles and
    /// transparency are ignored: a map's values are data.
    /// </summary>
    /// <remarks>
    /// The image is decoded a row at a time straight into the map, so a map needs only its own memory: a 21,600-pixel
    /// square 16-bit tile takes 933 MB as grey. An interlaced image's seven passes are each scattered into the map
    /// a row at a time in the same way. Each chunk's checksum is checked.
    /// </remarks>
    public static class PngReader
    {
        private static ReadOnlySpan<byte> Signature => new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A };

        /// <summary>True if the file starts as a PNG image does. False if it doesn't, or is too short to tell.</summary>
        public static bool IsPng(string path)
        {
            using FileStream file = File.OpenRead(path);
            Span<byte> start = stackalloc byte[8];
            return file.ReadAtLeast(start, 8, throwOnEndOfStream: false) == 8 && start.SequenceEqual(Signature);
        }

        /// <summary>Reads a PNG file as a map. See <see cref="Read(Stream, bool, Projection.Projection)"/>.</summary>
        public static MapImage Read(string path, bool greyscale, Projection.Projection projection = null)
        {
            using FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            return Read(file, greyscale, projection);
        }

        /// <summary>
        /// Reads a PNG image as a map drawn in <paramref name="projection"/> (plate carrée if null).
        /// </summary>
        /// <param name="greyscale">
        /// True for a height map: red, green and blue are averaged to grey, as <see cref="Map.GetBrightness"/> does,
        /// so a grey image keeps its own values. False for a colour map, kept as BGRA, 8 bits a channel.
        /// </param>
        /// <exception cref="InvalidDataException">The stream isn't a PNG image, or is damaged or cut short.</exception>
        /// <exception cref="NotSupportedException">The image is too large to hold.</exception>
        public static MapImage Read(Stream stream, bool greyscale, Projection.Projection projection = null)
        {
            ArgumentNullException.ThrowIfNull(stream);
            projection ??= Projection.Projections.PlateCarree;
            try
            {
                Span<byte> signature = stackalloc byte[8];
                stream.ReadExactly(signature);
                if (!signature.SequenceEqual(Signature))
                    throw new InvalidDataException("This isn't a PNG image.");

                Header header = null;
                byte[] palette = null;
                while (true)
                {
                    (int length, string type, uint crc) = ReadChunkStart(stream);
                    if (header == null && type != "IHDR")
                        throw new InvalidDataException("The PNG image doesn't start with its header.");
                    switch (type)
                    {
                        case "IHDR":
                            header = Header.Parse(ReadChunk(stream, length, crc));
                            break;
                        case "PLTE":
                            palette = ReadChunk(stream, length, crc);
                            if (palette.Length % 3 != 0 || palette.Length == 0 || palette.Length > 3 * 256)
                                throw new InvalidDataException("The PNG image's palette is damaged.");
                            break;
                        case "IDAT":
                            if (header.ColourType == 3 && palette == null)
                                throw new InvalidDataException("The PNG image has no palette.");
                            using (ImageData data = new ImageData(stream, length, crc))
                            using (ZLibStream pixels = new ZLibStream(data, CompressionMode.Decompress))
                                return Decode(pixels, header, palette, greyscale, projection);
                        case "IEND":
                            throw new InvalidDataException("The PNG image has no pixels.");
                        default:
                            ReadChunk(stream, length, crc); // Read, not skipped, so its checksum is checked.
                            break;
                    }
                }
            }
            catch (EndOfStreamException e)
            {
                throw new InvalidDataException("The PNG image is cut short.", e);
            }
        }

        /// <summary>A chunk's length and type, and the checksum so far (of the type).</summary>
        private static (int Length, string Type, uint Crc) ReadChunkStart(Stream stream)
        {
            Span<byte> start = stackalloc byte[8];
            stream.ReadExactly(start);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(start);
            if (length > int.MaxValue)
                throw new InvalidDataException("The PNG image is damaged.");
            return ((int)length, Encoding.ASCII.GetString(start[4..]), PngWriter.Crc32.Update(0xFFFFFFFF, start[4..]));
        }

        /// <summary>A chunk's data, once its checksum is found to match.</summary>
        private static byte[] ReadChunk(Stream stream, int length, uint crc)
        {
            byte[] data = new byte[length];
            stream.ReadExactly(data);
            CheckCrc(stream, PngWriter.Crc32.Update(crc, data));
            return data;
        }

        private static void CheckCrc(Stream stream, uint crc)
        {
            Span<byte> stored = stackalloc byte[4];
            stream.ReadExactly(stored);
            if (BinaryPrimitives.ReadUInt32BigEndian(stored) != (crc ^ 0xFFFFFFFF))
                throw new InvalidDataException("The PNG image is damaged: a checksum doesn't match.");
        }

        private sealed class Header
        {
            public int Width, Height, BitDepth, ColourType, Channels;
            public bool IsInterlaced;

            public static Header Parse(byte[] data)
            {
                if (data.Length != 13)
                    throw new InvalidDataException("The PNG image's header is damaged.");
                uint width = BinaryPrimitives.ReadUInt32BigEndian(data), height = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4));
                int bitDepth = data[8], colourType = data[9];
                int channels = colourType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
                bool validDepth = colourType switch
                {
                    0 => bitDepth is 1 or 2 or 4 or 8 or 16,
                    3 => bitDepth is 1 or 2 or 4 or 8,
                    _ => bitDepth is 8 or 16,
                };
                if (width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue || channels == 0 || !validDepth
                    || data[10] != 0 || data[11] != 0 || data[12] > 1)
                    throw new InvalidDataException("The PNG image's header is damaged.");
                return new Header
                {
                    Width = (int)width, Height = (int)height, BitDepth = bitDepth, ColourType = colourType, Channels = channels,
                    IsInterlaced = data[12] == 1,
                };
            }
        }

        private static MapImage Decode(Stream pixels, Header header, byte[] palette, bool greyscale, Projection.Projection projection)
        {
            int width = header.Width, height = header.Height, depth = header.BitDepth;
            int bitsPerPixel = header.Channels * depth;
            long stride = ((long)width * bitsPerPixel + 7) / 8;
            (MapPixelFormat format, int bytesOut) = !greyscale ? (MapPixelFormat.Bgra8, 4) : depth == 16 ? (MapPixelFormat.Gray16, 2) : (MapPixelFormat.Gray8, 1);
            long size = (long)width * height * bytesOut;
            if (stride > Array.MaxLength - 1 || size > Array.MaxLength)
                throw new NotSupportedException("The PNG image is too large to hold as one map. Split it into tiles.");

            byte[] map = new byte[size];
            foreach ((int x, int y, int dx, int dy) in header.IsInterlaced ? Adam7 : WholeImage)
                DecodePass(pixels, header, palette, format, bytesOut, map, x, y, dx, dy);
            return new MapImage(width, height, map, format, projection);
        }

        /// <summary>An image that isn't interlaced: one pass of every pixel.</summary>
        private static readonly (int X, int Y, int DX, int DY)[] WholeImage = { (0, 0, 1, 1) };

        /// <summary>Adam7's seven passes: where each starts, and how far apart its pixels are across and down.</summary>
        private static readonly (int X, int Y, int DX, int DY)[] Adam7 =
            { (0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2) };

        /// <summary>
        /// Decodes one pass: the pixels from (<paramref name="x0"/>, <paramref name="y0"/>), every <paramref name="dx"/>
        /// across and <paramref name="dy"/> down, a smaller image of their own whose rows are filtered against each
        /// other. A pass with no pixels (in a small image) has no data at all.
        /// </summary>
        private static void DecodePass(Stream pixels, Header header, byte[] palette, MapPixelFormat format, int bytesOut, byte[] map,
            int x0, int y0, int dx, int dy)
        {
            int width = (header.Width - x0 + dx - 1) / dx, height = (header.Height - y0 + dy - 1) / dy;
            if (width <= 0 || height <= 0)
                return;
            int bitsPerPixel = header.Channels * header.BitDepth;
            long stride = ((long)width * bitsPerPixel + 7) / 8;
            byte[] previous = new byte[stride], current = new byte[stride];
            byte[] row = dx == 1 ? null : new byte[width * bytesOut]; // Converted, before it's spread across the map.
            int filterStep = Math.Max(1, bitsPerPixel / 8);
            Span<byte> filter = stackalloc byte[1];
            for (int r = 0; r < height; r++)
            {
                long start = ((long)(y0 + r * dy) * header.Width + x0) * bytesOut;
                pixels.ReadExactly(filter);
                pixels.ReadExactly(current);
                Unfilter(filter[0], current, previous, filterStep);
                if (row == null)
                    ConvertRow(current, map, start, width, header, palette, format);
                else
                {
                    ConvertRow(current, row, 0, width, header, palette, format);
                    for (int x = 0; x < width; x++)
                        row.AsSpan(x * bytesOut, bytesOut).CopyTo(map.AsSpan(checked((int)(start + (long)x * dx * bytesOut))));
                }
                (previous, current) = (current, previous);
            }
        }

        /// <summary>Undoes a row's filter (PNG's five), in place, given the row above.</summary>
        private static void Unfilter(byte filter, byte[] row, byte[] above, int step)
        {
            switch (filter)
            {
                case 0:
                    break;
                case 1: // Sub
                    for (int i = step; i < row.Length; i++)
                        row[i] += row[i - step];
                    break;
                case 2: // Up
                    for (int i = 0; i < row.Length; i++)
                        row[i] += above[i];
                    break;
                case 3: // Average
                    for (int i = 0; i < row.Length; i++)
                        row[i] += (byte)(((i >= step ? row[i - step] : 0) + above[i]) >> 1);
                    break;
                case 4: // Paeth
                    for (int i = 0; i < row.Length; i++)
                    {
                        int a = i >= step ? row[i - step] : 0, b = above[i], c = i >= step ? above[i - step] : 0;
                        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                        row[i] += (byte)(pa <= pb && pa <= pc ? a : pb <= pc ? b : c);
                    }
                    break;
                default:
                    throw new InvalidDataException("The PNG image is damaged: a row has an unknown filter.");
            }
        }

        /// <summary>
        /// Writes a decoded row into the map: grey as the average of red, green and blue (rounded as the app's
        /// decoder does), or BGRA with opaque alpha. Bit depths under 8 are scaled to the full byte, and 16-bit
        /// channels rounded to 8 bits where the map holds 8.
        /// </summary>
        private static void ConvertRow(byte[] row, byte[] map, long offset, int width, Header header, byte[] palette, MapPixelFormat format)
        {
            int depth = header.BitDepth, channels = header.Channels, type = header.ColourType;
            Span<byte> target = map.AsSpan().Slice(checked((int)offset));
            if (depth == 16)
            {
                for (int x = 0; x < width; x++)
                {
                    int at = 2 * channels * x;
                    int r = BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(at));
                    int g = r, b = r;
                    if (type is 2 or 6)
                    {
                        g = BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(at + 2));
                        b = BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(at + 4));
                    }
                    if (format == MapPixelFormat.Gray16)
                        BinaryPrimitives.WriteUInt16LittleEndian(target.Slice(2 * x), (ushort)(type is 2 or 6 ? (r + g + b + 1) / 3 : r));
                    else
                    {
                        Span<byte> pixel = target.Slice(4 * x, 4);
                        (pixel[0], pixel[1], pixel[2], pixel[3]) = (To8(b), To8(g), To8(r), 255);
                    }
                }
                return;
            }

            int maximum = (1 << depth) - 1;
            for (int x = 0; x < width; x++)
            {
                byte r, g, b;
                if (depth == 8)
                {
                    int at = channels * x;
                    r = row[at];
                    (g, b) = type is 2 or 6 ? (row[at + 1], row[at + 2]) : (r, r);
                }
                else
                {
                    // 1, 2 or 4 bits, packed from each byte's high bits.
                    int bit = x * depth;
                    r = (byte)((row[bit >> 3] >> (8 - depth - (bit & 7))) & maximum);
                    if (type == 0)
                        r = (byte)(r * 255 / maximum);
                    g = b = r;
                }
                if (type == 3)
                {
                    int entry = 3 * r;
                    if (entry >= palette.Length)
                        throw new InvalidDataException("The PNG image is damaged: a pixel is outside its palette.");
                    (r, g, b) = (palette[entry], palette[entry + 1], palette[entry + 2]);
                }
                if (format == MapPixelFormat.Gray8)
                    target[x] = (byte)((r + g + b + 1) / 3); // A grey pixel keeps its value.
                else
                {
                    Span<byte> pixel = target.Slice(4 * x, 4);
                    (pixel[0], pixel[1], pixel[2], pixel[3]) = (b, g, r, 255);
                }
            }
        }

        /// <summary>A 16-bit channel rounded to 8 bits.</summary>
        private static byte To8(int value) => (byte)((value * 255 + 32767) / 65535);

        /// <summary>The image data, read straight through the IDAT chunks it's split across, checksum by checksum.</summary>
        private sealed class ImageData(Stream stream, int length, uint crc) : Stream
        {
            private int remaining = length;
            private uint crc = crc;
            private bool ended;

            public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

            public override int Read(Span<byte> buffer)
            {
                while (remaining == 0 && !ended)
                {
                    CheckCrc(stream, crc);
                    (remaining, string type, crc) = ReadChunkStart(stream);
                    ended = type != "IDAT";
                }
                if (ended || buffer.IsEmpty)
                    return 0;
                int read = stream.Read(buffer[..Math.Min(buffer.Length, remaining)]);
                if (read == 0)
                    throw new EndOfStreamException();
                crc = PngWriter.Crc32.Update(crc, buffer[..read]);
                remaining -= read;
                return read;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
