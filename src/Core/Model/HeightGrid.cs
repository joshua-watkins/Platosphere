using System;
using System.Threading;
using System.Threading.Tasks;

namespace Platosphere.Core.Model
{
    /// <summary>
    /// A world's heights sampled on a plate carrée grid, for shading its relief in the view: 16 bits each, from a
    /// fixed lowest to highest height.
    /// </summary>
    public static class HeightGrid
    {
        /// <summary>
        /// The grid that holds the detail of a map <paramref name="mapWidth"/> pixels wide: as wide as the map and
        /// half as tall, like a plate carrée map, and no more than <paramref name="maxSize"/> on either side.
        /// </summary>
        public static (int Width, int Height) SizeFor(int mapWidth, int maxSize)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(mapWidth, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxSize, 2);
            int width = Math.Clamp(mapWidth, 2, maxSize);
            return (width, width / 2);
        }

        /// <summary>
        /// Samples <paramref name="elevation"/> (taking longitude and latitude in degrees) at the centre of each cell,
        /// row by row from the north: 0 is <paramref name="minimum"/> or below, 65535 <paramref name="maximum"/> or
        /// above. CPU-bound: run it off the UI thread.
        /// </summary>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
        public static ushort[] Sample(Func<float, float, float> elevation, int width, int height, float minimum, float maximum,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(elevation);
            ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
            if (!(maximum > minimum))
                throw new ArgumentOutOfRangeException(nameof(maximum), maximum, "The maximum must be above the minimum.");

            ushort[] heights = new ushort[(long)width * height];
            float scale = 65535 / (maximum - minimum);
            Parallel.For(0, height, new ParallelOptions { CancellationToken = cancellationToken }, row =>
            {
                float latitude = 90f - (row + 0.5f) * 180f / height;
                for (int column = 0; column < width; column++)
                {
                    float longitude = (column + 0.5f) * 360f / width - 180f;
                    float value = (elevation(longitude, latitude) - minimum) * scale;
                    heights[(long)row * width + column] = (ushort)Math.Clamp(MathF.Round(value), 0, 65535);
                }
            });
            return heights;
        }
    }
}
