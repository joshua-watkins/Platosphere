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

        /// <summary>One colour channel (<see cref="Blue"/>, <see cref="Green"/> or <see cref="Red"/>) from 0 to 1.</summary>
        public float GetChannel(float longitude, float latitude, int channel)
        {
            if ((uint)channel > Red)
                throw new ArgumentOutOfRangeException(nameof(channel));

            Locate(longitude, latitude, out int i00, out int i10, out int i01, out int i11, out float fx, out float fy);
            return Blend(pixels[i00 + channel], pixels[i10 + channel], pixels[i01 + channel], pixels[i11 + channel], fx, fy) / 255f;
        }

        /// <summary>The mean of the red, green and blue channels, from 0 to 1.</summary>
        public float GetBrightness(float longitude, float latitude)
        {
            Locate(longitude, latitude, out int i00, out int i10, out int i01, out int i11, out float fx, out float fy);
            return Blend(Sum(i00), Sum(i10), Sum(i01), Sum(i11), fx, fy) / (3 * 255f);
        }

        private int Sum(int i) => pixels[i + Blue] + pixels[i + Green] + pixels[i + Red];

        private static float Blend(float v00, float v10, float v01, float v11, float fx, float fy)
        {
            float top = v00 + (v10 - v00) * fx;
            float bottom = v01 + (v11 - v01) * fx;
            return top + (bottom - top) * fy;
        }

        /// <summary>
        /// Finds the four pixels around a coordinate (as byte offsets) and the weights between them.
        /// Pixel i covers [i, i + 1) of the image, so its centre is at i + 0.5. Rows clamp at the poles;
        /// columns wrap around if the projection does, and clamp otherwise.
        /// </summary>
        private void Locate(float longitude, float latitude, out int i00, out int i10, out int i01, out int i11, out float fx, out float fy)
        {
            Projection.CoordToImage(longitude, latitude, out float u, out float v);

            // Continuous pixel position, measured so that integer values are pixel centres.
            float x = (u + 1f) / 2f * Width - 0.5f;
            float y = (1f - v) / 2f * Height - 0.5f;

            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            fx = x - x0;
            fy = y - y0;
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
        }

        private static int Wrap(int i, int n) => ((i % n) + n) % n;
    }
}
