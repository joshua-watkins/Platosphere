using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;

namespace Platosphere.Core.Model.Procedural
{
    /// <summary>What a procedural world's map can show.</summary>
    public enum MapLayer
    {
        /// <summary>The ground as seen from orbit, with rivers and lakes.</summary>
        Terrain,
        /// <summary>Each biome in a colour of its own, for the legend.</summary>
        Biomes,
        /// <summary>The year's mean temperature.</summary>
        Temperature,
        /// <summary>Rain in a year.</summary>
        Rainfall,
        /// <summary>How much warmer or colder than its latitude the sea is, and the currents that make it so.</summary>
        Currents,
        /// <summary>The ground under a typical year's cloud.</summary>
        Clouds,
    }

    /// <summary>About the map layers.</summary>
    public static class MapLayers
    {
        /// <summary>How a layer's file is named when exported: "biomes", "ocean currents" and so on.</summary>
        public static string FileName(MapLayer layer) => layer switch
        {
            MapLayer.Currents => "ocean currents",
            _ => layer.ToString().ToLowerInvariant(),
        };
    }

    /// <summary>What generating a world is doing, and roughly how far along it is, from 0 to 1.</summary>
    public readonly record struct GenerationProgress(string Stage, double Fraction);

    /// <summary>A line of a map's legend: a colour and what it stands for.</summary>
    public sealed record LegendEntry(string Label, byte Red, byte Green, byte Blue)
    {
        internal static LegendEntry Of(string label, int rgb) => new LegendEntry(label, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        internal static LegendEntry Of(string label, Vector3 colour) => new LegendEntry(label, Byte(colour.X), Byte(colour.Y), Byte(colour.Z));
        private static byte Byte(float value) => (byte)Math.Clamp(MathF.Round(value * 255), 0, 255);
    }

    /// <summary>
    /// What generating a procedural world gives: each vertex's height and colour, the maps if baked, and how long each
    /// stage took. The other layers of the map are baked when they're first asked for.
    /// </summary>
    public sealed class ProceduralWorld
    {
        private readonly Func<MapLayer, byte[]> bake;
        private readonly Func<MapLayer, IReadOnlyList<LegendEntry>> legend;

        internal ProceduralWorld(float[] elevations, float[] colours, BakedMaps maps, string timings, Func<MapLayer, byte[]> bake, Func<MapLayer, IReadOnlyList<LegendEntry>> legend)
        {
            (Elevations, Colours, Maps, Timings) = (elevations, colours, maps, timings);
            (this.bake, this.legend) = (bake, legend);
        }

        /// <summary>Each vertex's height in kilometres, in the order of <see cref="World.World.GetVertexBuffer"/>.</summary>
        internal float[] Elevations { get; }

        /// <summary>r, g, b from 0 to 1 per vertex.</summary>
        internal float[] Colours { get; }

        /// <summary>The world baked into plate carrée maps, or null when <see cref="ProceduralSettings.Bake"/> is off.</summary>
        public BakedMaps Maps { get; }

        /// <summary>How long each stage took, for tuning.</summary>
        internal string Timings { get; }

        /// <summary>The layers this world's map can show: all of them with a climate, only the terrain without.</summary>
        public IReadOnlyList<MapLayer> Layers { get; internal init; } = new[] { MapLayer.Terrain };

        /// <summary>
        /// A layer of the map, BGRA, the size of <see cref="Maps"/>, top row first; null without maps. Each but the
        /// terrain takes a moment to bake, so it's best asked for off the UI thread, and kept.
        /// </summary>
        public byte[] Bake(MapLayer layer) => Maps == null ? null : layer == MapLayer.Terrain || !Layers.Contains(layer) ? Maps.Bgra : bake(layer);

        /// <summary>What a layer's colours stand for.</summary>
        public IReadOnlyList<LegendEntry> Legend(MapLayer layer) => legend(layer);
    }

