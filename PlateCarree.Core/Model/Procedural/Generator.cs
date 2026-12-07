using System;
using System.Diagnostics;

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
                ClimateStage.Apply(planet, tilt);
                Time("c climate");
            }
            if (settings.Erosion && settings.ErosionPasses > 0)
            {
                ErosionStage.Apply(planet, settings.ErosionPasses);
                if (settings.Climate)
                    ClimateStage.Apply(planet, tilt); // The temperatures follow the new heights.
                Time("d erosion");
            }
            float[] colours = Colouring.Apply(planet, tilt);
            BakedMaps maps = null;
            if (settings.Bake)
            {
                maps = BakedMaps.Bake(planet.Directions, planet.Indices, planet.Height, colours, BakedMaps.WidthFor(planet.Count));
                Time("e bake");
            }
            return new ProceduralWorld(planet.Height, colours, maps, timings.ToString().TrimEnd(' ', ';'));
        }
    }
}
