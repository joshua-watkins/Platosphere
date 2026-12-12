using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Platosphere.Core.Model.Procedural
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

        /// <summary>Each map's width in pixels: twice its height, as plate carrée maps are.</summary>
        public int Width { get; }
        /// <summary>Each map's height in pixels.</summary>
        public int Height { get; }

        /// <summary>Each pixel's height in km, row by row from the north.</summary>
        public float[] Heights { get; }

        /// <summary>Each pixel's colour, BGRA, row by row from the north.</summary>
        public byte[] Bgra { get; }

        /// <summary>
        /// The width that holds four pixels across each of the mesh's triangles, so detail added between the vertices
        /// shows: a power of two, from 4096 to 8192.
        /// </summary>
        public static int WidthFor(int vertices)
        {
            int width = 4096;
            while (width < 8192 && width < 4 * MathF.Sqrt(MathF.PI * vertices))
                width *= 2;
            return width;
        }

        /// <summary>
        /// A pixel's height (km) and colour (RGB, 0 to 1), given its direction from the centre and where it falls in a
        /// triangle: the corners' vertices and their weights.
        /// </summary>
        internal delegate (float Height, Vector3 Colour) PixelSource(Vector3 direction, int v0, int v1, int v2, float a, float b, float c);

        /// <summary>
        /// Rasterizes the mesh, each pixel from <paramref name="source"/>. Each triangle is drawn in longitude and
        /// latitude, unwrapped across the date line; a pole at a corner takes the longitude between the other two, so
        /// the triangle fans out to the map's edge. Pixels no triangle covers (round a pole inside a triangle) take the
        /// values beside them in the row.
        /// </summary>
        internal static BakedMaps Bake(Vector3[] directions, int[] indices, int width, PixelSource source, System.Threading.CancellationToken cancellationToken = default)
        {
            System.Threading.Tasks.ParallelOptions parallel = new() { CancellationToken = cancellationToken };
            int height = width / 2;
            BakedMaps maps = new BakedMaps(width, height);
            int[] owner = new int[width * height];
            Array.Fill(owner, -1);
            float[] lon = new float[directions.Length], lat = new float[directions.Length];
            for (int i = 0; i < directions.Length; i++)
            {
                lon[i] = MathF.Atan2(directions[i].Y, directions[i].X) * 180f / MathF.PI;
                lat[i] = MathF.Asin(Math.Clamp(directions[i].Z, -1f, 1f)) * 180f / MathF.PI;
            }

            // Triangles in parallel, twice. Neighbours both cover the pixels on their shared edge, so first each
            // pixel goes to the last triangle (by index) that covers it; then only that triangle draws it. The maps
            // are then the same however the work is shared out.
            int triangles = indices.Length / 3;
            System.Threading.Tasks.Parallel.For(0, triangles, parallel, triangle => Raster(triangle, draw: false));
            System.Threading.Tasks.Parallel.For(0, triangles, parallel, triangle => Raster(triangle, draw: true));
            bool[] filled = new bool[owner.Length];
            for (int i = 0; i < owner.Length; i++)
                filled[i] = owner[i] >= 0;
            maps.FillGaps(filled);
            return maps;

            void Raster(int triangle, bool draw)
            {
                int t = 3 * triangle;
                Span<float> x = stackalloc float[3], y = stackalloc float[3];
                Span<int> v = stackalloc int[3];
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
                    return; // The triangle goes round a pole; the rows near it are filled in afterwards.

                float denominator = (y[1] - y[2]) * (x[0] - x[2]) + (x[2] - x[1]) * (y[0] - y[2]);
                if (MathF.Abs(denominator) < 1e-12f)
                    return;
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
                        if (!draw)
                        {
                            int was;
                            while ((was = owner[pixel]) < triangle && System.Threading.Interlocked.CompareExchange(ref owner[pixel], triangle, was) != was)
                            {
                            }
                            continue;
                        }
                        if (owner[pixel] != triangle)
                            continue;
                        float pLon = px * MathF.PI / 180, pLat = py * MathF.PI / 180;
                        Vector3 direction = new Vector3(MathF.Cos(pLat) * MathF.Cos(pLon), MathF.Cos(pLat) * MathF.Sin(pLon), MathF.Sin(pLat));
                        (float h, Vector3 colour) = source(direction, v[0], v[1], v[2], Math.Max(a, 0), Math.Max(b, 0), Math.Max(c, 0));
                        maps.Heights[pixel] = h;
                        maps.Bgra[4 * pixel] = ToByte(colour.Z);
                        maps.Bgra[4 * pixel + 1] = ToByte(colour.Y);
                        maps.Bgra[4 * pixel + 2] = ToByte(colour.X);
                        maps.Bgra[4 * pixel + 3] = 255;
                    }
                }
            }
        }

        /// <summary>
        /// Draws a line in <paramref name="colour"/> along the great circle between two directions, <paramref name="radius"/>
        /// pixels wide either side of its centre, with soft edges. Only the colours change, not the heights.
        /// </summary>
        internal void DrawLine(Vector3 from, Vector3 to, Vector3 colour, float radius)
        {
            float angle = MathF.Acos(Math.Clamp(Vector3.Dot(from, to), -1f, 1f));
            int steps = (int)MathF.Ceiling(angle / (MathF.PI / Height) * 2) + 1;
            int reach = (int)MathF.Ceiling(radius + 0.5f);
            for (int s = 0; s <= steps; s++)
            {
                Vector3 p = Vector3.Normalize(Vector3.Lerp(from, to, s / (float)steps));
                float fx = (MathF.Atan2(p.Y, p.X) / MathF.PI + 1) / 2 * Width - 0.5f;
                float fy = (0.5f - MathF.Asin(Math.Clamp(p.Z, -1f, 1f)) / MathF.PI) * Height - 0.5f;
                for (int dy = -reach; dy <= reach; dy++)
                {
                    int row = (int)MathF.Round(fy) + dy;
                    if (row < 0 || row >= Height)
                        continue;
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int column = (int)MathF.Round(fx) + dx;
                        float distance = MathF.Sqrt((column - fx) * (column - fx) + (row - fy) * (row - fy));
                        float cover = Math.Clamp(radius + 0.5f - distance, 0, 1);
                        if (cover <= 0)
                            continue;
                        int pixel = 4 * (row * Width + ((column % Width) + Width) % Width);
                        Blend(pixel, colour.Z, cover);
                        Blend(pixel + 1, colour.Y, cover);
                        Blend(pixel + 2, colour.X, cover);
                    }
                }
            }
        }

        /// <summary>
        /// Marks a disc <paramref name="radius"/> pixels round a direction in <paramref name="cover"/> (one byte a
        /// pixel), with a soft edge; where discs overlap the pixel keeps the most any gave it, so a line drawn as many
        /// discs is even.
        /// </summary>
        internal void Stamp(byte[] cover, Vector3 p, float radius)
        {
            float fx = (MathF.Atan2(p.Y, p.X) / MathF.PI + 1) / 2 * Width - 0.5f;
            float fy = (0.5f - MathF.Asin(Math.Clamp(p.Z, -1f, 1f)) / MathF.PI) * Height - 0.5f;
            int reach = (int)MathF.Ceiling(radius + 0.5f);
            for (int dy = -reach; dy <= reach; dy++)
            {
                int row = (int)MathF.Round(fy) + dy;
                if (row < 0 || row >= Height)
                    continue;
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int column = (int)MathF.Round(fx) + dx;
                    float distance = MathF.Sqrt((column - fx) * (column - fx) + (row - fy) * (row - fy));
                    byte value = (byte)MathF.Round(Math.Clamp(radius + 0.5f - distance, 0, 1) * 255);
                    int pixel = row * Width + ((column % Width) + Width) % Width;
                    if (value > cover[pixel])
                        cover[pixel] = value;
                }
            }
        }

        /// <summary>
        /// Draws water over the land where <paramref name="cover"/> marks it, and, if <paramref name="carve"/>, cuts a
        /// channel a few tens of metres deep into the heights there, so the shading follows the river.
        /// </summary>
        internal void ApplyWater(byte[] cover, Vector3 colour, bool carve)
        {
            System.Threading.Tasks.Parallel.For(0, Height, row =>
            {
                for (int pixel = row * Width; pixel < (row + 1) * Width; pixel++)
                {
                    if (cover[pixel] == 0 || Heights[pixel] <= 0)
                        continue;
                    float amount = cover[pixel] / 255f;
                    Blend(4 * pixel, colour.Z, amount);
                    Blend(4 * pixel + 1, colour.Y, amount);
                    Blend(4 * pixel + 2, colour.X, amount);
                    if (carve)
                        Heights[pixel] = Math.Max(Heights[pixel] - 0.04f * amount, Math.Min(Heights[pixel], 0.0005f));
                }
            });
        }

        private void Blend(int index, float value, float cover)
            => Bgra[index] = (byte)Math.Clamp(MathF.Round(Bgra[index] + (value * 255 - Bgra[index]) * cover), 0, 255);

        private static byte ToByte(float value) => (byte)Math.Clamp(MathF.Round(value * 255), 0, 255);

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
        /// Writes the three maps as PNGs beside each other, and a world setup (.pxw) that opens them From maps with the
        /// same ellipsoid and heights: "<paramref name="setupPath"/>" and "name topography.png" and so on. Each of
        /// <paramref name="layers"/> (BGRA, this map's size, keyed by a name such as "biomes") is written beside them
        /// as "name biomes.png", for reference: the setup doesn't use them. Returns the files written.
        /// </summary>
        public string[] WriteWorld(string setupPath, WorldSetup setup, IEnumerable<KeyValuePair<string, byte[]>> layers = null)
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
            List<string> written = new List<string> { setupPath, topography, bathymetry, vegetation };
            foreach ((string layer, byte[] pixels) in layers ?? Enumerable.Empty<KeyValuePair<string, byte[]>>())
            {
                if (pixels == null || pixels.Length != Bgra.Length)
                    throw new ArgumentException($"The {layer} layer isn't the size of the map.", nameof(layers));
                string file = Path.Combine(folder, name + " " + layer + ".png");
                using (FileStream stream = File.Create(file))
                    Export.PngWriter.WriteRgbFromBgra(stream, pixels, Width, Height);
                written.Add(file);
            }

            WorldSetup maps = setup.Clone();
            maps.Procedural = null;
            (maps.TopographyPath, maps.BathymetryPath, maps.VegetationPath) = (topography, bathymetry, vegetation);
            (maps.IsTopographyBrightHigh, maps.IsBathymetryBrightDeep) = (true, true);
            using (FileStream stream = File.Create(setupPath))
                maps.Save(stream, folder);
            return written.ToArray();
        }
    }
}