    /// <summary>
    /// Makes a world from scratch, on a mesh, by running the chosen stages in turn:
    /// <list type="number">
    /// <item>a, noise, and b, plates, make raw relief (added together when both run);</item>
    /// <item>it's shaped into heights: sea level for the land share, then land and sea floor scaled to the highest and deepest;</item>
    /// <item>c, climate, gives the ocean's currents, temperature, rain and cloud;</item>
    /// <item>d, erosion, wears the land down, with the climate's rain if there is one;</item>
    /// <item>rivers gather the rain that runs off, and lakes fill basins;</item>
    /// <item>the ground is coloured, by biome with a climate or by height and latitude without;</item>
    /// <item>e, baking, draws it all into plate carrée maps.</item>
    /// </list>
    /// With neither a nor b, the world is a smooth sea floor. Every stage follows the seed, so the same settings
    /// make the same world.
    /// </summary>
    internal static class Generator
    {
        /// <param name="world">The mesh to build on, before maps or heights are applied.</param>
        /// <param name="radius">The world's mean radius in km, for distances.</param>
        /// <param name="tilt">Axial tilt in degrees, for the climate.</param>
        /// <param name="progress">Told what each stage does as it starts, such as "Tectonic plates", and how far along that is.</param>
        public static ProceduralWorld Generate(World.World world, ProceduralSettings settings, float radius, float highest, float deepest, float tilt, IProgress<GenerationProgress> progress = null,
            System.Threading.CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(world);
            ArgumentNullException.ThrowIfNull(settings);
            if (settings.Validate() is string error)
                throw new ArgumentException(error, nameof(settings));

            System.Text.StringBuilder timings = new System.Text.StringBuilder();
            Stopwatch clock = Stopwatch.StartNew();
            void Time(string stage)
            {
                timings.Append(System.Globalization.CultureInfo.InvariantCulture, $"{stage} {clock.ElapsedMilliseconds} ms; ");
                clock.Restart();
            }

            // How far along each stage starts: their weights are about their times on Earth-like settings, in
            // seconds at resolution 8, with erosion's growing with its passes.
            bool erodes = settings.Erosion && settings.ErosionPasses > 0, relieved = settings.Noise || settings.Plates;
            const float NoiseTime = 0.25f, PlatesTime = 0.65f, ClimateTime = 1f, ErosionPassTime = 0.015f, ReclimateTime = 0.5f, RiversTime = 0.05f, BiomesTime = 0.05f, BakeTime = 0.65f;
            float total = (settings.Noise ? NoiseTime : 0) + (settings.Plates ? PlatesTime : 0) + (settings.Climate ? ClimateTime : 0)
                + (erodes ? ErosionPassTime * settings.ErosionPasses + (settings.Climate ? ReclimateTime : 0) : 0)
                + (relieved ? RiversTime : 0) + BiomesTime + (settings.Bake ? BakeTime : 0);
            float done = 0;
            void Report(string stage, float time)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new GenerationProgress(stage, done / total));
                done += time;
            }

