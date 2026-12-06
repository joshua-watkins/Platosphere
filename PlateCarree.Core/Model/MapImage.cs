using System;
using System.Globalization;

namespace PlateCarree.Model
{
    /// <summary>
    /// A decoded map image and the projection it was drawn in, sampled by geographic coordinate.
    /// Samples are bilinearly interpolated between pixel centres.
    /// </summary>
    public sealed class MapImage
    {
        public const int Blue = 0, Green = 1, Red = 2;
        private const int BytesPerPixel = 4;

        private readonly byte[] pixels;

        /// <param name="pixels">BGRA8 pixels, row by row from the top (north), with no row padding.</param>
        public MapImage(int width, int height, byte[] pixels, Projection.Projection projection)
        {
            if (width < 1 || height < 1)
                throw new ArgumentOutOfRangeException(width < 1 ? nameof(width) : nameof(height), "The image is empty.");
            ArgumentNullException.ThrowIfNull(pixels);
            ArgumentNullException.ThrowIfNull(projection);
            if (pixels.Length != (long)width * height * BytesPerPixel)
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Expected {width} × {height} BGRA pixels."), nameof(pixels));

            Width = width;
            Height = height;
            this.pixels = pixels;
            Projection = projection;
        }

        public int Width { get; }
        public int Height { get; }
        public Projection.Projection Projection { get; }

        /// <summary>The same pixels read as drawn in <paramref name="projection"/>. They're shared, not copied.</summary>
        public MapImage WithProjection(Projection.Projection projection)
            => projection == Projection ? this : new MapImage(Width, Height, pixels, projection);

        /// <summary>One colour channel (<see cref="Blue"/>, <see cref="Green"/> or <see cref="Red"/>) from 0 to 1.</summary>
        public float GetChannel(float longitude, float latitude, int channel)
        {
            if ((uint)channel > Red)
                throw new ArgumentOutOfRangeException(nameof(channel));

            Locate(longitude, latitude, out int i00, out int i10, out int i01, out int i11, out Weights w);
            return w.Blend(pixels[i00 + channel], pixels[i10 + channel], pixels[i01 + channel], pixels[i11 + channel]) / 255f;
        }

        /// <summary>The mean of the red, green and blue channels, from 0 to 1.</summary>
        public float GetBrightness(float longitude, float latitude)
        {
            Locate(longitude, latitude, out int i00, out int i10, out int i01, out int i11, out Weights w);
            return w.Blend(Sum(i00), Sum(i10), Sum(i01), Sum(i11)) / (3 * 255f);
        }

        private int Sum(int i) => pixels[i + Blue] + pixels[i + Green] + pixels[i + Red];

        /// <summary>
        /// The map as a plate carrée texture no larger than <paramref name="maxSize"/> pixels on either side: BGRA,
        /// top row first, alpha opaque. A plate carrée map that fits is returned as it is, without a copy (it must
        /// not be changed). Otherwise it's resampled: shrunk to fit, keeping its shape, and, for any other
        /// projection, redrawn in plate carrée, with the background left out as <see cref="GetChannel"/> does.
        /// </summary>
        public (byte[] Pixels, int Width, int Height) ToPlateCarreeTexture(int maxSize)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxSize, 1);
            bool isPlateCarree = Projection == Model.Projection.Projections.PlateCarree;
            if (isPlateCarree && Width <= maxSize && Height <= maxSize)
                return (pixels, Width, Height);

            double scale = Math.Min(1.0, Math.Min((double)maxSize / Width, (double)maxSize / Height));
            int width = Math.Max(1, (int)Math.Floor(Width * scale)), height = Math.Max(1, (int)Math.Floor(Height * scale));
            byte[] texture = new byte[(long)width * height * BytesPerPixel];
            System.Threading.Tasks.Parallel.For(0, height, row =>
            {
                float latitude = 90f - (row + 0.5f) * 180f / height;
                for (int column = 0; column < width; column++)
                {
                    float longitude = (column + 0.5f) * 360f / width - 180f;
                    Locate(longitude, latitude, out int i00, out int i10, out int i01, out int i11, out Weights w);
                    long t = ((long)row * width + column) * BytesPerPixel;
                    for (int channel = Blue; channel <= Red; channel++)
                    {
                        float value = w.Blend(pixels[i00 + channel], pixels[i10 + channel], pixels[i01 + channel], pixels[i11 + channel]);
                        texture[t + channel] = (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
                    }
                    texture[t + 3] = 255;
                }
            });
            return (texture, width, height);
        }

