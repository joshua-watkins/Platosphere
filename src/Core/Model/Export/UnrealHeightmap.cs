using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace Platosphere.Core.Model.Export
{
    /// <summary>
    /// A world's heights as an Unreal Engine landscape heightmap: 16-bit greyscale, plate carrée, a vertex at each
    /// end of every row and column (so the first and last columns are both the date line, and the top and bottom
    /// rows the poles). Sea level is 32768, the middle, which Unreal places at the landscape's own height, and the
    /// highest ground or deepest water (whichever is further) is the top or bottom of the range.
    /// </summary>
    public static class UnrealHeightmap
    {
        /// <summary>
        /// The sizes offered: each a whole number of Unreal's 127-quad components plus one, twice as wide as tall, so
        /// the landscape imports without being cropped or padded.
        /// </summary>
        public static IReadOnlyList<(int Width, int Height)> Sizes { get; } = new[] { (1017, 509), (2033, 1017), (4065, 2033), (8129, 4065) };

        /// <summary>
        /// The heights at each vertex, row by row from the north, from <paramref name="elevation"/> (km above sea level,
        /// taking longitude and latitude in degrees). <paramref name="range"/> km either side of sea level fills the
        /// 16 bits. CPU-bound.
        /// </summary>
        public static ushort[] Sample(Func<float, float, float> elevation, int width, int height, float range)
        {
            ArgumentNullException.ThrowIfNull(elevation);
            ArgumentOutOfRangeException.ThrowIfLessThan(width, 2);
            ArgumentOutOfRangeException.ThrowIfLessThan(height, 2);
            if (!(range > 0))
                throw new ArgumentOutOfRangeException(nameof(range), range, "The range must be above zero.");

            ushort[] values = new ushort[(long)width * height];
            Parallel.For(0, height, row =>
            {
                float latitude = 90f - 180f * row / (height - 1);
                for (int column = 0; column < width; column++)
                {
                    float longitude = 360f * column / (width - 1) - 180f;
                    values[(long)row * width + column] = ToValue(elevation(longitude, latitude), range);
                }
            });
            return values;
        }

        /// <summary>A height as Unreal's 16 bits: 32768 at sea level, ±32767 at ±<paramref name="range"/>.</summary>
        public static ushort ToValue(float height, float range)
            => (ushort)Math.Clamp(MathF.Round(32768 + height / range * 32767), 0, 65535);

        /// <summary>The 16-bit PNG Unreal's Import from File reads.</summary>
        public static void WritePng(Stream stream, ushort[] values, int width, int height) => PngWriter.WriteGrey16(stream, values, width, height);

        /// <summary>Raw 16-bit little-endian values, no header (Unreal's .r16).</summary>
        public static void WriteRaw(Stream stream, ushort[] values)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(values);
            byte[] buffer = new byte[1 << 16];
            for (long start = 0; start < values.LongLength; start += buffer.Length / 2)
            {
                int count = (int)Math.Min(buffer.Length / 2, values.LongLength - start);
                for (int i = 0; i < count; i++)
                    BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(2 * i), values[start + i]);
                stream.Write(buffer, 0, 2 * count);
            }
        }

        /// <summary>
        /// Unreal's landscape scale for true proportions: Z, in percent, makes the full range ±<paramref name="range"/> km
        /// (at 100, the 16 bits span ±256 m); X and Y, in centimetres a quad, make the width the equator's length.
        /// </summary>
        public static (double X, double Z) TrueScale(float equatorialRadius, int width, float range)
            => (2 * Math.PI * equatorialRadius * 1000 * 100 / (width - 1), range * 1000 * 100 / 256.0);

        /// <summary>A short note to keep beside the heightmap: what its values mean and the scale to import it at.</summary>
        public static string Notes(string name, int width, int height, float range, float equatorialRadius)
        {
            (double x, double z) = TrueScale(equatorialRadius, width, range);
            return string.Create(CultureInfo.InvariantCulture, $"""
                {name}: Unreal Engine landscape heightmap from Platosphere.

                Size: {width} x {height} vertices ({(width - 1) / 127} x {(height - 1) / 127} components of 127 quads), plate carrée:
                the left and right columns are both 180° (the date line), the top row the north pole, the bottom the south pole.
                Heights: 32768 is sea level; 0 and 65535 are {range:0.###} km below and above it.

                For true proportions, import with this scale:
                  X and Y: {x:0.##} (cm a quad, at the equator)
                  Z: {z:0.##} (percent)
                Place the landscape at Z = 0 for sea level there. A world this size is far larger than a level usually is,
                so scale X and Y down (and Z with them) to suit your project.

                """);
        }
    }
}