            Planet planet = new Planet(world.GetDirections(), world.GetIndexBuffer(), radius);
            float[] relief = new float[planet.Count];
            if (settings.Noise)
            {
                Report("Noise: hills and basins", NoiseTime);
                float[] noise = NoiseStage.Relief(planet, settings);
                // On its own, noise is the relief; with plates, it's the detail on them.
                float weight = settings.Plates ? 0.7f : 1f;
                for (int i = 0; i < relief.Length; i++)
                    relief[i] += weight * noise[i];
                Time("a noise");
            }
            if (settings.Plates)
            {
                Report("Tectonic plates: continents and mountains", PlatesTime);
                float[] plates = PlateStage.Relief(planet, settings, out _, cancellationToken);
                for (int i = 0; i < relief.Length; i++)
                    relief[i] += plates[i];
                Time("b plates");
            }
            bool hasRelief = relieved;
            if (hasRelief)
                Shaping.Apply(planet, relief, settings.LandShare, highest, deepest);
            else
                Array.Fill(planet.Height, -Math.Min(deepest, 4f)); // No relief: an even sea floor.
            if (settings.Climate)
            {
                Report("Climate: ocean currents, temperature, rain and cloud", ClimateTime);
                ClimateStage.Apply(planet, tilt, settings.Seed, cancellationToken);
                Time("c climate");
            }
            if (erodes)
            {
                Report("Erosion: valleys and basins", ErosionPassTime * settings.ErosionPasses);
                ErosionStage.Apply(planet, settings.ErosionPasses, cancellationToken);
                if (settings.Climate)
                {
                    Report("Climate, on the eroded ground", ReclimateTime);
                    ClimateStage.Apply(planet, tilt, settings.Seed, cancellationToken); // The temperatures follow the new heights.
                }
                Time("d erosion");
            }
            if (!settings.Climate)
                ClimateStage.ApplyPlain(planet, tilt);
            if (hasRelief)
            {
                Report("Rivers and lakes", RiversTime);
                HydrologyStage.Apply(planet);
                Time("rivers");
            }
            Report("Biomes", BiomesTime);
            float[] colours = Colouring.Apply(planet);
            Dictionary<Biome, float> shares = Shares(planet);

            BakedMaps maps = null;
            Func<MapLayer, byte[]> bake = _ => null;
            if (settings.Bake)
            {
                Report("Baking the maps", BakeTime);
                int width = BakedMaps.WidthFor(planet.Count);
                Func<Vector3, int, int, int, float, float, float, Sample> sampler = Sampler(planet, settings, width);
                maps = BakedMaps.Bake(planet.Directions, planet.Indices, width, Source(sampler, MapLayer.Terrain), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                byte[] water = planet.Flow != null ? Rivers(planet, settings.Seed, maps) : null;
                if (water != null)
                    maps.ApplyWater(water, Hex(Colouring.WaterColour), carve: true);
                bake = layer => BakeLayer(planet, settings.Seed, maps, sampler, water, layer);
                Time("e bake");
            }
            cancellationToken.ThrowIfCancellationRequested();
            return new ProceduralWorld(planet.Height, colours, maps, timings.ToString().TrimEnd(' ', ';'), bake, layer => Legend(layer, shares))
            {
                Layers = settings.Climate ? Enum.GetValues<MapLayer>() : new[] { MapLayer.Terrain, MapLayer.Biomes },
            };
        }