        /// <summary>
        /// How much each of the four pixels around a sample counts. Normally that's the bilinear blend at (fx, fy),
        /// worked out as two steps of linear interpolation so that equal pixels give exactly their own value. Near a
        /// curved map's outline, it's explicit weights that leave the background out.
        /// </summary>
        private readonly struct Weights
        {
            private readonly float fx, fy, w00, w10, w01, w11;
            private readonly bool isMasked;

            public Weights(float fx, float fy)
            {
                this.fx = fx;
                this.fy = fy;
                w00 = w10 = w01 = w11 = 0;
                isMasked = false;
            }

            public Weights(float w00, float w10, float w01, float w11)
            {
                fx = fy = 0;
                (this.w00, this.w10, this.w01, this.w11) = (w00, w10, w01, w11);
                isMasked = true;
            }

            public float Blend(float v00, float v10, float v01, float v11)
            {
                if (isMasked)
                    return w00 * v00 + w10 * v10 + w01 * v01 + w11 * v11;
                float top = v00 + (v10 - v00) * fx;
                float bottom = v01 + (v11 - v01) * fx;
                return top + (bottom - top) * fy;
            }
        }

        /// <summary>
        /// Finds the four pixels around a coordinate (as byte offsets) and how much each counts.
        /// Pixel i covers [i, i + 1) of the image, so its centre is at i + 0.5. Rows clamp at the poles;
        /// columns wrap around if the projection does, and clamp otherwise.
        /// </summary>
        /// <remarks>
        /// A map whose outline isn't the whole image (Sinusoidal, Hammer, Mollweide) has background pixels around
        /// it, which aren't map data. Near the outline, some of the four pixels can be background: those are left
        /// out, and the others' weights scaled up to make 1. If all four are outside, which can happen just inside
        /// the outline where it cuts across a pixel, the plain blend is used, as nothing better is known.
        /// </remarks>
        private void Locate(float longitude, float latitude, out int i00, out int i10, out int i01, out int i11, out Weights weights)
        {
            Projection.CoordToImage(longitude, latitude, out float u, out float v);

            // Continuous pixel position, measured so that integer values are pixel centres.
            float x = (u + 1f) / 2f * Width - 0.5f;
            float y = (1f - v) / 2f * Height - 0.5f;

            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            int x1 = x0 + 1, y1 = y0 + 1;

            if (Projection.WrapsHorizontally)
            {
                x0 = Wrap(x0, Width);
                x1 = Wrap(x1, Width);
            }
            else
            {
                x0 = Math.Clamp(x0, 0, Width - 1);
                x1 = Math.Clamp(x1, 0, Width - 1);
            }
            y0 = Math.Clamp(y0, 0, Height - 1);
            y1 = Math.Clamp(y1, 0, Height - 1);

            int row0 = y0 * Width, row1 = y1 * Width;
            i00 = (row0 + x0) * BytesPerPixel;
            i10 = (row0 + x1) * BytesPerPixel;
            i01 = (row1 + x0) * BytesPerPixel;
            i11 = (row1 + x1) * BytesPerPixel;

            weights = new Weights(fx, fy);
            // A wrapping map fills its whole image: every pixel is map data.
            if (!Projection.WrapsHorizontally)
            {
                bool in00 = IsOnMap(x0, y0), in10 = IsOnMap(x1, y0), in01 = IsOnMap(x0, y1), in11 = IsOnMap(x1, y1);
                if (!(in00 && in10 && in01 && in11))
                {
                    float m00 = in00 ? (1 - fx) * (1 - fy) : 0, m10 = in10 ? fx * (1 - fy) : 0;
                    float m01 = in01 ? (1 - fx) * fy : 0, m11 = in11 ? fx * fy : 0;
                    float total = m00 + m10 + m01 + m11;
                    if (total > 0)
                        weights = new Weights(m00 / total, m10 / total, m01 / total, m11 / total);
                }
            }
        }

        /// <summary>True if the centre of pixel (column, row) is inside the projection's outline.</summary>
        private bool IsOnMap(int column, int row)
            => Projection.Contains((column + 0.5f) / Width * 2f - 1f, 1f - (row + 0.5f) / Height * 2f);

        private static int Wrap(int i, int n) => ((i % n) + n) % n;
    }
}
