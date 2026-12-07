using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace PlateCarree.Model.Procedural
{
    /// <summary>Stage a: relief from fractal noise, warped so coasts wander rather than follow the noise's grid.</summary>
    internal static class NoiseStage
    {
        public static float[] Relief(Planet planet, ProceduralSettings settings)
        {
            Noise warp = new Noise(settings.Seed, 1), height = new Noise(settings.Seed, 2);
            float persistence = 0.38f + 0.3f * settings.Roughness;
            // Enough octaves to reach the mesh's own detail: about one per halving of the edge length.
            int octaves = Math.Clamp((int)MathF.Ceiling(MathF.Log2(MathF.Sqrt(planet.Count))) - 1, 4, 11);
            float[] relief = new float[planet.Count];
            Parallel.For(0, planet.Count, i =>
            {
                Vector3 p = planet.Directions[i];
                Vector3 offset = new Vector3(
                    warp.Fractal(p + new Vector3(17.1f, 0, 0), 4, 0.5f, 1.3f),
                    warp.Fractal(p + new Vector3(0, 31.7f, 0), 4, 0.5f, 1.3f),
                    warp.Fractal(p + new Vector3(0, 0, 47.3f), 4, 0.5f, 1.3f));
                relief[i] = height.Fractal(p + 0.35f * offset, octaves, persistence, 1.4f);
            });
            return relief;
        }
    }

    /// <summary>
    /// Stage b: tectonic plates. The surface is split into plates around random centres (their borders roughened
    /// by noise), each continental or oceanic and turning about an axis of its own. Where two meet, how they move
    /// decides what forms: colliding continents raise ranges; an ocean plate meeting a continent dives under it, with
    /// a trench offshore and a coastal range inland; two ocean plates make a trench and an arc of islands; plates
    /// pulling apart make ridges at sea and rift valleys on land.
    /// </summary>
    internal static class PlateStage
    {
        public static float[] Relief(Planet planet, ProceduralSettings settings, out int[] plateOf)
        {
            Rng rng = new Rng(settings.Seed, 3);
            int count = settings.PlateCount;
            Vector3[] centres = new Vector3[count], axes = new Vector3[count];
            float[] rates = new float[count];
            for (int k = 0; k < count; k++)
            {
                centres[k] = rng.NextDirection();
                axes[k] = rng.NextDirection();
                rates[k] = (float)(0.5 + rng.NextDouble());
            }

            // Each vertex to its nearest centre, measured from a point nudged by noise, so borders aren't straight.
            Noise wobble = new Noise(settings.Seed, 4);
            int[] plate = new int[planet.Count];
            Parallel.For(0, planet.Count, i =>
            {
                Vector3 p = planet.Directions[i];
                Vector3 q = Vector3.Normalize(p + 0.45f * new Vector3(
                    wobble.Fractal(p * 2 + new Vector3(5, 0, 0), 4, 0.5f), wobble.Fractal(p * 2 + new Vector3(0, 9, 0), 4, 0.5f), wobble.Fractal(p * 2 + new Vector3(0, 0, 13), 4, 0.5f)));
                int best = 0;
                for (int k = 1; k < count; k++)
                    if (Vector3.Dot(q, centres[k]) > Vector3.Dot(q, centres[best]))
                        best = k;
                plate[i] = best;
            });
            plateOf = plate;

            // Continents: plates taken in a random order until they cover a little less than the land share (the
            // noise and the shaping add the rest, and some of every continent is shelf).
            float[] areas = planet.Areas();
            float[] plateArea = new float[count];
            for (int i = 0; i < planet.Count; i++)
                plateArea[plate[i]] += areas[i];
            bool[] continental = new bool[count];
            int[] order = Enumerable.Range(0, count).ToArray();
            for (int i = count - 1; i > 0; i--)
            {
                int j = rng.NextInt(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            float covered = 0;
            foreach (int k in order)
            {
                if (covered >= settings.LandShare * 0.85f)
                    break;
                continental[k] = true;
                covered += plateArea[k];
            }

            // Where plates meet: how fast they close (positive) or part (negative), for each vertex on a border. The
            // border's direction at a vertex is the mean of its steps into the other plate; the plate across is the
            // one most of those steps go into.
            Vector3 Velocity(int k, Vector3 p) => Vector3.Cross(axes[k], p) * rates[k];
            List<int> border = new List<int>();
            float[] closing = new float[planet.Count];
            int[] across = new int[planet.Count];
            Array.Fill(across, -1);
            Dictionary<int, int> steps = new Dictionary<int, int>();
            for (int i = 0; i < planet.Count; i++)
            {
                Vector3 p = planet.Directions[i], outward = Vector3.Zero;
                steps.Clear();
                for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                {
                    int j = planet.Neighbours[n];
                    if (plate[j] == plate[i])
                        continue;
                    outward += Vector3.Normalize(planet.Directions[j] - p);
                    steps[plate[j]] = steps.GetValueOrDefault(plate[j]) + 1;
                }
                if (steps.Count == 0)
                    continue;
                int other = steps.OrderByDescending(s => s.Value).ThenBy(s => s.Key).First().Key;
                across[i] = other;
                closing[i] = Vector3.Dot(Velocity(plate[i], p) - Velocity(other, p), Vector3.Normalize(outward));
                border.Add(i);
            }
            // Smoothed along the border, so it changes gradually rather than vertex by vertex.
            for (int round = 0; round < 6; round++)
            {
                float[] smoothed = (float[])closing.Clone();
                foreach (int i in border)
                {
                    float sum = closing[i];
                    int samples = 1;
                    for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                    {
                        int j = planet.Neighbours[n];
                        if (across[j] == across[i] && plate[j] == plate[i])
                        {
                            sum += closing[j];
                            samples++;
                        }
                    }
                    smoothed[i] = sum / samples;
                }
                closing = smoothed;
            }

            // Each vertex's distance (in radians) to its own plate's border, and which border vertex that is.
            (float[] distance, int[] nearest) = planet.Spread(border, planet.Angle, (a, b) => plate[a] == plate[b], limit: 0.4f);

            float[] relief = new float[planet.Count];
            Parallel.For(0, planet.Count, i =>
            {
                bool land = continental[plate[i]];
                float h = land ? 0.3f : -0.3f;
                int b = nearest[i];
                if (b >= 0)
                {
                    float d = distance[i], c = closing[b];
                    bool otherLand = continental[across[b]];
                    static float Bump(float d, float centre, float width) => MathF.Exp(-MathF.Pow((d - centre) / width, 2));
                    if (c > 0) // Closing.
                    {
                        if (land && otherLand)
                            h += c * (1.3f * Bump(d, 0, 0.05f) + 0.35f * Bump(d, 0, 0.16f));
                        else if (land)
                            h += c * 1.0f * Bump(d, 0.04f, 0.04f); // A coastal range, set back from the coast.
                        else if (otherLand)
                            h -= c * 1.1f * Bump(d, 0, 0.025f); // The trench, where the ocean plate dives.
                        else if (plate[i] < across[b])
                            h -= c * 1.0f * Bump(d, 0, 0.025f); // The plate that dives.
                        else
                            h += c * 0.8f * Bump(d, 0.04f, 0.03f); // An arc of islands on the other.
                    }
                    else if (land)
                        h += c * 0.4f * Bump(d, 0, 0.035f); // A rift valley.
                    else
                        h -= c * 0.45f * Bump(d, 0, 0.09f); // A mid-ocean ridge (c is negative).
                }
                relief[i] = h;
            });
            return relief;
        }
    }

    /// <summary>
    /// Turns raw relief into heights: sea level where the land share is above it, then land from 0 to the highest
    /// (mostly lowland, as on Earth) and sea from a shallow shelf, down a slope, to an abyssal plain and the deepest.
    /// </summary>
    internal static class Shaping
    {
        public static void Apply(Planet planet, float[] relief, float landShare, float highest, float deepest)
        {
            float[] areas = planet.Areas();
            // Sea level: the height with the land share of the surface above it. Vertices are taken in order of
            // height (then index), so where many share a height, as on a plate's even top, some are sea and some land.
            int[] order = Enumerable.Range(0, planet.Count).OrderBy(i => relief[i]).ThenBy(i => i).ToArray();
            bool[] isLand = new bool[planet.Count];
            float below = 0, seaLevel = relief[order[^1]];
            bool reached = false;
            foreach (int i in order)
            {
                if (reached)
                    isLand[i] = true;
                else
                {
                    below += areas[i];
                    if (below >= 1 - landShare)
                    {
                        seaLevel = relief[i];
                        reached = true;
                    }
                }
            }
            float top = relief.Max() - seaLevel, bottom = seaLevel - relief.Min();
            for (int i = 0; i < planet.Count; i++)
            {
                float r = relief[i] - seaLevel;
                if (isLand[i])
                    planet.Height[i] = Math.Max(0.001f, top > 0 ? highest * MathF.Pow(Math.Max(r, 0) / top, 1.7f) : 0.001f);
                else
                {
                    float t = bottom > 0 ? -r / bottom : 0;
                    // As fractions of the deepest (Earth's 8 km): a shelf to 2.5% (200 m) over the first tenth, a slope
                    // to 40% (3.2 km) by a quarter, then the abyssal plain, falling slowly to the trenches.
                    float depth = t < 0.1f ? 0.025f * t / 0.1f
                        : t < 0.25f ? 0.025f + 0.375f * (t - 0.1f) / 0.15f
                        : 0.4f + 0.6f * MathF.Pow((t - 0.25f) / 0.75f, 1.5f);
                    planet.Height[i] = -Math.Max(depth * deepest, 0.001f); // Never exactly sea level: that's land's edge.
                }
            }
        }
    }

    /// <summary>
    /// Stage c: climate. Temperature from the sunlight a latitude gets over a year (which depends on the axial
    /// tilt) and the height; rain from the latitude's band, times the moisture the prevailing wind brings from the
    /// sea, which falls with distance inland and with every climb, so mountains cast rain shadows.
    /// </summary>
    internal static class ClimateStage
    {
        /// <summary>The mean yearly temperature at sea level, in °C, at a latitude (radians) for an axial tilt (degrees).</summary>
        public static float SeaLevelTemperature(float latitude, float tilt)
        {
            // Yearly insolation ≈ 1 + s₂·P₂(sin φ), with s₂ = −5/16·(3cos²ε − 1) (North, 1975); Earth's is −0.477.
            float cosTilt = MathF.Cos(tilt * MathF.PI / 180f), s = MathF.Sin(latitude);
            float s2 = -5f / 16f * (3 * cosTilt * cosTilt - 1);
            float insolation = 1 + s2 * (3 * s * s - 1) / 2;
            return -63f + 72.7f * insolation; // 27 °C at Earth's equator, −25 °C at its poles.
        }

        /// <summary>Rain a latitude's band gets, in mm a year, with moisture to hand: wet tropics and mid-latitudes, dry subtropics and poles.</summary>
        public static float BandRain(float latitude)
        {
            float degrees = MathF.Abs(latitude) * 180f / MathF.PI;
            return 2000 * MathF.Exp(-MathF.Pow(degrees / 13, 2)) + 1000 * MathF.Exp(-MathF.Pow((degrees - 52) / 13, 2)) + 120;
        }

        public static void Apply(Planet planet, float tilt)
        {
            float[] temperature = new float[planet.Count], rain = new float[planet.Count];
            Vector3[] wind = new Vector3[planet.Count];
            for (int i = 0; i < planet.Count; i++)
            {
                float latitude = planet.Latitude(i);
                temperature[i] = SeaLevelTemperature(latitude, tilt) - 6.5f * Math.Max(0, planet.Height[i]);
                wind[i] = Wind(planet.Directions[i], latitude);
            }

            // Moisture: the sea is its source. Going with the wind it fades over 1500 km and with each km climbed;
            // against the wind it fades four times as fast. Cost is −ln(moisture), so the paths can be found by Dijkstra.
            IEnumerable<int> sea = Enumerable.Range(0, planet.Count).Where(i => planet.Height[i] <= 0);
            (float[] cost, _) = planet.Spread(sea, (a, b) =>
            {
                Vector3 step = Vector3.Normalize(planet.Directions[b] - planet.Directions[a]);
                float along = Vector3.Dot(step, wind[a]) > 0.2f ? 1 : 4;
                float climb = Math.Max(0, planet.Height[b] - Math.Max(0, planet.Height[a]));
                return along * planet.Distance(a, b) / 2500f + 1.2f * climb;
            });
            for (int i = 0; i < planet.Count; i++)
            {
                float moisture = float.IsFinite(cost[i]) ? MathF.Exp(-cost[i]) : 0;
                rain[i] = BandRain(planet.Latitude(i)) * (0.2f + 0.8f * moisture);
            }
            planet.Temperature = temperature;
            planet.Rain = rain;
        }

        /// <summary>Which way the wind blows: trade winds to the west and the equator, westerlies to the east and the pole, polar easterlies.</summary>
        private static Vector3 Wind(Vector3 p, float latitude)
        {
            Vector3 east = new Vector3(-p.Y, p.X, 0);
            east = east.LengthSquared() < 1e-12f ? Vector3.UnitX : Vector3.Normalize(east);
            Vector3 north = Vector3.Cross(p, east);
            float degrees = MathF.Abs(latitude) * 180f / MathF.PI, poleward = MathF.Sign(latitude);
            Vector3 w = degrees < 30 ? -0.9f * east - 0.3f * poleward * north
                : degrees < 60 ? 0.9f * east + 0.3f * poleward * north
                : -0.9f * east - 0.3f * poleward * north;
            return Vector3.Normalize(w);
        }
    }

    /// <summary>
    /// Stage d: erosion. Each pass, water runs from every vertex to its lowest neighbour, gathering rain as it goes;
    /// the ground wears down where much water runs steeply (the stream power law), and the sediment is carried
    /// downstream to fill basins and build shelves at the coast. Slopes steeper than they can stand slump.
    /// </summary>
    internal static class ErosionStage
    {
        public static void Apply(Planet planet, int passes)
        {
            float[] h = planet.Height;
            float[] areas = planet.Areas();
            float sphere = 4 * MathF.PI * planet.Radius * planet.Radius; // km²
            int[] receiver = new int[planet.Count];
            float[] flow = new float[planet.Count], sediment = new float[planet.Count];
            int[] order = new int[planet.Count];
            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = 0; i < planet.Count; i++)
                {
                    receiver[i] = -1;
                    if (h[i] <= 0)
                        continue; // The sea is where water ends up.
                    float lowest = h[i];
                    for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                        if (h[planet.Neighbours[n]] < lowest)
                            (lowest, receiver[i]) = (h[planet.Neighbours[n]], planet.Neighbours[n]);
                }
                for (int i = 0; i < order.Length; i++)
                    order[i] = i;
                float[] keys = (float[])h.Clone();
                Array.Sort(keys, order);
                Array.Reverse(order); // Highest first, so each vertex has its water before passing it on.

                for (int i = 0; i < planet.Count; i++)
                {
                    float rain = planet.Rain != null ? planet.Rain[i] / 1000f : 1f;
                    flow[i] = areas[i] * sphere * rain; // km² of catchment, weighted by metres of rain.
                    sediment[i] = 0;
                }
                foreach (int i in order)
                {
                    int r = receiver[i];
                    if (h[i] <= 0)
                    {
                        // Sediment reaching the sea settles offshore, building a shelf, but never up to the surface.
                        h[i] = Math.Min(-0.01f, h[i] + sediment[i] * 0.5f);
                        continue;
                    }
                    if (r < 0)
                    {
                        // A basin: sediment fills it, up to its lowest neighbour.
                        float rim = float.MaxValue;
                        for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                            rim = Math.Min(rim, h[planet.Neighbours[n]]);
                        h[i] = Math.Min(rim, h[i] + sediment[i]);
                        continue;
                    }
                    float slope = (h[i] - h[r]) / planet.Distance(i, r);
                    float erode = Math.Min(0.0006f * MathF.Sqrt(flow[i]) * slope, 0.9f * (h[i] - h[r]));
                    h[i] -= erode;
                    flow[r] += flow[i];
                    sediment[r] += erode * 0.6f; // Some is carried off as fine silt.
                }

                // Slumping: slopes over 1 in 25 shed half their excess to the lower side.
                for (int i = 0; i < planet.Count; i++)
                {
                    if (h[i] <= 0)
                        continue;
                    for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                    {
                        int j = planet.Neighbours[n];
                        float distance = planet.Distance(i, j), excess = h[i] - h[j] - 0.04f * distance;
                        if (excess > 0)
                        {
                            h[i] -= excess / 4;
                            h[j] += excess / 4;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// The ground's colour, as a vegetation map would show it: by biome from temperature and rain (Whittaker's
    /// table) when there's a climate, or by height and latitude alone; ice where it's cold enough; the sea darker
    /// with depth, frozen near the poles.
    /// </summary>
    internal static class Colouring
    {
        public static float[] Apply(Planet planet, float tilt)
        {
            float[] colours = new float[planet.Count * 3];
            for (int i = 0; i < planet.Count; i++)
            {
                float h = planet.Height[i];
                float temperature = planet.Temperature?[i] ?? ClimateStage.SeaLevelTemperature(planet.Latitude(i), tilt) - 6.5f * Math.Max(0, h);
                float rain = planet.Rain?[i] ?? 900;
                Vector3 c = h > 0 ? Land(temperature, rain) : Sea(h, temperature);
                (colours[3 * i], colours[3 * i + 1], colours[3 * i + 2]) = (c.X, c.Y, c.Z);
            }
            // One pass of averaging over neighbours on land, to soften the borders between biomes.
            float[] soft = (float[])colours.Clone();
            for (int i = 0; i < planet.Count; i++)
            {
                if (planet.Height[i] <= 0)
                    continue;
                Vector3 sum = Read(colours, i) * 2;
                float weight = 2;
                for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                    if (planet.Height[planet.Neighbours[n]] > 0)
                    {
                        sum += Read(colours, planet.Neighbours[n]);
                        weight++;
                    }
                Vector3 c = sum / weight;
                (soft[3 * i], soft[3 * i + 1], soft[3 * i + 2]) = (c.X, c.Y, c.Z);
            }
            return soft;
        }

        private static Vector3 Read(float[] colours, int i) => new Vector3(colours[3 * i], colours[3 * i + 1], colours[3 * i + 2]);

        private static Vector3 Hex(int rgb) => new Vector3((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>Whittaker's biomes by mean temperature (°C) and rain (mm a year).</summary>
        internal static Vector3 Land(float temperature, float rain)
        {
            if (temperature < -8) return Hex(0xF2F5F7); // Ice.
            if (temperature < -2) return Hex(0x9A9C82); // Tundra.
            if (temperature < 5) return rain < 300 ? Hex(0x9A9C82) : Hex(0x355E44); // Taiga.
            if (temperature < 19)
                return rain < 250 ? Hex(0xC8B482) // Cold desert.
                    : rain < 650 ? Hex(0x9DB05E) // Grassland.
                    : rain < 1600 ? Hex(0x4A7A3A) // Temperate forest.
                    : Hex(0x2E6B45); // Temperate rainforest.
            return rain < 350 ? Hex(0xD9C28E) // Desert.
                : rain < 1100 ? Hex(0xB2A65A) // Savanna.
                : rain < 2000 ? Hex(0x5C8A35) // Seasonal forest.
                : Hex(0x235F2E); // Rainforest.
        }

        internal static Vector3 Sea(float height, float temperature)
        {
            if (temperature < -20)
                return Hex(0xE6EEF2); // Sea ice.
            float t = Math.Clamp(-height / 5f, 0, 1);
            return Vector3.Lerp(Hex(0x2D6FA6), Hex(0x0B2650), MathF.Sqrt(t));
        }
    }
}