        private static Vector3 Hex(int rgb) => new Vector3((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>What a baked pixel is: the fields at it, with detail finer than the mesh.</summary>
        private readonly record struct Sample(Vector3 Direction, float Height, bool IsLake, float Annual, float Swing, float Rain, float Cloud, float SeaAnomaly, float Noise);

        /// <summary>
        /// Each baked pixel: the fields interpolated from the triangle's corners, then detail finer than the mesh can
        /// hold. Fractal noise from the triangles' size down to the pixels' roughens the ground and the coastline;
        /// in the mountains it's ridged, for crests and valleys. Temperature follows the detailed height, so snow
        /// lines and tree lines follow the ridges. A gentle noise in temperature and rain makes the borders between
        /// biomes wander.
        /// </summary>
        private static Func<Vector3, int, int, int, float, float, float, Sample> Sampler(Planet planet, ProceduralSettings settings, int width)
        {
            float spacing = MathF.Sqrt(4 * MathF.PI / planet.Count); // Between vertices, in radians.
            float pixel = 2 * MathF.PI / width;
            int octaves = Math.Clamp((int)MathF.Ceiling(MathF.Log2(spacing / pixel)) + 1, 1, 8);
            Noise ground = new Noise(settings.Seed, 7), jitter = new Noise(settings.Seed, 8);
            float roughness = 0.08f + 0.3f * settings.Roughness;
            float[] h = planet.Height, rain = planet.Rain, summer = planet.Summer, winter = planet.Winter, cloud = planet.Cloud;
            bool[] lakes = planet.Lake;
            // Temperatures as at sea level, so they can follow the pixel's own height; the sea's difference from its latitude's.
            float[] seaLevel = new float[planet.Count], anomaly = new float[planet.Count];
            for (int i = 0; i < planet.Count; i++)
            {
                seaLevel[i] = planet.Temperature[i] + 6.5f * Math.Max(0, h[i]);
                anomaly[i] = planet.Ocean != null && h[i] <= 0 ? planet.Ocean.AnomalyNear(planet.Directions[i]) : 0;
            }

            return (p, v0, v1, v2, a, b, c) =>
            {
                float Mix(float[] field) => a * field[v0] + b * field[v1] + c * field[v2];
                float height = Mix(h);
                float noise = jitter.Fractal(p, 3, 0.5f, 1 / spacing);
                float lake = lakes == null ? 0 : (lakes[v0] ? a : 0) + (lakes[v1] ? b : 0) + (lakes[v2] ? c : 0);
                bool isLake = lake + 0.3f * noise >= 0.5f && height > 0; // Shores that wander, not the triangles' edges.
                if (isLake)
                {
                    // A lake's surface is flat.
                }
                else if (height > 0)
                {
                    float mountains = Math.Clamp((height - 0.8f) / 2.2f, 0, 1);
                    float detail = ground.Fractal(p, octaves, 0.5f, 1 / spacing);
                    if (mountains > 0)
                        detail = (1 - mountains) * detail + mountains * ground.Ridged(p + new Vector3(5.5f, 0, 0), octaves, 0.5f, 1 / spacing);
                    // Gentle on low coasts, so they don't break into specks; strong in the mountains, so they have valleys.
                    height += detail * (roughness * (0.1f + 0.2f * Math.Min(1, height / 0.1f) + 0.6f * MathF.Sqrt(height)) + mountains * 0.2f * height);
                }
                else
                    height += ground.Fractal(p, octaves, 0.5f, 1 / spacing) * (0.015f - 0.05f * height);

                float annual = Mix(seaLevel) - 6.5f * Math.Max(0, height) + 1.5f * noise;
                return new Sample(p, height, isLake, annual, (Mix(summer) - Mix(winter)) / 2, Mix(rain) * (1 + 0.2f * noise), Mix(cloud), Mix(anomaly), noise);
            };
        }

        /// <summary>The pixels of a layer, from the samples.</summary>
        private static BakedMaps.PixelSource Source(Func<Vector3, int, int, int, float, float, float, Sample> sampler, MapLayer layer)
            => (p, v0, v1, v2, a, b, c) =>
            {
                Sample s = sampler(p, v0, v1, v2, a, b, c);
                return (s.Height, layer switch
                {
                    MapLayer.Biomes => Hex(Colouring.OnMap(Classify(s, 0, 1))),
                    MapLayer.Temperature => MapStyle.Temperature(s.Annual),
                    MapLayer.Rainfall => MapStyle.Rainfall(s.Rain),
                    MapLayer.Currents => s.Height > 0 || s.IsLake ? MapStyle.Land(Terrain(s)) : MapStyle.Anomaly(s.SeaAnomaly),
                    MapLayer.Clouds => new Vector3(s.Cloud, 0, 0), // Its cover, laid over the terrain afterwards.
                    _ => Terrain(s),
                });
            };

        private static Biome Classify(Sample s, float dt, float dr)
            => Colouring.Classify(s.Height, s.IsLake, s.Annual + dt, s.Annual + dt + s.Swing, s.Annual + dt - s.Swing, s.Rain * dr);

        /// <summary>The ground's colour: the biomes of four nearby climates blended, so the borders between them are soft.</summary>
        private static Vector3 Terrain(Sample s)
        {
            Vector3 colour = Vector3.Zero;
            for (int k = 0; k < 4; k++)
                colour += Colouring.Colour(Classify(s, k < 2 ? -1.2f : 1.2f, k % 2 == 0 ? 0.88f : 1.12f), s.Height);
            return colour / 4 * (1 + 0.04f * s.Noise);
        }

        private static byte[] BakeLayer(Planet planet, int seed, BakedMaps terrain, Func<Vector3, int, int, int, float, float, float, Sample> sampler, byte[] water, MapLayer layer)
        {
            BakedMaps maps = BakedMaps.Bake(planet.Directions, planet.Indices, terrain.Width, Source(sampler, layer));
            switch (layer)
            {
                case MapLayer.Biomes:
                    if (water != null)
                        maps.ApplyWater(water, Hex(Colouring.OnMap(Biome.Lake)), carve: false);
                    break;
                case MapLayer.Currents:
                    if (planet.Ocean != null)
                        DrawCurrents(planet.Ocean, maps);
                    break;
                case MapLayer.Clouds:
                    return Clouds(terrain, maps, new Noise(seed, 9));
            }
            return maps.Bgra;
        }

        /// <summary>
        /// Cloud over the terrain: a fractal field of cloud, thresholded so it covers each place's share of the sky,
        /// with soft edges, the way the clouds look in a picture from orbit on a typical day.
        /// </summary>
        private static byte[] Clouds(BakedMaps terrain, BakedMaps cover, Noise noise)
        {
            // Weather systems a few thousand km across, down to the pixels.
            int octaves = Math.Clamp((int)MathF.Ceiling(MathF.Log2(terrain.Width / 16f)), 4, 10);
            byte[] bgra = (byte[])terrain.Bgra.Clone();
            System.Threading.Tasks.Parallel.For(0, terrain.Height, row =>
            {
                float latitude = MathF.PI / 2 - (row + 0.5f) * MathF.PI / terrain.Height;
                for (int column = 0; column < terrain.Width; column++)
                {
                    int i = row * terrain.Width + column;
                    float share = cover.Bgra[4 * i + 2] / 255f;
                    float longitude = (column + 0.5f) * 2 * MathF.PI / terrain.Width - MathF.PI;
                    Vector3 p = new Vector3(MathF.Cos(latitude) * MathF.Cos(longitude), MathF.Cos(latitude) * MathF.Sin(longitude), MathF.Sin(latitude));
                    // Stretched east to west, as the winds draw weather out.
                    float n = 0.5f + 0.9f * noise.Fractal(new Vector3(p.X, p.Y, p.Z * 2.5f), octaves, 0.55f, 4);
                    float cloud = Math.Clamp((n - (1 - share) + 0.2f) / 0.4f, 0, 1);
                    cloud = cloud * cloud * (3 - 2 * cloud) * 0.85f;
                    for (int k = 0; k < 3; k++)
                        bgra[4 * i + k] = (byte)MathF.Round(bgra[4 * i + k] + (250 - bgra[4 * i + k]) * cloud);
                }
            });
            return bgra;
        }

        /// <summary>Arrows along the currents, every 6°, longer where they're faster.</summary>
        private static void DrawCurrents(Ocean ocean, BakedMaps maps)
        {
            Vector3 ink = new Vector3(0.1f, 0.1f, 0.12f);
            float cell = MathF.PI / Ocean.Rows;
            for (int row = 15; row < Ocean.Rows - 12; row += 6) // Not within 12° of a pole, where the arrows crowd.
                for (int column = 3; column < Ocean.Width; column += 6)
                {
                    // The mean of the block round it, so a narrow current along a shore isn't missed.
                    int i = row * Ocean.Width + column, sea = 0;
                    Vector2 v = Vector2.Zero;
                    for (int r = row - 3; r < row + 3; r++)
                        for (int c = column - 3; c < column + 3; c++)
                        {
                            int j = Math.Clamp(r, 0, Ocean.Rows - 1) * Ocean.Width + ((c % Ocean.Width) + Ocean.Width) % Ocean.Width;
                            if (ocean.Sea[j])
                            {
                                v += ocean.Current[j];
                                sea++;
                            }
                        }
                    if (!ocean.Sea[i] || sea == 0 || (v /= sea).Length() < 0.05f)
                        continue;
                    float latitude = MathF.PI / 2 - (row + 0.5f) * cell, longitude = (column + 0.5f) * cell - MathF.PI;
                    Vector3 p = new Vector3(MathF.Cos(latitude) * MathF.Cos(longitude), MathF.Cos(latitude) * MathF.Sin(longitude), MathF.Sin(latitude));
                    Vector3 east = Vector3.Normalize(new Vector3(-p.Y, p.X, 0)), north = Vector3.Cross(p, east);
                    float length = cell * (1.5f + 3.5f * Math.Min(1, v.Length()));
                    Vector3 along = Vector3.Normalize(v.X * east + v.Y * north), across = Vector3.Cross(p, along);
                    Vector3 tail = Vector3.Normalize(p - along * length / 2), head = Vector3.Normalize(p + along * length / 2);
                    maps.DrawLine(tail, head, ink, 0.9f);
                    maps.DrawLine(head, Vector3.Normalize(head - (along + across * 0.6f) * length * 0.3f), ink, 0.9f);
                    maps.DrawLine(head, Vector3.Normalize(head - (along - across * 0.6f) * length * 0.3f), ink, 0.9f);
                }
        }

        /// <summary>The least flow a river is drawn for, in m³/s: a little under the Thames's.</summary>
        public const float RiverFlow = 60;

        /// <summary>
        /// The rivers, as how much of each pixel they cover (0 to 255). Water runs from vertex to vertex, which would
        /// draw zigzags along the mesh's edges; so each river vertex is drawn smoothed towards its neighbours up and
        /// down the river, the course between them is a curve through them (Catmull-Rom), and the whole network is
        /// bent by a smooth field: broadly, so it wanders, and finely, so lowland rivers meander. Every river is bent
        /// the same way where they meet, so tributaries still join. Wider as more water flows; none on ice.
        /// </summary>
        private static byte[] Rivers(Planet planet, int seed, BakedMaps maps)
        {
            int[] receiver = planet.Receiver;
            float[] flow = planet.Flow;
            bool IsRiver(int i) => i >= 0 && planet.Height[i] > 0 && flow[i] >= RiverFlow && planet.Summer[i] >= 0;
            // Each river vertex's main source upstream: the one bringing the most water.
            int[] upstream = new int[planet.Count];
            Array.Fill(upstream, -1);
            for (int i = 0; i < planet.Count; i++)
            {
                int r = receiver[i];
                if (IsRiver(i) && r >= 0 && (upstream[r] < 0 || flow[i] > flow[upstream[r]]))
                    upstream[r] = i;
            }
            Vector3[] at = (Vector3[])planet.Directions.Clone();
            for (int round = 0; round < 4; round++)
            {
                Vector3[] next = (Vector3[])at.Clone();
                for (int i = 0; i < planet.Count; i++)
                {
                    if (!IsRiver(i) || planet.Lake[i])
                        continue;
                    Vector3 up = upstream[i] >= 0 ? at[upstream[i]] : at[i], down = receiver[i] >= 0 ? at[receiver[i]] : at[i];
                    next[i] = Vector3.Normalize(at[i] * 0.5f + up * 0.25f + down * 0.25f);
                }
                at = next;
            }

            float spacing = MathF.Sqrt(4 * MathF.PI / planet.Count), pixel = 2 * MathF.PI / maps.Width;
            Noise wander = new Noise(seed, 10), meander = new Noise(seed, 11);
            Vector3 Bend(Vector3 q, float lowland)
            {
                Vector3 w = spacing * 0.35f * new Vector3(
                    wander.Fractal(q + new Vector3(1.7f, 0, 0), 3, 0.5f, 0.7f / spacing),
                    wander.Fractal(q + new Vector3(0, 2.9f, 0), 3, 0.5f, 0.7f / spacing),
                    wander.Fractal(q + new Vector3(0, 0, 4.3f), 3, 0.5f, 0.7f / spacing));
                w += pixel * 2.5f * lowland * new Vector3(
                    meander.Fractal(q + new Vector3(3.1f, 0, 0), 2, 0.5f, 0.12f / pixel),
                    meander.Fractal(q + new Vector3(0, 5.3f, 0), 2, 0.5f, 0.12f / pixel),
                    meander.Fractal(q + new Vector3(0, 0, 7.7f), 2, 0.5f, 0.12f / pixel));
                return Vector3.Normalize(q + w - q * Vector3.Dot(w, q));
            }

            byte[] cover = new byte[maps.Width * maps.Height];
            for (int i = 0; i < planet.Count; i++)
            {
                int r = receiver[i];
                if (!IsRiver(i) || r < 0 || planet.Lake[i] && planet.Lake[r])
                    continue;
                int before = upstream[i] >= 0 ? upstream[i] : i, after = IsRiver(r) && receiver[r] >= 0 ? receiver[r] : r;
                Vector3 p0 = at[before], p1 = at[i], p2 = at[r], p3 = at[after];
                float radius = 0.35f + 0.45f * MathF.Log10(flow[i] / RiverFlow);
                float lowland = Math.Clamp(1 - Math.Max(planet.Height[i], 0) / 1.5f, 0.2f, 1);
                int steps = Math.Max(2, (int)MathF.Ceiling(MathF.Acos(Math.Clamp(Vector3.Dot(p1, p2), -1, 1)) / pixel * 2));
                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps, t2 = t * t, t3 = t2 * t;
                    Vector3 q = 0.5f * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * p1 - p0 - 3 * p2 + p3) * t3);
                    maps.Stamp(cover, Bend(Vector3.Normalize(q), lowland), radius);
                }
            }
            return cover;
        }

