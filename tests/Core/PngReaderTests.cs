using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Export;
using Platosphere.Core.Model.Import;
using Platosphere.Core.Model.Projection;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class PngReaderTests
    {
        /// <summary>
        /// A PNG image from its samples, pixel by pixel and channel by channel, written independently of the reader:
        /// each row with a different filter in turn (all five), and the data split across two IDAT chunks.
        /// </summary>
        private static byte[] Png(int width, int height, int depth, int colourType, int[] samples, byte[] palette = null, byte interlace = 0)
        {
            int channels = colourType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, _ => 4 };
            int bitsPerPixel = channels * depth, stride = (width * bitsPerPixel + 7) / 8, step = Math.Max(1, bitsPerPixel / 8);
            Assert.HasCount(width * height * channels, samples);

            MemoryStream compressed = new MemoryStream();
            using (ZLibStream zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                byte[] previous = new byte[stride];
                for (int y = 0; y < height; y++)
                {
                    byte[] row = new byte[stride];
                    for (int s = 0; s < width * channels; s++)
                    {
                        int value = samples[y * width * channels + s];
                        if (depth == 16)
                            BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(2 * s), (ushort)value);
                        else if (depth == 8)
                            row[s] = (byte)value;
                        else
                            row[s * depth / 8] |= (byte)(value << (8 - depth - s * depth % 8));
                    }
                    int filter = y % 5;
                    byte[] line = new byte[stride + 1];
                    line[0] = (byte)filter;
                    for (int i = 0; i < stride; i++)
                    {
                        int a = i >= step ? row[i - step] : 0, b = previous[i], c = i >= step ? previous[i - step] : 0;
                        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                        int predicted = filter switch { 0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2, _ => pa <= pb && pa <= pc ? a : pb <= pc ? b : c };
                        line[i + 1] = (byte)(row[i] - predicted);
                    }
                    zlib.Write(line);
                    previous = row;
                }
            }

            MemoryStream png = new MemoryStream();
            png.Write(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A });
            byte[] header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
            (header[8], header[9], header[12]) = ((byte)depth, (byte)colourType, interlace);
            Chunk(png, "IHDR", header);
            Chunk(png, "tEXt", Encoding.ASCII.GetBytes("Comment\0ignored"));
            if (palette != null)
                Chunk(png, "PLTE", palette);
            byte[] data = compressed.ToArray();
            int half = data.Length / 2;
            Chunk(png, "IDAT", data[..half]);
            Chunk(png, "IDAT", data[half..]);
            Chunk(png, "IEND", Array.Empty<byte>());
            return png.ToArray();
        }

        private static void Chunk(Stream stream, string type, byte[] data)
        {
            byte[] number = new byte[4], typeBytes = Encoding.ASCII.GetBytes(type);
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            stream.Write(number);
            stream.Write(typeBytes);
            stream.Write(data);
            BinaryPrimitives.WriteUInt32BigEndian(number, PngWriter.Crc32.Update(PngWriter.Crc32.Update(0xFFFFFFFF, typeBytes), data) ^ 0xFFFFFFFF);
            stream.Write(number);
        }

        private static MapImage Read(byte[] png, bool greyscale) => PngReader.Read(new MemoryStream(png), greyscale);

        /// <summary>Every grey value of a map, as the reader stored it, in 8 or 16 bits.</summary>
        private static int[] Greys(MapImage map)
        {
            int scale = map.Format == MapPixelFormat.Gray16 ? 65535 : 255;
            return Enumerable.Range(0, map.Width * map.Height).Select(i => (int)Math.Round(map.Pixel(i % map.Width, i / map.Width, 0) * scale)).ToArray();
        }

        private static byte[] Bgra(MapImage map)
        {
            Assert.AreEqual(MapPixelFormat.Bgra8, map.Format);
            return map.ToPlateCarreeTexture(int.MaxValue).Pixels;
        }

        /// <summary>Samples that vary from pixel to pixel and row to row, so every filter has something to predict.</summary>
        private static int[] Samples(int count, int maximum, int seed = 1)
        {
            Random random = new Random(seed);
            return Enumerable.Range(0, count).Select(_ => random.Next(maximum + 1)).ToArray();
        }

        [TestMethod]
        public void Grey8_IsKeptExactly()
        {
            int[] samples = Samples(7 * 6, 255);
            MapImage map = Read(Png(7, 6, 8, 0, samples), greyscale: true);
            Assert.AreEqual(MapPixelFormat.Gray8, map.Format);
            Assert.AreEqual(7, map.Width);
            Assert.AreEqual(6, map.Height);
            CollectionAssert.AreEqual(samples, Greys(map));
            Assert.AreSame(Projections.PlateCarree, map.Projection);
        }

        [TestMethod]
        public void Grey16_IsKeptExactly_AndRoundedToEightBitsAsColour()
        {
            int[] samples = Samples(5 * 4, 65535);
            byte[] png = Png(5, 4, 16, 0, samples);
            MapImage grey = Read(png, greyscale: true);
            Assert.AreEqual(MapPixelFormat.Gray16, grey.Format);
            CollectionAssert.AreEqual(samples, Greys(grey));

            byte[] bgra = Bgra(Read(png, greyscale: false));
            for (int i = 0; i < samples.Length; i++)
            {
                byte expected = (byte)Math.Round(samples[i] / 257.0);
                CollectionAssert.AreEqual(new byte[] { expected, expected, expected, 255 }, bgra[(4 * i)..(4 * i + 4)]);
            }
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(2)]
        [DataRow(4)]
        public void LowBitGrey_IsScaledToTheFullByte(int depth)
        {
            int maximum = (1 << depth) - 1;
            int[] samples = Samples(11 * 3, maximum); // 11 wide, so rows end partway through a byte.
            MapImage map = Read(Png(11, 3, depth, 0, samples), greyscale: true);
            CollectionAssert.AreEqual(samples.Select(v => v * 255 / maximum).ToArray(), Greys(map));
        }

        [TestMethod]
        public void Rgb8_IsKeptAsBgra_OrAveragedToGrey()
        {
            int[] samples = Samples(6 * 5 * 3, 255);
            byte[] png = Png(6, 5, 8, 2, samples);
            byte[] bgra = Bgra(Read(png, greyscale: false));
            int[] greys = Greys(Read(png, greyscale: true));
            for (int i = 0; i < 30; i++)
            {
                int r = samples[3 * i], g = samples[3 * i + 1], b = samples[3 * i + 2];
                CollectionAssert.AreEqual(new byte[] { (byte)b, (byte)g, (byte)r, 255 }, bgra[(4 * i)..(4 * i + 4)]);
                Assert.AreEqual((r + g + b + 1) / 3, greys[i]);
            }
        }

        [TestMethod]
        public void Rgba16_AveragesToSixteenBitGrey_AndIgnoresAlpha()
        {
            int[] samples = Samples(4 * 3 * 4, 65535);
            byte[] png = Png(4, 3, 16, 6, samples);
            int[] greys = Greys(Read(png, greyscale: true));
            byte[] bgra = Bgra(Read(png, greyscale: false));
            for (int i = 0; i < 12; i++)
            {
                int r = samples[4 * i], g = samples[4 * i + 1], b = samples[4 * i + 2];
                Assert.AreEqual((r + g + b + 1) / 3, greys[i]);
                Assert.AreEqual(255, bgra[4 * i + 3]);
                Assert.AreEqual((byte)Math.Round(r / 257.0), bgra[4 * i + 2]);
            }
        }

        [TestMethod]
        public void GreyWithAlpha_IgnoresAlpha()
        {
            int[] samples = { 10, 0, 200, 255, 90, 128, 255, 7 };
            CollectionAssert.AreEqual(new[] { 10, 200, 90, 255 }, Greys(Read(Png(2, 2, 8, 4, samples), greyscale: true)));
            CollectionAssert.AreEqual(new byte[] { 200, 200, 200, 255 }, Bgra(Read(Png(2, 2, 8, 4, samples), greyscale: false))[4..8]);
        }

        [TestMethod]
        [DataRow(8)]
        [DataRow(4)]
        [DataRow(2)]
        [DataRow(1)]
        public void Palette_LooksUpEachColour(int depth)
        {
            byte[] palette = { 255, 0, 0, 0, 255, 0, 0, 0, 255, 30, 60, 90 };
            int entries = Math.Min(4, 1 << depth);
            int[] samples = Samples(9 * 2, entries - 1);
            byte[] png = Png(9, 2, depth, 3, samples, palette);
            byte[] bgra = Bgra(Read(png, greyscale: false));
            int[] greys = Greys(Read(png, greyscale: true));
            for (int i = 0; i < samples.Length; i++)
            {
                int r = palette[3 * samples[i]], g = palette[3 * samples[i] + 1], b = palette[3 * samples[i] + 2];
                CollectionAssert.AreEqual(new byte[] { (byte)b, (byte)g, (byte)r, 255 }, bgra[(4 * i)..(4 * i + 4)]);
                Assert.AreEqual((r + g + b + 1) / 3, greys[i]);
            }
        }

        [TestMethod]
        public void APixelOutsideThePalette_IsDamage()
            => Assert.ThrowsExactly<InvalidDataException>(() => Read(Png(2, 1, 8, 3, new[] { 0, 5 }, new byte[] { 1, 2, 3 }), greyscale: false));

        [TestMethod]
        public void WhatPngWriterWrites_ReadsBack()
        {
            byte[] bgra = Samples(8 * 3 * 4, 255).Select((v, i) => i % 4 == 3 ? (byte)255 : (byte)v).ToArray();
            MemoryStream rgb = new MemoryStream();
            PngWriter.WriteRgbFromBgra(rgb, bgra, 8, 3);
            CollectionAssert.AreEqual(bgra, Bgra(Read(rgb.ToArray(), greyscale: false)));

            ushort[] heights = Samples(8 * 3, 65535).Select(v => (ushort)v).ToArray();
            MemoryStream grey = new MemoryStream();
            PngWriter.WriteGrey16(grey, heights, 8, 3);
            CollectionAssert.AreEqual(heights.Select(h => (int)h).ToArray(), Greys(Read(grey.ToArray(), greyscale: true)));
        }

        [TestMethod]
        public void TheProjection_IsTheOneGiven()
            => Assert.AreSame(Projections.Mollweide, PngReader.Read(new MemoryStream(Png(2, 1, 8, 0, new[] { 1, 2 })), true, Projections.Mollweide).Projection);

        [TestMethod]
        public void Interlaced_IsNotSupported()
            => Assert.ThrowsExactly<NotSupportedException>(() => Read(Png(2, 2, 8, 0, new[] { 1, 2, 3, 4 }, interlace: 1), greyscale: true));

        [TestMethod]
        public void NotAPng_IsInvalid()
            => Assert.ThrowsExactly<InvalidDataException>(() => Read(Encoding.ASCII.GetBytes("GIF89a, not a PNG at all"), greyscale: true));

        [TestMethod]
        public void ADamagedChecksum_IsInvalid()
        {
            byte[] png = Png(3, 3, 8, 0, Samples(9, 255));
            png[^20] ^= 0xFF; // In the last IDAT chunk's data.
            Assert.ThrowsExactly<InvalidDataException>(() => Read(png, greyscale: true));
        }

        [TestMethod]
        public void ACutShortImage_IsInvalid()
        {
            byte[] png = Png(16, 16, 8, 2, Samples(16 * 16 * 3, 255));
            Assert.ThrowsExactly<InvalidDataException>(() => Read(png[..(png.Length / 2)], greyscale: false));
        }

        [TestMethod]
        public void IsPng_ChecksTheSignature()
        {
            string png = Path.GetTempFileName(), text = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(png, Png(1, 1, 8, 0, new[] { 0 }));
                File.WriteAllText(text, "PNG");
                Assert.IsTrue(PngReader.IsPng(png));
                Assert.IsFalse(PngReader.IsPng(text));
                Assert.AreEqual(1, PngReader.Read(png, greyscale: true).Width);
            }
            finally
            {
                File.Delete(png);
                File.Delete(text);
            }
        }
    }
}
