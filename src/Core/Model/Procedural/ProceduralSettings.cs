using System;

namespace Platosphere.Core.Model.Procedural
{
    /// <summary>
    /// What a procedural world is made from: a seed and a few settings, and which stages run. The same settings
    /// always make the same world, on any machine, so a saved world keeps these rather than its heights.
    /// </summary>
    public sealed record ProceduralSettings
    {
        /// <summary>The seed every random choice follows.</summary>
        public int Seed { get; init; } = 1;

        /// <summary>Stage a: heights from fractal noise, for land and sea floor everywhere.</summary>
        public bool Noise { get; init; } = true;

        /// <summary>Stage b: tectonic plates, which make continents, and ranges, trenches and ridges where they meet.</summary>
        public bool Plates { get; init; } = true;

        /// <summary>Stage c: temperature and rain from latitude, tilt, height and wind, which colour the ground by biome.</summary>
        public bool Climate { get; init; } = true;

        /// <summary>Stage d: rain carries the ground downhill, cutting valleys and filling basins.</summary>
        public bool Erosion { get; init; } = true;

        /// <summary>Stage e: the world baked into plate carrée maps, for shading its relief and exporting it as maps.</summary>
        public bool Bake { get; init; } = true;

        /// <summary>The share of the surface above sea level, from 5% to 95%.</summary>
        public float LandShare { get; init; } = 0.29f;

        /// <summary>How many tectonic plates the surface is split into.</summary>
        public int PlateCount { get; init; } = 14;

        /// <summary>How rugged the noise is, from 0 (smooth) to 1 (rough).</summary>
        public float Roughness { get; init; } = 0.5f;

        /// <summary>How many times erosion runs over the whole world.</summary>
        public int ErosionPasses { get; init; } = 30;

        /// <summary>The least and most of the surface <see cref="LandShare"/> can make land.</summary>
        public const float MinLandShare = 0.05f, MaxLandShare = 0.95f;
        /// <summary>The fewest and most tectonic plates, for <see cref="PlateCount"/>.</summary>
        public const int MinPlates = 2, MaxPlates = 40;
        /// <summary>The most <see cref="ErosionPasses"/>.</summary>
        public const int MaxErosionPasses = 200;

        /// <summary>Why these settings can't be used, or null if they can.</summary>
        public string Validate()
        {
            if (!(LandShare >= MinLandShare && LandShare <= MaxLandShare))
                return "The land share must be from 5% to 95%.";
            if (PlateCount < MinPlates || PlateCount > MaxPlates)
                return $"There must be from {MinPlates} to {MaxPlates} plates.";
            if (!(Roughness >= 0 && Roughness <= 1))
                return "The roughness must be from 0 to 1.";
            if (ErosionPasses < 0 || ErosionPasses > MaxErosionPasses)
                return $"There must be from 0 to {MaxErosionPasses} erosion passes.";
            return null;
        }
    }

    /// <summary>A small, fast random number generator (SplitMix64) whose sequence is fixed for a seed, on every machine.</summary>
    internal sealed class Rng
    {
        private ulong state;

        public Rng(int seed, ulong stream = 0) => state = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL ^ (stream + 1) * 0xD1B54A32D192ED03UL;

        public ulong Next()
        {
            ulong z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>From 0 (inclusive) to 1 (exclusive).</summary>
        public double NextDouble() => (Next() >> 11) * (1.0 / (1UL << 53));

        public int NextInt(int below) => (int)(NextDouble() * below);

        /// <summary>A direction chosen evenly over the sphere.</summary>
        public System.Numerics.Vector3 NextDirection()
        {
            double z = 2 * NextDouble() - 1, angle = 2 * Math.PI * NextDouble(), r = Math.Sqrt(1 - z * z);
            return new System.Numerics.Vector3((float)(r * Math.Cos(angle)), (float)(r * Math.Sin(angle)), (float)z);
        }
    }
}