        /// <summary>Each biome's share: of the land, for those on land (and lakes); of the sea, for the ocean and sea ice.</summary>
        private static Dictionary<Biome, float> Shares(Planet planet)
        {
            float[] areas = planet.Areas();
            Dictionary<Biome, float> shares = new Dictionary<Biome, float>();
            float land = 0, sea = 0;
            for (int i = 0; i < planet.Count; i++)
            {
                Biome biome = Colouring.Classify(planet.Height[i], planet.Lake?[i] ?? false, planet.Temperature[i], planet.Summer[i], planet.Winter[i], planet.Rain[i]);
                shares[biome] = shares.GetValueOrDefault(biome) + areas[i];
                if (planet.Height[i] > 0)
                    land += areas[i];
                else
                    sea += areas[i];
            }
            foreach (Biome biome in shares.Keys.ToArray())
                shares[biome] /= biome is Biome.Ocean or Biome.SeaIce ? Math.Max(sea, 1e-9f) : Math.Max(land, 1e-9f);
            return shares;
        }

        /// <summary>
        /// The biomes there are, in a share of the land (or the sea) each, in the order of the climates from cold to
        /// hot; for the other layers, the scale.
        /// </summary>
        private static IReadOnlyList<LegendEntry> Legend(MapLayer layer, Dictionary<Biome, float> shares)
        {
            System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.CurrentCulture;
            switch (layer)
            {
                case MapLayer.Terrain:
                case MapLayer.Biomes:
                    Biome[] order =
                    {
                        Biome.Ocean, Biome.SeaIce, Biome.Lake, Biome.IceCap, Biome.Tundra, Biome.Taiga, Biome.ContinentalForest,
                        Biome.TemperateRainforest, Biome.TemperateForest, Biome.SubtropicalForest, Biome.Shrubland, Biome.Steppe,
                        Biome.ColdDesert, Biome.Desert, Biome.Savanna, Biome.MonsoonForest, Biome.Rainforest,
                    };
                    return order.Where(b => shares.GetValueOrDefault(b) > 0)
                        .Select(b =>
                        {
                            float percent = 100 * shares[b];
                            string share = percent < 0.5f ? "under 1%" : string.Format(culture, "{0:0}%", percent);
                            string label = string.Format(culture, "{0} · {1} of {2}", Colouring.Name(b), share, b is Biome.Ocean or Biome.SeaIce ? "sea" : "land");
                            return layer == MapLayer.Biomes ? LegendEntry.Of(label, Colouring.OnMap(b)) : LegendEntry.Of(label, Colouring.Natural(b));
                        }).ToArray();
                case MapLayer.Temperature:
                    return new[] { 30, 20, 10, 0, -10, -20, -30 }.Select(t => LegendEntry.Of(string.Format(culture, "{0} °C", t), MapStyle.Temperature(t))).ToArray();
                case MapLayer.Rainfall:
                    return new[] { 4000, 2000, 1000, 500, 250, 100 }.Select(r => LegendEntry.Of(string.Format(culture, "{0:N0} mm", r), MapStyle.Rainfall(r))).ToArray();
                case MapLayer.Currents:
                    return new[] { 6, 3, 0, -3, -6 }.Select(t => LegendEntry.Of(string.Format(culture, "Sea {0:+0;−0;0} °C on its latitude", t), MapStyle.Anomaly(t)))
                        .Append(LegendEntry.Of("Arrows: the currents", 0x1A1A1F)).ToArray();
                default:
                    return new[] { 0.9f, 0.7f, 0.5f, 0.3f, 0.1f }.Select(c => LegendEntry.Of(string.Format(culture, "{0:0}% cloud", 100 * c), Vector3.Lerp(Hex(0x4A7A3A), Vector3.One * 0.98f, c))).ToArray();
            }
        }
    }

    /// <summary>The colour scales of the maps other than the terrain.</summary>
    internal static class MapStyle
    {
        private static Vector3 Hex(int rgb) => new Vector3((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        private static Vector3 Scale(float t, params int[] stops)
        {
            t = Math.Clamp(t, 0, 1) * (stops.Length - 1);
            int k = Math.Min((int)t, stops.Length - 2);
            return Vector3.Lerp(Hex(stops[k]), Hex(stops[k + 1]), t - k);
        }

        /// <summary>From deep violet at −40 °C, through white at 0, to dark red at 40.</summary>
        public static Vector3 Temperature(float celsius)
            => Scale((celsius + 40) / 80, 0x3B1F6B, 0x3F5FB5, 0x7FB3E0, 0xF4F4F4, 0xF7D57A, 0xE8743B, 0x8E1B1B);

        /// <summary>From sand at none, through greens, to deep blue at 4000 mm, on a logarithmic scale.</summary>
        public static Vector3 Rainfall(float mm)
            => Scale(MathF.Log(Math.Max(mm, 50) / 50) / MathF.Log(4000f / 50), 0xE9DDB5, 0xC9D88A, 0x6DBE6A, 0x2E9A8A, 0x2563A8, 0x1D2F7A);

        /// <summary>From blue at 6 °C colder than the latitude, through white, to red at 6 °C warmer.</summary>
        public static Vector3 Anomaly(float celsius) => Scale((celsius + 6) / 12, 0x2C5AA0, 0x8DB7DE, 0xF2F2F2, 0xEFA17A, 0xB63228);

        /// <summary>Land, greyed so the sea stands out.</summary>
        public static Vector3 Land(Vector3 colour) => Vector3.Lerp(new Vector3(Vector3.Dot(colour, new Vector3(0.3f, 0.59f, 0.11f))), new Vector3(0.75f), 0.5f);
    }
}
