using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace Platosphere.Core.Model.Procedural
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
    /// Stage b: tectonic plates. Plates grow from random seeds at speeds of their own over ground that's quicker
    /// to cross in some places than others, so they differ in size and their borders wander. Continental crust is
    /// a field of its own, so a plate can carry both continent and ocean floor, as most of Earth's do. Each plate
    /// turns about an axis of its own; where two meet, how they move decides what forms: colliding continents
    /// raise ranges; an ocean plate meeting a continent dives under it, with a trench offshore and a coastal range
    /// inland; two ocean plates make a trench and an arc of islands; plates pulling apart make ridges at sea and
    /// rift valleys on land.
    /// </summary>
    internal static class PlateStage
    {
        public static float[] Relief(Planet planet, ProceduralSettings settings, out int[] plateOf, System.Threading.CancellationToken cancellationToken = default)
        {
            Rng rng = new Rng(settings.Seed, 3);
            int count = settings.PlateCount;
            Vector3[] axes = new Vector3[count];
            float[] rates = new float[count], growth = new float[count], bias = new float[count];
            int[] seeds = new int[count];
            for (int k = 0; k < count; k++)
            {
                do
                    seeds[k] = rng.NextInt(planet.Count);
                while (Array.IndexOf(seeds, seeds[k], 0, k) >= 0);
                axes[k] = rng.NextDirection();
                rates[k] = (float)(0.5 + rng.NextDouble());
                growth[k] = MathF.Exp((float)(1.2 * (rng.NextDouble() - 0.5))); // Up to 3.3 times as quick as another.
                bias[k] = (float)(0.5 * (rng.NextDouble() - 0.5)); // Some plates carry more continent than others.
            }

            plateOf = Grow(planet, settings.Seed, seeds, growth);
            int[] plate = plateOf;
            cancellationToken.ThrowIfCancellationRequested();

            // Continental crust: low, broad noise, raised or lowered a little on each plate, and as much of it as
            // a little under the land share (the other stages and the shaping add the rest, and some is shelf).
            Noise crustNoise = new Noise(settings.Seed, 5);
            float[] crust = new float[planet.Count];
            Parallel.For(0, planet.Count, i => crust[i] = crustNoise.Fractal(planet.Directions[i] * 1.1f + new Vector3(3.3f, 7.7f, 1.1f), 5, 0.5f) + bias[plate[i]]);
            float threshold = AreaPercentile(planet, crust, 1 - settings.LandShare * 0.85f);
            bool[] continental = new bool[planet.Count];
            for (int i = 0; i < planet.Count; i++)
                continental[i] = crust[i] > threshold;

            // Where plates meet: how fast they close (positive) or part (negative), for each vertex on a border. The
            // border's direction at a vertex is the mean of its steps into the other plate; the plate across is the
            // one most of those steps go into, and the crust across is that of most of those steps.
            Vector3 Velocity(int k, Vector3 p) => Vector3.Cross(axes[k], p) * rates[k];
            List<int> border = new List<int>();
            float[] closing = new float[planet.Count];
            int[] across = new int[planet.Count];
            bool[] continentAcross = new bool[planet.Count];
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
                int land = 0, all = 0;
                for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                    if (plate[planet.Neighbours[n]] == other)
                    {
                        all++;
                        land += continental[planet.Neighbours[n]] ? 1 : 0;
                    }
                across[i] = other;
                continentAcross[i] = 2 * land > all;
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
            cancellationToken.ThrowIfCancellationRequested();
            (float[] distance, int[] nearest) = planet.Spread(border, planet.Angle, (a, b) => plate[a] == plate[b], limit: 0.4f);
            cancellationToken.ThrowIfCancellationRequested();

            // An island arc rises in stretches along the border, from nothing to its full height, so it's a chain
            // of islands rather than one long one. Its height levels off for fast plates, as the ridge's does.
            Noise chainNoise = new Noise(settings.Seed, 12);
            float Chain(int b) => Math.Clamp(0.3f + 1.4f * chainNoise.Fractal(planet.Directions[b] * 6f, 2, 0.5f), 0, 1);

            float[] relief = new float[planet.Count];
            Parallel.For(0, planet.Count, i =>
            {
                // Continents stand high and the ocean floor low, with a slope between: the continental shelf.
                float h = 0.3f * MathF.Tanh((crust[i] - threshold) / 0.06f);
                int b = nearest[i];
                if (b >= 0)
                {
                    float d = distance[i], c = closing[b];
                    bool land = continental[b], otherLand = continentAcross[b];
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
                            h += 0.45f * MathF.Tanh(c / 0.6f) * Chain(b) * Bump(d, 0.04f, 0.03f); // An arc of islands on the other.
                    }
                    else if (land)
                        h += c * 0.4f * Bump(d, 0, 0.035f); // A rift valley.
                    else
                        // A mid-ocean ridge (c is negative): a broad rise that, however fast the plates part, stays
                        // under the sea but for the odd island where the noise lifts it, as Iceland is.
                        h += 0.12f * MathF.Tanh(-c / 0.5f) * Bump(d, 0, 0.09f);
                }
                relief[i] = h;
            });
            return relief;
        }

        /// <summary>
        /// Grows the plates from their seeds at once, each at its own speed, over ground that noise makes quicker or
        /// slower to cross. A vertex joins the first plate to reach it, so every plate is in one piece.
        /// </summary>
        private static int[] Grow(Planet planet, int seed, int[] seeds, float[] growth)
        {
            Noise ground = new Noise(seed, 4);
            float[] slowness = new float[planet.Count];
            Parallel.For(0, planet.Count, i => slowness[i] = MathF.Exp(1.3f * ground.Fractal(planet.Directions[i] * 2.5f, 4, 0.5f) + 1.1f * ground.Fractal(planet.Directions[i] * 9f + new Vector3(4, 4, 4), 4, 0.5f)));
            int[] plate = new int[planet.Count];
            Array.Fill(plate, -1);
            PriorityQueue<(int Vertex, int Plate), float> queue = new PriorityQueue<(int, int), float>();
            for (int k = 0; k < seeds.Length; k++)
                queue.Enqueue((seeds[k], k), 0);
            while (queue.TryDequeue(out (int Vertex, int Plate) item, out float time))
            {
                (int i, int k) = item;
                if (plate[i] >= 0)
                    continue;
                plate[i] = k;
                for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                {
                    int j = planet.Neighbours[n];
                    if (plate[j] < 0)
                        queue.Enqueue((j, k), time + planet.Angle(i, j) * (slowness[i] + slowness[j]) / 2 / growth[k]);
                }
            }
            return plate;
        }

        /// <summary>The value with this share of the surface (by area) below it.</summary>
        internal static float AreaPercentile(Planet planet, float[] values, float share)
        {
            float[] areas = planet.Areas();
            int[] order = Enumerable.Range(0, planet.Count).OrderBy(i => values[i]).ToArray();
            float below = 0;
            foreach (int i in order)
            {
                below += areas[i];
                if (below >= share)
                    return values[i];
            }
            return values[order[^1]];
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
                    planet.Height[i] = Math.Max(0.001f, top > 0 ? highest * MathF.Pow(Math.Max(r, 0) / top, 1.25f) : 0.001f);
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
    /// Stage c: climate. Each place gets a yearly mean temperature, from the sunlight its latitude gets over a year
    /// (which depends on the axial tilt), its height, and a broad anomaly standing in for ocean currents. Its
    /// seasons swing about that mean by the difference between midsummer's and midwinter's sunlight (more with more
    /// tilt, none without), damped by the sea: deep inland, downwind of the sea, the swing is full; at sea, a
    /// fifth of it. Rain comes from the latitude's band, times the moisture the prevailing wind brings from the
    /// sea, which falls with distance inland and with every climb, so mountains cast rain shadows.
    /// </summary>
    internal static class ClimateStage
    {
        /// <summary>The share of the full seasonal swing the open sea has.</summary>
        public const float SeaContinentality = 0.2f;

        /// <summary>The sea freezes over for good where its yearly mean, in °C, is below this.</summary>
        public const float SeaIceBelow = -10f;

        /// <summary>
        /// The warmest and coldest months' means at sea level, from the yearly mean, the full (continental) seasonal
        /// swing and how maritime the place is, from 0 (deep inland) to 1 (at sea). The sea's own seasons are a fifth
        /// as strong; open water can't cool below freezing (−1.8 °C), and a frozen sea can't warm above it. A
        /// maritime place takes the sea's seasons: a coast by a frozen sea has cold summers, one by open water mild
        /// winters.
        /// </summary>
        public static (float Summer, float Winter) Seasons(float annual, float swing, float maritime)
        {
            float seaSummer = annual + SeaContinentality * swing, seaWinter = annual - SeaContinentality * swing;
            if (annual < SeaIceBelow)
                seaSummer = Math.Min(seaSummer, 0);
            else
                seaWinter = Math.Max(seaWinter, -1.8f);
            return (maritime * seaSummer + (1 - maritime) * (annual + swing), maritime * seaWinter + (1 - maritime) * (annual - swing));
        }

        /// <summary>Yearly mean sunlight at a latitude (radians), relative to the planet's mean (North, 1975).</summary>
        public static float YearlySunlight(float latitude, float tilt)
        {
            float cosTilt = MathF.Cos(tilt * MathF.PI / 180f), s = MathF.Sin(latitude);
            float s2 = -5f / 16f * (3 * cosTilt * cosTilt - 1); // Earth's is −0.477.
            return 1 + s2 * (3 * s * s - 1) / 2;
        }

        /// <summary>A day's mean sunlight at a latitude when the sun stands over <paramref name="declination"/> (radians), relative to the planet's yearly mean.</summary>
        public static float DailySunlight(float latitude, float declination)
        {
            float t = -MathF.Tan(latitude) * MathF.Tan(declination);
            float hourAngle = t >= 1 ? 0 : t <= -1 ? MathF.PI : MathF.Acos(t); // Half the day's length, as an angle.
            float q = 4 / MathF.PI * (hourAngle * MathF.Sin(latitude) * MathF.Sin(declination) + MathF.Cos(latitude) * MathF.Cos(declination) * MathF.Sin(hourAngle));
            return Math.Max(0, q);
        }

        /// <summary>
        /// The mean yearly temperature at sea level, in °C, at a latitude (radians) for an axial tilt (degrees), from
        /// the yearly sunlight: fitted to Earth's means by latitude, 26 °C at the equator, 20 °C at 30°, 10 °C at 45°
        /// and −20 °C at the poles. It's flatter in the tropics than the sunlight alone, as the Hadley cells spread
        /// the heat.
        /// </summary>
        public static float SeaLevelTemperature(float latitude, float tilt)
        {
            float x = YearlySunlight(latitude, tilt) - 1;
            return 16.9f + 51.3f * x - 54.7f * x * x;
        }

        /// <summary>
        /// How far, in °C, the warmest month's mean rises above the year's (and the coldest falls below it) deep in a
        /// continent: from midsummer's and midwinter's sunlight. Earth's is about 30 °C in Siberia; none at the equator.
        /// </summary>
        public static float SeasonalSwing(float latitude, float tilt)
        {
            float l = MathF.Abs(latitude), d = Math.Min(MathF.Abs(tilt), 90f) * MathF.PI / 180f;
            return 40 * (DailySunlight(l, d) - DailySunlight(l, -d)) / 2;
        }

        /// <summary>Rain a latitude's band gets, in mm a year, with moisture to hand: wet tropics and mid-latitudes, dry subtropics and poles.</summary>
        public static float BandRain(float latitude)
        {
            float degrees = MathF.Abs(latitude) * 180f / MathF.PI;
            return 2600 * MathF.Exp(-MathF.Pow(degrees / 12, 2)) + 1000 * MathF.Exp(-MathF.Pow((degrees - 48) / 15, 2)) + 120;
        }

        public static void Apply(Planet planet, float tilt, int seed, System.Threading.CancellationToken cancellationToken = default)
        {
            Vector3[] wind = new Vector3[planet.Count];
            for (int i = 0; i < planet.Count; i++)
                wind[i] = Wind(planet.Directions[i], planet.Latitude(i));

            // Moisture: the sea is its source. Going with the wind it fades over 4000 km (rain falling on forest rises
            // again, so it carries far inland) and with each km climbed;
            // against the wind it fades four times as fast. Cost is −ln(moisture), so the paths can be found by Dijkstra.
            IEnumerable<int> sea = Enumerable.Range(0, planet.Count).Where(i => planet.Height[i] <= 0);
            (float[] cost, int[] source) = planet.Spread(sea, (a, b) =>
            {
                Vector3 step = Vector3.Normalize(planet.Directions[b] - planet.Directions[a]);
                float along = 2.5f - 1.5f * Vector3.Dot(step, wind[a]); // Gradually, so paths don't fan out in rays.
                float climb = Math.Max(0, planet.Height[b] - Math.Max(0, planet.Height[a]));
                return along * planet.Distance(a, b) / 4000f + 1.2f * climb;
            });

            cancellationToken.ThrowIfCancellationRequested();
            // The cheapest paths still follow the mesh's edges: smoothed over land, so moisture fades evenly.
            cost = Smooth(planet, cost, 8, i => planet.Height[i] > 0);

            // The currents warm or cool the sea, and the wind carries that inland, fading as the moisture does. Where
            // the winds from two coasts meet, the warmth they bring is blended rather than changing in a step. A little
            // noise stands in for the weather's own wandering.
            Ocean ocean = planet.Ocean ??= Ocean.Model(planet, tilt);
            cancellationToken.ThrowIfCancellationRequested();
            float[] seaAnomaly = new float[planet.Count], upwindAnomaly = new float[planet.Count];
            Parallel.For(0, planet.Count, i => seaAnomaly[i] = planet.Height[i] <= 0 ? ocean.AnomalyNear(planet.Directions[i]) : 0);
            for (int i = 0; i < planet.Count; i++)
                upwindAnomaly[i] = source[i] >= 0 ? seaAnomaly[source[i]] : 0;
            upwindAnomaly = Smooth(planet, upwindAnomaly, 12, i => planet.Height[i] > 0);
            Noise weather = new Noise(seed, 6);
            float[] temperature = new float[planet.Count], summer = new float[planet.Count], winter = new float[planet.Count];
            float[] rain = new float[planet.Count], cloud = new float[planet.Count];
            Parallel.For(0, planet.Count, i =>
            {
                float latitude = planet.Latitude(i), h = planet.Height[i];
                float moisture = float.IsFinite(cost[i]) ? MathF.Exp(-cost[i]) : 0;
                // The sea's influence fades twice as fast as its moisture: maritime coasts, continental interiors.
                float maritime = h > 0 ? moisture * moisture : 1;
                float upwind = upwindAnomaly[i];
                float anomaly = (h > 0 ? moisture * upwind : seaAnomaly[i]) + 1.5f * weather.Fractal(planet.Directions[i] * 1.5f, 3, 0.5f);
                (summer[i], winter[i]) = Seasons(SeaLevelTemperature(latitude, tilt) + anomaly, SeasonalSwing(latitude, tilt), maritime);
                summer[i] -= 6.5f * Math.Max(0, h);
                winter[i] -= 6.5f * Math.Max(0, h);
                temperature[i] = (summer[i] + winter[i]) / 2;
                // Warm water gives the air more moisture, cold water less: a cold current makes a desert coast.
                float warmth = Math.Clamp(1 + upwind / 5, 0.2f, 1.6f);
                // In the tropics, rain falling on forest rises again and falls further on, so it fades less inland.
                float recycled = 0.25f + 0.45f * MathF.Exp(-MathF.Pow(latitude * 180f / MathF.PI / 14, 2));
                rain[i] = BandRain(latitude) * (recycled + (1 - recycled) * moisture) * MathF.Sqrt(warmth)
                    + (h > 0 ? MonsoonRain(latitude, tilt) * moisture * moisture * warmth : 0);
                cloud[i] = Cloudiness(latitude, h <= 0, rain[i], h <= 0 ? seaAnomaly[i] : 0);
            });
            planet.Temperature = temperature;
            planet.Summer = summer;
            planet.Winter = winter;
            planet.Rain = rain;
            // Cloud drifts across coasts: smoothed, so it doesn't change in a step at the shore.
            planet.Cloud = Smooth(planet, cloud, 6, _ => true);
        }

        /// <summary>
        /// A field averaged with its neighbours, <paramref name="rounds"/> times, at the vertices <paramref name="which"/>
        /// picks (the others keep their values); infinite values are left out of the averages, and left as they are.
        /// </summary>
        private static float[] Smooth(Planet planet, float[] field, int rounds, Func<int, bool> which)
        {
            for (int round = 0; round < rounds; round++)
            {
                float[] smoothed = (float[])field.Clone();
                float[] from = field;
                Parallel.For(0, planet.Count, i =>
                {
                    if (!which(i) || !float.IsFinite(from[i]))
                        return;
                    float sum = 2 * from[i], weight = 2;
                    for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                        if (float.IsFinite(from[planet.Neighbours[n]]))
                        {
                            sum += from[planet.Neighbours[n]];
                            weight++;
                        }
                    smoothed[i] = sum / weight;
                });
                field = smoothed;
            }
            return field;
        }

        /// <summary>
        /// The summer rain the sea brings to subtropical land on the wind: the rain belt follows the sun poleward in
        /// summer, and land heating draws moist air in, so the east sides of continents (where the trades come ashore)
        /// are wet rather than desert. In mm a year, with full moisture; more with more tilt, as the belt swings further.
        /// </summary>
        public static float MonsoonRain(float latitude, float tilt)
        {
            float degrees = MathF.Abs(latitude) * 180f / MathF.PI, reach = 10 + 0.5f * Math.Min(MathF.Abs(tilt), 45);
            return 1100 * MathF.Exp(-MathF.Pow((degrees - reach) / 11, 2));
        }

        /// <summary>
        /// The share of the sky clouds cover over a year: the more rain the more cloud; more over the sea; and over cool
        /// subtropical water, low decks of stratocumulus (off Peru, Namibia and California).
        /// </summary>
        public static float Cloudiness(float latitude, bool sea, float rain, float seaAnomaly)
        {
            float degrees = MathF.Abs(latitude) * 180f / MathF.PI;
            float cover = 0.05f + 0.75f * (1 - MathF.Exp(-rain / 1300));
            if (sea)
            {
                cover += 0.2f; // Shallow cumulus over warm water that rarely rains.
                if (degrees > 10 && degrees < 40)
                    cover += 0.6f * Math.Clamp(-seaAnomaly / 4, 0, 1) * MathF.Sin(MathF.PI * (degrees - 10) / 30);
            }
            return Math.Clamp(cover, 0.03f, 0.95f);
        }

        /// <summary>
        /// Without stage c: temperature from latitude, tilt and height alone, seasons halfway between sea and
        /// continent, and the same rain everywhere.
        /// </summary>
        public static void ApplyPlain(Planet planet, float tilt)
        {
            float[] temperature = new float[planet.Count], summer = new float[planet.Count], winter = new float[planet.Count], rain = new float[planet.Count], cloud = new float[planet.Count];
            for (int i = 0; i < planet.Count; i++)
            {
                float latitude = planet.Latitude(i);
                float lapse = 6.5f * Math.Max(0, planet.Height[i]);
                (float warmest, float coldest) = Seasons(SeaLevelTemperature(latitude, tilt), SeasonalSwing(latitude, tilt), planet.Height[i] > 0 ? 0.5f : 1);
                (summer[i], winter[i], rain[i]) = (warmest - lapse, coldest - lapse, 900);
                temperature[i] = (summer[i] + winter[i]) / 2;
                cloud[i] = Cloudiness(latitude, planet.Height[i] <= 0, rain[i], 0);
            }
            (planet.Temperature, planet.Summer, planet.Winter, planet.Rain, planet.Cloud) = (temperature, summer, winter, rain, cloud);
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
    /// Stage d: erosion. Each pass, water is routed to the sea: from every vertex to its lowest neighbour, and out
    /// of basins over their lowest rim (basins are filled to it, as lakes and sediment fill them). The ground
    /// wears down where much water runs steeply (the stream power law, solved implicitly from the sea upstream, so
    /// it stays stable however strong), cutting valleys that branch up into the hills. Slopes steeper than they can
    /// stand slump. Basins deep enough when erosion starts are kept as lakes.
    /// </summary>
    internal static class ErosionStage
    {
        /// <summary>How strongly water cuts: per pass, per √(km² of catchment × m of rain), per km to the next vertex.</summary>
        public const float Strength = 0.01f;

        /// <summary>How deep a basin must be, in km, to be a lake rather than a hollow.</summary>
        public const float LakeDepth = 0.03f;

        /// <summary>The share of its first height the ground is raised back by each pass.</summary>
        public const float Uplift = 0.03f;

        public static void Apply(Planet planet, int passes, System.Threading.CancellationToken cancellationToken = default)
        {
            float[] h = planet.Height;
            float[] areas = planet.Areas();
            float sphere = 4 * MathF.PI * planet.Radius * planet.Radius; // km²
            int[] receiver = new int[planet.Count], order = new int[planet.Count];
            float[] flow = new float[planet.Count], filled = new float[planet.Count];
            bool[] lake = new bool[planet.Count];
            float[] original = (float[])h.Clone();
            for (int pass = 0; pass < passes; pass++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // The ground the plates and noise raised is held up: each pass it rises back a little towards where it
                // started, never above. Ridges then keep their height, and the valleys cut between them deepen until
                // their rivers carry away as much as rises.
                if (pass > 0)
                    for (int i = 0; i < planet.Count; i++)
                        if (h[i] > 0 && original[i] > 0)
                            h[i] = Math.Min(h[i] + Uplift * original[i], Math.Max(h[i], original[i]));
                int count = Route(planet, h, receiver, order, filled);
                for (int k = 0; k < count; k++)
                {
                    int i = order[k];
                    if (pass == 0)
                        lake[i] = filled[i] - h[i] > LakeDepth;
                    h[i] = filled[i];
                }

                // Water gathers downstream: each vertex's rain, then (from the top down) all that reaches it.
                for (int i = 0; i < planet.Count; i++)
                    flow[i] = areas[i] * sphere * (planet.Rain != null ? planet.Rain[i] / 1000f : 1f);
                for (int k = count - 1; k >= 0; k--)
                    flow[receiver[order[k]]] += flow[order[k]];

                // From the sea upstream, so each vertex's receiver already has its new height.
                for (int k = 0; k < count; k++)
                {
                    int i = order[k], r = receiver[i];
                    float below = Math.Max(h[r], 0);
                    float f = Strength * MathF.Sqrt(flow[i]) / planet.Distance(i, r);
                    h[i] = Math.Max((h[i] + f * below) / (1 + f), 0.001f);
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
                            float moved = h[j] > 0 ? excess / 4 : Math.Min(excess / 4, h[i] - 0.001f);
                            h[i] -= moved;
                            if (h[j] > 0)
                                h[j] += moved; // What falls into the sea is lost.
                        }
                    }
                }
            }
            planet.Lake = lake;
            planet.Receiver = receiver;
            planet.Flow = flow;
        }

        /// <summary>
        /// Where each land vertex's water goes, by flooding up from the sea (priority-flood): the lowest unreached
        /// vertex next to the reached ones is reached next, from its lowest reached neighbour, which becomes its
        /// receiver. A vertex below that neighbour is in a basin; it's filled to just above it. Returns how many
        /// land vertices there are, in <paramref name="order"/> from the sea upstream.
        /// </summary>
        internal static int Route(Planet planet, float[] h, int[] receiver, int[] order, float[] filled)
        {
            const float Step = 1e-5f; // 1 cm: a filled basin still slopes towards its outlet.
            bool[] reached = new bool[planet.Count];
            PriorityQueue<int, float> queue = new PriorityQueue<int, float>();
            for (int i = 0; i < planet.Count; i++)
            {
                receiver[i] = -1;
                filled[i] = h[i];
                if (h[i] <= 0)
                {
                    reached[i] = true;
                    queue.Enqueue(i, 0);
                }
            }
            int count = 0;
            while (queue.TryDequeue(out int i, out _))
                for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                {
                    int j = planet.Neighbours[n];
                    if (reached[j])
                        continue;
                    reached[j] = true;
                    filled[j] = Math.Max(h[j], Math.Max(filled[i], 0) + Step);
                    receiver[j] = i;
                    order[count++] = j;
                    queue.Enqueue(j, filled[j]);
                }
            return count;
        }
    }

    /// <summary>
    /// Rivers, once the climate is settled: each place's runoff is its rain less what evaporates and plants give
    /// back to the air (after Budyko: in a dry climate nearly all of it, in a wet one nearly all the warmth can take).
    /// Water is routed to the sea as erosion routes it; basins with no way out fill as lakes. A river crossing
    /// land drier than it could be loses water to the air and the ground on its way, so small rivers die out in
    /// deserts and only large ones cross them, as the Nile does.
    /// </summary>
    internal static class HydrologyStage
    {
        /// <summary>How much water could evaporate in a year, in mm, at a yearly mean temperature in °C.</summary>
        public static float Evaporation(float annual) => Math.Max(150, 300 + 45 * annual);

        /// <summary>The share of the rain (mm a year) that runs off rather than evaporating, given what could evaporate.</summary>
        public static float Runoff(float rain, float evaporation) => rain <= 0 ? 0 : rain - rain / MathF.Sqrt(1 + MathF.Pow(rain / evaporation, 2));

        /// <summary>m³/s from km²·m a year.</summary>
        private const float PerYear = 1e6f / 31_557_600f;

        public static void Apply(Planet planet)
        {
            float[] h = planet.Height;
            int[] receiver = new int[planet.Count], order = new int[planet.Count];
            float[] filled = new float[planet.Count];
            int count = ErosionStage.Route(planet, h, receiver, order, filled);
            if (planet.Lake == null)
            {
                bool[] lake = new bool[planet.Count];
                for (int k = 0; k < count; k++)
                    lake[order[k]] = filled[order[k]] - h[order[k]] > ErosionStage.LakeDepth;
                planet.Lake = lake;
            }

            float[] areas = planet.Areas();
            float sphere = 4 * MathF.PI * planet.Radius * planet.Radius;
            float[] flow = new float[planet.Count];
            for (int i = 0; i < planet.Count; i++)
            {
                if (h[i] <= 0)
                    continue;
                float evaporation = Evaporation(planet.Temperature[i]), area = areas[i] * sphere;
                flow[i] = Runoff(planet.Rain[i], evaporation) / 1000 * area * PerYear;
            }
            for (int k = count - 1; k >= 0; k--)
            {
                int i = order[k];
                float deficit = Math.Max(0, Evaporation(planet.Temperature[i]) - planet.Rain[i]) / 1000;
                float lost = (planet.Lake[i] ? 1.0f : 0.25f) * deficit * areas[i] * sphere * PerYear; // A lake evaporates over all of it.
                flow[i] = Math.Max(0, flow[i] - lost);
                if (receiver[i] >= 0)
                    flow[receiver[i]] += flow[i];
            }
            planet.Receiver = receiver;
            planet.Flow = flow;
        }
    }

    /// <summary>What covers the ground: a Köppen climate and the vegetation it supports, or water or ice.</summary>
    internal enum Biome : byte
    {
        Ocean,
        Lake,
        SeaIce,
        IceCap,
        Tundra,
        Taiga,
        ContinentalForest,
        TemperateForest,
        SubtropicalForest,
        TemperateRainforest,
        Shrubland,
        Steppe,
        ColdDesert,
        Desert,
        Savanna,
        MonsoonForest,
        Rainforest,
    }

    /// <summary>
    /// The ground's colour, as a vegetation map would show it: by biome, from the warmest and coldest months'
    /// temperatures and the rain (after Köppen's climates); the sea darker with depth, frozen where its summer is.
    /// </summary>
    internal static class Colouring
    {
        public static float[] Apply(Planet planet)
        {
            float[] colours = new float[planet.Count * 3];
            for (int i = 0; i < planet.Count; i++)
            {
                float h = planet.Height[i];
                Biome biome = Classify(h, planet.Lake?[i] ?? false, planet.Temperature[i], planet.Summer[i], planet.Winter[i], planet.Rain[i]);
                Vector3 c = Colour(biome, h);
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

        /// <summary>
        /// The biome, from height (km), the year's mean, the warmest and the coldest months' temperatures (°C) and the
        /// rain (mm a year), after Köppen: a lake only where rain outweighs evaporation; ice where even summer freezes; tundra where it stays under 10 °C (the tree
        /// line); dry where rain is under 20 mm per °C of the mean, plus 140; then tropical, temperate or continental
        /// by the coldest month (18 °C and −3 °C), each split by rain or summer warmth.
        /// </summary>
        internal static Biome Classify(float height, bool lake, float annual, float summer, float winter, float rain)
        {
            float dry = Math.Max(0, 20 * annual + 140);
            if (lake && rain >= dry)
                return summer < 0 ? Biome.IceCap : Biome.Lake; // In a dry climate a basin is a salt pan instead.
            if (height <= 0)
                return annual < ClimateStage.SeaIceBelow ? Biome.SeaIce : Biome.Ocean;
            if (summer < 0)
                return Biome.IceCap;
            if (summer < 10)
                return Biome.Tundra;
            if (rain < dry)
                return rain >= dry / 2 ? Biome.Steppe : annual >= 18 ? Biome.Desert : Biome.ColdDesert;
            if (winter >= 18)
                return rain >= 1800 ? Biome.Rainforest : rain >= 1100 ? Biome.MonsoonForest : Biome.Savanna;
            if (winter > -3)
                return rain >= 1800 ? Biome.TemperateRainforest : rain < 600 ? Biome.Shrubland : summer >= 22 ? Biome.SubtropicalForest : Biome.TemperateForest;
            return summer < 16 ? Biome.Taiga : Biome.ContinentalForest;
        }

        /// <summary>A biome's colour, as seen from orbit; the sea's by its depth.</summary>
        internal static Vector3 Colour(Biome biome, float height) => biome switch
        {
            Biome.Ocean => Vector3.Lerp(Hex(0x2F84B0), Hex(0x0B2650), MathF.Sqrt(Math.Clamp(-height / 5f, 0, 1))),
            _ => Hex(Natural(biome)),
        };

        /// <summary>A biome's colour as seen from orbit (the ocean's at its shallowest), as RGB.</summary>
        internal static int Natural(Biome biome) => biome switch
        {
            Biome.Ocean => 0x2F84B0,
            Biome.Lake => WaterColour,
            Biome.SeaIce => 0xDCE6EC,
            Biome.IceCap => 0xF2F5F7,
            Biome.Tundra => 0x8B8A6C,
            Biome.Taiga => 0x2F4D35,
            Biome.ContinentalForest => 0x3D6838,
            Biome.TemperateForest => 0x4A7A3A,
            Biome.SubtropicalForest => 0x587F34,
            Biome.TemperateRainforest => 0x2D6544,
            Biome.Shrubland => 0x7F8A4C,
            Biome.Steppe => 0xA9A672,
            Biome.ColdDesert => 0xB8A88C,
            Biome.Desert => 0xD9C28E,
            Biome.Savanna => 0x9A9345,
            Biome.MonsoonForest => 0x5A8530,
            _ => 0x22582A, // Rainforest.
        };

        /// <summary>Rivers' and lakes' colour, as RGB.</summary>
        internal const int WaterColour = 0x2C6A8C;

        /// <summary>A biome's colour on a biome map: as far apart as the legend needs, while still suggesting the ground.</summary>
        internal static int OnMap(Biome biome) => biome switch
        {
            Biome.Ocean => 0x26507A,
            Biome.Lake => 0x4A90C8,
            Biome.SeaIce => 0xCFE0EA,
            Biome.IceCap => 0xFFFFFF,
            Biome.Tundra => 0x9FA8A3,
            Biome.Taiga => 0x2F5D7C,
            Biome.ContinentalForest => 0x3E8E7E,
            Biome.TemperateForest => 0x6DBE45,
            Biome.SubtropicalForest => 0xB2DB6E,
            Biome.TemperateRainforest => 0x146B50,
            Biome.Shrubland => 0xB5651D,
            Biome.Steppe => 0xDDA45A,
            Biome.ColdDesert => 0xBFA28A,
            Biome.Desert => 0xF2D98A,
            Biome.Savanna => 0xC9B23A,
            Biome.MonsoonForest => 0x52A32E,
            _ => 0x0A5C1A, // Rainforest.
        };

        /// <summary>A biome's name, as a legend shows it.</summary>
        public static string Name(Biome biome) => biome switch
        {
            Biome.SeaIce => "Sea ice",
            Biome.IceCap => "Ice cap",
            Biome.ContinentalForest => "Continental forest",
            Biome.TemperateForest => "Temperate forest",
            Biome.SubtropicalForest => "Subtropical forest",
            Biome.TemperateRainforest => "Temperate rainforest",
            Biome.Shrubland => "Mediterranean shrubland",
            Biome.ColdDesert => "Cold desert",
            Biome.Desert => "Hot desert",
            Biome.MonsoonForest => "Monsoon forest",
            Biome.Rainforest => "Tropical rainforest",
            _ => biome.ToString(),
        };
    }
}
