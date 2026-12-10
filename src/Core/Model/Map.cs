using System;
using System.Threading.Tasks;

namespace Platosphere.Core.Model
{
    /// <summary>
    /// A map of a whole world and the projection it's drawn in, sampled by geographic coordinate. Samples are
    /// bilinearly interpolated between pixel centres. Immutable, so it's safe to sample from several threads.
    /// </summary>
    /// <remarks>
    /// A map is one image (<see cref="MapImage"/>) or a grid of tiles (<see cref="TiledMap"/>). Either way it's
    /// read as one image <see cref="Width"/> by <see cref="Height"/> pixels; each kind says what a pixel holds.
    /// </remarks>
    public abstract class Map
    {
        /// <summary>Channels for <see cref="GetChannel"/>, in the order of a BGRA pixel's bytes.</summary>
        public const int Blue = 0, Green = 1, Red = 2;

        /// <summary>Passed to <see cref="Pixel"/> for the mean of the red, green and blue channels.</summary>
        protected internal const int Brightness = -1;

        /// <summary>A map of <paramref name="width"/> × <paramref name="height"/> pixels drawn in <paramref name="projection"/>.</summary>
        protected Map(int width, int height, Projection.Projection projection)
        {
            if (width < 1 || height < 1)
                throw new ArgumentOutOfRangeException(width < 1 ? nameof(width) : nameof(height), "The image is empty.");
            ArgumentNullException.ThrowIfNull(projection);
            Width = width;
            Height = height;
            Projection = projection;
        }

        /// <summary>The map's width in pixels.</summary>
        public int Width { get; }

        /// <summary>The map's height in pixels.</summary>
        public int Height { get; }

        /// <summary>The projection the map is drawn in, which says where each longitude and latitude falls on it.</summary>
        public Projection.Projection Projection { get; }

        /// <summary>The same pixels read as drawn in <paramref name="projection"/>. They're shared, not copied.</summary>
        public abstract Map WithProjection(Projection.Projection projection);

        /// <summary>
        /// Pixel (<paramref name="x"/>, <paramref name="y"/>) of the whole map, counted from the top left: one
        /// channel (<see cref="Blue"/>, <see cref="Green"/> or <see cref="Red"/>), or <see cref="Brightness"/>, from
        /// 0 to 1. A greyscale map gives its grey for every channel.
        /// </summary>
        protected internal abstract float Pixel(int x, int y, int channel);

        /// <summary>One colour channel (<see cref="Blue"/>, <see cref="Green"/> or <see cref="Red"/>) from 0 to 1.</summary>
        public float GetChannel(float longitude, float latitude, int channel)
        {
            if ((uint)channel > Red)
                throw new ArgumentOutOfRangeException(nameof(channel));
            return Sample(longitude, latitude, channel);
        }

        /// <summary>The mean of the red, green and blue channels, from 0 to 1; a greyscale map's grey.</summary>
        public float GetBrightness(float longitude, float latitude) => Sample(longitude, latitude, Brightness);

        private float Sample(float longitude, float latitude, int channel)
        {
            Locate(longitude, latitude, out int x0, out int x1, out int y0, out int y1, out Weights w);
            return w.Blend(Pixel(x0, y0, channel), Pixel(x1, y0, channel), Pixel(x0, y1, channel), Pixel(x1, y1, channel));
        }

        /// <summary>
        /// The map as a plate carrée texture no larger than <paramref name="maxSize"/> pixels on either side: BGRA,
        /// top row first, alpha opaque. A plate carrée map that's shrunk averages every pixel a texture pixel covers,
        /// so fine detail blends rather than flickering. Any other projection is redrawn in plate carrée, sampled as
        /// <see cref="GetChannel"/> does, background left out. CPU-bound: run it off the UI thread.
        /// </summary>
        public virtual (byte[] Pixels, int Width, int Height) ToPlateCarreeTexture(int maxSize)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxSize, 1);
            double scale = Math.Min(1.0, Math.Min((double)maxSize / Width, (double)maxSize / Height));
            int width = Math.Max(1, (int)Math.Floor(Width * scale)), height = Math.Max(1, (int)Math.Floor(Height * scale));
            byte[] texture = new byte[(long)width * height * 4];
            bool isPlateCarree = Projection == Model.Projection.Projections.PlateCarree;
            Parallel.For(0, height, row =>
            {
                Span<float> sum = stackalloc float[3];
                // The rows of the map this texture row covers (plate carrée only).
                int top = (int)((long)row * Height / height), bottom = Math.Max(top + 1, (int)((long)(row + 1) * Height / height));
                for (int column = 0; column < width; column++)
                {
                    long t = ((long)row * width + column) * 4;
                    if (isPlateCarree)
                    {
                        int left = (int)((long)column * Width / width), right = Math.Max(left + 1, (int)((long)(column + 1) * Width / width));
                        sum.Clear();
                        for (int y = top; y < bottom; y++)
                            for (int x = left; x < right; x++)
                                for (int channel = Blue; channel <= Red; channel++)
                                    sum[channel] += Pixel(x, y, channel);
                        float count = (bottom - top) * (right - left);
                        for (int channel = Blue; channel <= Red; channel++)
                            texture[t + channel] = ToByte(sum[channel] / count);
                    }
                    else
                    {
                        float latitude = 90f - (row + 0.5f) * 180f / height, longitude = (column + 0.5f) * 360f / width - 180f;
                        for (int channel = Blue; channel <= Red; channel++)
                            texture[t + channel] = ToByte(Sample(longitude, latitude, channel));
                    }
                    texture[t + 3] = 255;
                }
            });
            return (texture, width, height);
        }

        private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);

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
        /// Finds the four pixels around a coordinate and how much each counts. Pixel i covers [i, i + 1) of the
        /// image, so its centre is at i + 0.5. Rows clamp at the poles; columns wrap around if the projection does,
        /// and clamp otherwise.
        /// </summary>
        /// <remarks>
        /// A map whose outline isn't the whole image (Sinusoidal, Hammer, Mollweide) has background pixels around
        /// it, which aren't map data. Near the outline, some of the four pixels can be background: those are left
        /// out, and the others' weights scaled up to make 1. If all four are outside, which can happen just inside
        /// the outline where it cuts across a pixel, the plain blend is used, as nothing better is known.
        /// </remarks>
        private void Locate(float longitude, float latitude, out int x0, out int x1, out int y0, out int y1, out Weights weights)
        {
            Projection.CoordToImage(longitude, latitude, out float u, out float v);

            // Continuous pixel position, measured so that integer values are pixel centres.
            float x = (u + 1f) / 2f * Width - 0.5f;
            float y = (1f - v) / 2f * Height - 0.5f;

            x0 = (int)MathF.Floor(x);
            y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            x1 = x0 + 1;
            y1 = y0 + 1;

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
