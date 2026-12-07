using System;
using System.Diagnostics;
using System.Numerics;

namespace PlateCarree.Model.Procedural
{
    /// <summary>What generating a procedural world gives: each vertex's height and colour, the maps if baked, and how long each stage took.</summary>
    public sealed record ProceduralWorld(float[] Elevations, float[] Colours, BakedMaps Maps, string Timings);

    /// <summary>
    /// Makes a world from scratch, on a mesh, by running the chosen stages in turn:
    /// <list type="number">
    /// <item>a, noise, and b, plates, make raw relief (added together when both run);</item>
    /// <item>it's shaped into heights: sea level for the land share, then land and sea floor scaled to the highest and deepest;</item>
    /// <item>c, climate, gives temperature and rain;</item>
    /// <item>d, erosion, wears the land down, with the climate's rain if there is one;</item>
    /// <item>the ground is coloured, by biome with a climate or by height and latitude without;</item>
    /// <item>e, baking, draws it all into plate carrée maps.</item>
    /// </list>
    /// With neither a nor b, the world is a smooth sea floor. Every stage follows the seed, so the same settings
    /// make the same world.
    /// </summary>
    public static class Generator
    {
        /// <param name="world">The mesh to build on, before maps or heights are applied.</param>
        /// <param name="radius">The world's mean radius in km, for distances.</param>
        /// <param name="tilt">Axial tilt in degrees, for the climate.</param>
        public static ProceduralWorld Generate(World.World world, ProceduralSettings settings, float radius, float highest, float deepest, float tilt)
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

            Planet planet = new Planet(world.GetDirections(), world.GetIndexBuffer(), radius);
            float[] relief = new float[planet.Count];
            if (settings.Noise)
            {
                float[] noise = NoiseStage.Relief(planet, settings);
                // On its own, noise is the relief; with plates, it's the detail on them.
                float weight = settings.Plates ? 0.7f : 1f;
                for (int i = 0; i < relief.Length; i++)
                    relief[i] += weight * noise[i];
                Time("a noise");
            }
            if (settings.Plates)
            {
                float[] plates = PlateStage.Relief(planet, settings, out _);
                for (int i = 0; i < relief.Length; i++)
                    relief[i] += plates[i];
                Time("b plates");
            }
            if (settings.Noise || settings.Plates)
                Shaping.Apply(planet, relief, settings.LandShare, highest, deepest);
            else
                Array.Fill(planet.Height, -Math.Min(deepest, 4f)); // No relief: an even sea floor.
            if (settings.Climate)
            {
                ClimateStage.Apply(planet, tilt, settings.Seed);
                Time("c climate");
            }
            if (settings.Erosion && settings.ErosionPasses > 0)
            {
                ErosionStage.Apply(planet, settings.ErosionPasses);
                if (settings.Climate)
                    ClimateStage.Apply(planet, tilt, settings.Seed); // The temperatures follow the new heights.
                Time("d erosion");
            }
            if (!settings.Climate)
                ClimateStage.ApplyPlain(planet, tilt);
            float[] colours = Colouring.Apply(planet);
            BakedMaps maps = null;
            if (settings.Bake)
            {
                int width = BakedMaps.WidthFor(planet.Count);
                maps = BakedMaps.Bake(planet.Directions, planet.Indices, width, Detail(planet, settings, width));
                if (planet.Flow != null)
                    DrawRivers(planet, maps);
                Time("e bake");
            }
            return new ProceduralWorld(planet.Height, colours, maps, timings.ToString().TrimEnd(' ', ';'));
        }

        /// <summary>
        /// Each baked pixel: the fields interpolated from the triangle's corners, then detail finer than the mesh can
        /// hold. Fractal noise from the triangles' size down to the pixels' roughens the ground and the coastline;
        /// in the mountains it's ridged, for crests and valleys. Temperature follows the detailed height, so snow
        /// lines and tree lines follow the ridges. A gentle noise in temperature and rain makes the borders between
        /// biomes wander, and each pixel blends the biomes of four nearby climates, so the borders are soft.
        /// </summary>
        private static BakedMaps.PixelSource Detail(Planet planet, ProceduralSettings settings, int width)
        {
            float spacing = MathF.Sqrt(4 * MathF.PI / planet.Count); // Between vertices, in radians.
            float pixel = 2 * MathF.PI / width;
            int octaves = Math.Clamp((int)MathF.Ceiling(MathF.Log2(spacing / pixel)) + 1, 1, 8);
            Noise ground = new Noise(settings.Seed, 7), jitter = new Noise(settings.Seed, 8);
            float roughness = 0.08f + 0.3f * settings.Roughness;
            float[] h = planet.Height, rain = planet.Rain, summer = planet.Summer, winter = planet.Winter;
            bool[] lakes = planet.Lake;
            // Temperatures as at sea level, so they can follow the pixel's own height.
            float[] seaLevel = new float[planet.Count];
            for (int i = 0; i < planet.Count; i++)
                seaLevel[i] = planet.Temperature[i] + 6.5f * Math.Max(0, h[i]);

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
                float swing = (Mix(summer) - Mix(winter)) / 2, wet = Mix(rain) * (1 + 0.2f * noise);
                Vector3 colour = Vector3.Zero;
                for (int k = 0; k < 4; k++)
                {
                    float dt = k < 2 ? -1.2f : 1.2f, dr = k % 2 == 0 ? 0.88f : 1.12f;
                    Biome biome = Colouring.Classify(height, isLake, annual + dt, annual + dt + swing, annual + dt - swing, wet * dr);
                    colour += Colouring.Colour(biome, height);
                }
                return (height, colour / 4 * (1 + 0.04f * noise));
            };
        }

        /// <summary>The least water, in km² of catchment times m of rain a year, a river is drawn for: about the Thames's.</summary>
        public const float RiverFlow = 15000;

        /// <summary>
        /// Draws the rivers erosion found into the baked map: from each vertex with enough water to the one it
        /// drains to, wider as more water passes. None are drawn on ice.
        /// </summary>
        private static void DrawRivers(Planet planet, BakedMaps maps)
        {
            Vector3 water = new Vector3(0x2C / 255f, 0x6A / 255f, 0x8C / 255f);
            for (int i = 0; i < planet.Count; i++)
            {
                int r = planet.Receiver[i];
                if (r < 0 || planet.Flow[i] < RiverFlow || planet.Summer[i] < 0 || planet.Lake[i])
                    continue;
                float radius = 0.3f + 0.4f * MathF.Log10(planet.Flow[i] / RiverFlow);
                maps.DrawLine(planet.Directions[i], planet.Directions[r], water, radius);
            }
        }
    }
}