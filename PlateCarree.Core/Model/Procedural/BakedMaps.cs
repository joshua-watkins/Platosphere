using System;
using System.IO;
using System.Numerics;

namespace PlateCarree.Model.Procedural
{
    /// <summary>
    /// Stage e: a world baked into plate carrée maps, each pixel's height and colour from the triangle of the mesh it
    /// falls in. They shade the relief between the vertices, feed a heightmap export, and can be written out as
    /// the three images a world from maps is made of.
    /// </summary>
    public sealed class BakedMaps
    {
        private BakedMaps(int width, int height)
        {
            Width = width;
            Height = height;
            Heights = new float[width * height];
            Bgra = new byte[width * height * 4];
        }

        public int Width { get; }
        public int Height { get; }

        /// <summary>Each pixel's height in km, row by row from the north.</summary>
        public float[] Heights { get; }

        /// <summary>Each pixel's colour, BGRA, row by row from the north.</summary>
        public byte[] Bgra { get; }

        /// <summary>The width that holds a mesh of this many vertices' detail, twice over: a power of two, from 1024 to 8192.</summary>
        public static int WidthFor(int vertices)
        {
            int width = 1024;
            while (width < 8192 && width < 2 * MathF.Sqrt(MathF.PI * vertices))
                width *= 2;
            return width;
        }

        /// <summary>
        /// Rasterizes the mesh. Each triangle is drawn in longitude and latitude, unwrapped across the date line; a pole
        /// at a corner takes the longitude between the other two, so the triangle fans out to the map's edge. Pixels no
        /// triangle covers (round a pole inside a triangle) take the values beside them in the row.
        /// </summary>
        internal static BakedMaps Bake(Vector3[] directions, int[] indices, float[] heights, float[] colours, int width)
        {
            int height = width / 2;
            BakedMaps maps = new BakedMaps(width, height);
            bool[] filled = new bool[width * height];
            float[] lon = new float[directions.Length], lat = new float[directions.Length];
            for (int i = 0; i < directions.Length; i++)
            {
                lon[i] = MathF.Atan2(directions[i].Y, directions[i].X) * 180f / MathF.PI;
                lat[i] = MathF.Asin(Math.Clamp(directions[i].Z, -1f, 1f)) * 180f / MathF.PI;
            }

            Span<float> x = stackalloc float[3], y = stackalloc float[3];
            Span<int> v = stackalloc int[3];
            for (int t = 0; t + 2 < indices.Length; t += 3)
            {
                (v[0], v[1], v[2]) = (indices[t], indices[t + 1], indices[t + 2]);
                int pole = -1;
                for (int k = 0; k < 3; k++)
                {
                    y[k] = lat[v[k]];
                    if (MathF.Abs(y[k]) > 89.999f)
                        pole = k;
                }
                // Unwrap the longitudes next to the first corner that isn't a pole.
                int first = pole == 0 ? 1 : 0;
                for (int k = 0; k < 3; k++)
                {
                    float l = lon[v[k]];
                    if (l - lon[v[first]] > 180) l -= 360;
                    if (l - lon[v[first]] < -180) l += 360;
                    x[k] = l;
                }
                if (pole >= 0)
                    x[pole] = (x[(pole + 1) % 3] + x[(pole + 2) % 3]) / 2;
                else if (MathF.Abs(Wrap(x[1] - x[0]) + Wrap(x[2] - x[1]) + Wrap(x[0] - x[2])) > 180)
                    continue; // The triangle goes round a pole; the rows near it are filled in afterwards.

                float denominator = (y[1] - y[2]) * (x[0] - x[2]) + (x[2] - x[1]) * (y[0] - y[2]);
                if (MathF.Abs(denominator) < 1e-12f)
                    continue;
                float minX = MathF.Min(x[0], MathF.Min(x[1], x[2])), maxX = MathF.Max(x[0], MathF.Max(x[1], x[2]));
                float minY = MathF.Min(y[0], MathF.Min(y[1], y[2])), maxY = MathF.Max(y[0], MathF.Max(y[1], y[2]));
                int column0 = (int)MathF.Floor((minX + 180) / 360 * width - 0.5f), column1 = (int)MathF.Ceiling((maxX + 180) / 360 * width - 0.5f);
                int row0 = Math.Max(0, (int)MathF.Floor((90 - maxY) / 180 * height - 0.5f)), row1 = Math.Min(height - 1, (int)MathF.Ceiling((90 - minY) / 180 * height - 0.5f));
                for (int row = row0; row <= row1; row++)
                {
                    float py = 90 - (row + 0.5f) * 180 / height;
                    for (int column = column0; column <= column1; column++)
                    {
                        float px = (column + 0.5f) * 360 / width - 180;
                        float a = ((y[1] - y[2]) * (px - x[2]) + (x[2] - x[1]) * (py - y[2])) / denominator;
                        float b = ((y[2] - y[0]) * (px - x[2]) + (x[0] - x[2]) * (py - y[2])) / denominator;
                        float c = 1 - a - b;
                        const float Edge = -1e-4f;
                        if (a < Edge || b < Edge || c < Edge)
                            continue;
                        int pixel = row * width + ((column % width) + width) % width;
                        maps.Heights[pixel] = a * heights[v[0]] + b * heights[v[1]] + c * heights[v[2]];
                        for (int channel = 0; channel < 3; channel++)
                        {
                            float value = a * colours[3 * v[0] + channel] + b * colours[3 * v[1] + channel] + c * colours[3 * v[2] + channel];
                            maps.Bgra[4 * pixel + 2 - channel] = (byte)Math.Clamp(MathF.Round(value * 255), 0, 255);
                        }
                        maps.Bgra[4 * pixel + 3] = 255;
                        filled[pixel] = true;
                    }
                }
            }
            maps.FillGaps(filled);
            return maps;
        }

