using System;
using System.Buffers.Binary;
using System.Globalization;

namespace Platosphere.Core.Model
{
    /// <summary>How a <see cref="MapImage"/>'s pixels are stored.</summary>
    public enum MapPixelFormat
    {
        /// <summary>Blue, green, red and alpha, a byte each.</summary>
        Bgra8,
        /// <summary>One byte of grey: a quarter of the memory, for maps read only by brightness.</summary>
        Gray8,
        /// <summary>Two bytes of grey, little-endian: a 16-bit height map's full precision.</summary>
        Gray16,
    }

    /// <summary>A decoded map image and the projection it was drawn in. See <see cref="Map"/>.</summary>
    public sealed class MapImage : Map
    {
        private readonly byte[] pixels;
        private readonly int bytesPerPixel;

        /// <param name="pixels">BGRA8 pixels, row by row from the top (north), with no row padding.</param>
        public MapImage(int width, int height, byte[] pixels, Projection.Projection projection)
            : this(width, height, pixels, MapPixelFormat.Bgra8, projection)
        {
        }

        /// <param name="pixels">Pixels in <paramref name="format"/>, row by row from the top (north), with no row padding.</param>
        public MapImage(int width, int height, byte[] pixels, MapPixelFormat format, Projection.Projection projection)
            : base(width, height, projection)
        {
            ArgumentNullException.ThrowIfNull(pixels);
            bytesPerPixel = format switch
            {
                MapPixelFormat.Bgra8 => 4,
                MapPixelFormat.Gray8 => 1,
                MapPixelFormat.Gray16 => 2,
                _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown pixel format."),
            };
            if (pixels.Length != (long)width * height * bytesPerPixel)
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Expected {width} × {height} {format} pixels."), nameof(pixels));

            this.pixels = pixels;
            Format = format;
        }

        /// <summary>How the pixels are stored.</summary>
        public MapPixelFormat Format { get; }

        /// <summary>The bytes the pixels take.</summary>
        public long ByteCount => pixels.LongLength;

        /// <summary>The same pixels, read as drawn in another projection. Shares the pixels; no copy is made.</summary>
        public override MapImage WithProjection(Projection.Projection projection)
            => projection == Projection ? this : new MapImage(Width, Height, pixels, Format, projection);

        /// <inheritdoc/>
        protected internal override float Pixel(int x, int y, int channel)
        {
            long i = ((long)y * Width + x) * bytesPerPixel;
            switch (Format)
            {
                case MapPixelFormat.Gray8:
                    return pixels[i] / 255f;
                case MapPixelFormat.Gray16:
                    return BinaryPrimitives.ReadUInt16LittleEndian(pixels.AsSpan((int)i, 2)) / 65535f;
                default:
                    return channel == Brightness
                        ? (pixels[i + Blue] + pixels[i + Green] + pixels[i + Red]) / (3 * 255f)
                        : pixels[i + channel] / 255f;
            }
        }

        /// <summary>
        /// As <see cref="Map.ToPlateCarreeTexture"/>; a BGRA plate carrée map that fits is returned as it is, without
        /// a copy (it must not be changed).
        /// </summary>
        public override (byte[] Pixels, int Width, int Height) ToPlateCarreeTexture(int maxSize)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxSize, 1);
            if (Format == MapPixelFormat.Bgra8 && Projection == Model.Projection.Projections.PlateCarree && Width <= maxSize && Height <= maxSize)
                return (pixels, Width, Height);
            return base.ToPlateCarreeTexture(maxSize);
        }
    }
}