        private static float Wrap(float degrees) => degrees > 180 ? degrees - 360 : degrees < -180 ? degrees + 360 : degrees;

        /// <summary>Unfilled pixels take the nearest filled one in their row (or, for an empty row, the nearest row).</summary>
        private void FillGaps(bool[] filled)
        {
            for (int row = 0; row < Height; row++)
            {
                int start = row * Width, any = -1;
                for (int column = 0; column < Width && any < 0; column++)
                    if (filled[start + column])
                        any = column;
                if (any < 0)
                    continue;
                // Round the row twice from a filled pixel, carrying the last filled value forward, then backward.
                int[] nearest = new int[Width];
                int[] distance = new int[Width];
                Array.Fill(distance, int.MaxValue);
                for (int pass = 0; pass < 2; pass++)
                {
                    int last = -1, lastDistance = 0;
                    for (int step = 0; step < 2 * Width; step++)
                    {
                        int column = pass == 0 ? (any + step) % Width : ((any - step) % Width + Width) % Width;
                        if (filled[start + column])
                            (last, lastDistance) = (column, 0);
                        else if (last >= 0 && ++lastDistance < distance[column])
                            (nearest[column], distance[column]) = (last, lastDistance);
                    }
                }
                for (int column = 0; column < Width; column++)
                    if (!filled[start + column])
                        CopyPixel(start + nearest[column], start + column);
            }
            // Rows with nothing at all (only right at a pole inside a triangle) copy the nearest row that has something.
            for (int row = 0; row < Height; row++)
            {
                if (RowHasAny(filled, row))
                    continue;
                for (int offset = 1; offset < Height; offset++)
                {
                    int other = row + (row < Height / 2 ? offset : -offset);
                    if (other >= 0 && other < Height && RowHasAny(filled, other))
                    {
                        for (int column = 0; column < Width; column++)
                            CopyPixel(other * Width + column, row * Width + column);
                        break;
                    }
                }
            }
        }

        private bool RowHasAny(bool[] filled, int row) => Array.IndexOf(filled, true, row * Width, Width) >= 0;

        private void CopyPixel(int from, int to)
        {
            Heights[to] = Heights[from];
            Array.Copy(Bgra, 4 * from, Bgra, 4 * to, 4);
        }

        /// <summary>The height in km at a longitude and latitude (degrees), interpolated between pixel centres, wrapping east to west.</summary>
        public float Elevation(float longitude, float latitude)
        {
            float fx = (longitude + 180) / 360 * Width - 0.5f, fy = Math.Clamp((90 - latitude) / 180 * Height - 0.5f, 0, Height - 1);
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy), y1 = Math.Min(y0 + 1, Height - 1);
            float tx = fx - x0, ty = fy - y0;
            int xa = ((x0 % Width) + Width) % Width, xb = (xa + 1) % Width;
            float top = Heights[y0 * Width + xa] * (1 - tx) + Heights[y0 * Width + xb] * tx;
            float bottom = Heights[y1 * Width + xa] * (1 - tx) + Heights[y1 * Width + xb] * tx;
            return top * (1 - ty) + bottom * ty;
        }

        /// <summary>The topography map: 16-bit grey, black at sea level and white at <paramref name="highest"/> km (the sea is black).</summary>
        public ushort[] Topography(float highest) => Levels(h => h / highest);

        /// <summary>The bathymetry map: 16-bit grey, black at sea level and white at <paramref name="deepest"/> km down (land is black).</summary>
        public ushort[] Bathymetry(float deepest) => Levels(h => deepest > 0 ? -h / deepest : 0);

        private ushort[] Levels(Func<float, float> level)
        {
            ushort[] values = new ushort[Heights.Length];
            for (int i = 0; i < values.Length; i++)
                values[i] = (ushort)Math.Clamp(MathF.Round(level(Heights[i]) * 65535), 0, 65535);
            return values;
        }

        /// <summary>
        /// Writes the three maps as PNGs beside each other, and a world setup (.xtw) that opens them From maps with the
        /// same ellipsoid and heights: "<paramref name="setupPath"/>" and "name topography.png" and so on. Returns
        /// the files written.
        /// </summary>
        public string[] WriteWorld(string setupPath, WorldSetup setup)
        {
            ArgumentNullException.ThrowIfNull(setup);
            string folder = Path.GetDirectoryName(Path.GetFullPath(setupPath)), name = Path.GetFileNameWithoutExtension(setupPath);
            string topography = Path.Combine(folder, name + " topography.png"), bathymetry = Path.Combine(folder, name + " bathymetry.png"), vegetation = Path.Combine(folder, name + " vegetation.png");
            using (FileStream stream = File.Create(topography))
                Export.PngWriter.WriteGrey16(stream, Topography(setup.Highest), Width, Height);
            using (FileStream stream = File.Create(bathymetry))
                Export.PngWriter.WriteGrey16(stream, Bathymetry(setup.Deepest), Width, Height);
            using (FileStream stream = File.Create(vegetation))
                Export.PngWriter.WriteRgbFromBgra(stream, Bgra, Width, Height);

            WorldSetup maps = setup.Clone();
            maps.Procedural = null;
            (maps.TopographyPath, maps.BathymetryPath, maps.VegetationPath) = (topography, bathymetry, vegetation);
            (maps.IsTopographyBrightHigh, maps.IsBathymetryBrightDeep) = (true, true);
            using (FileStream stream = File.Create(setupPath))
                maps.Save(stream, folder);
            return new[] { setupPath, topography, bathymetry, vegetation };
        }
    }
}
