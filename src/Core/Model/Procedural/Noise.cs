using System;
using System.Numerics;

namespace Platosphere.Core.Model.Procedural
{
    /// <summary>
    /// Perlin's improved gradient noise in 3D, with its permutation shuffled by a seed, and fractal sums of it.
    /// Sampled at points on the sphere, it has no seam and no pinch at the poles.
    /// </summary>
    internal sealed class Noise
    {
        private readonly int[] permutation = new int[512];

        public Noise(int seed, ulong stream)
        {
            Rng rng = new Rng(seed, stream);
            int[] p = new int[256];
            for (int i = 0; i < 256; i++)
                p[i] = i;
            for (int i = 255; i > 0; i--)
            {
                int j = rng.NextInt(i + 1);
                (p[i], p[j]) = (p[j], p[i]);
            }
            for (int i = 0; i < 512; i++)
                permutation[i] = p[i & 255];
        }

        /// <summary>Noise at a point, roughly from −1 to 1.</summary>
        public float Sample(Vector3 point)
        {
            float x = point.X, y = point.Y, z = point.Z;
            int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y), zi = (int)MathF.Floor(z);
            x -= xi; y -= yi; z -= zi;
            xi &= 255; yi &= 255; zi &= 255;
            float u = Fade(x), v = Fade(y), w = Fade(z);
            int[] p = permutation;
            int a = p[xi] + yi, aa = p[a] + zi, ab = p[a + 1] + zi, b = p[xi + 1] + yi, ba = p[b] + zi, bb = p[b + 1] + zi;
            return Lerp(w,
                Lerp(v, Lerp(u, Grad(p[aa], x, y, z), Grad(p[ba], x - 1, y, z)), Lerp(u, Grad(p[ab], x, y - 1, z), Grad(p[bb], x - 1, y - 1, z))),
                Lerp(v, Lerp(u, Grad(p[aa + 1], x, y, z - 1), Grad(p[ba + 1], x - 1, y, z - 1)), Lerp(u, Grad(p[ab + 1], x, y - 1, z - 1), Grad(p[bb + 1], x - 1, y - 1, z - 1))));
        }

        /// <summary>
        /// A fractal sum: <paramref name="octaves"/> layers, each twice the frequency and <paramref name="persistence"/>
        /// times the strength of the last, scaled so the result stays roughly within −1 to 1.
        /// </summary>
        public float Fractal(Vector3 point, int octaves, float persistence, float frequency = 1)
        {
            float sum = 0, amplitude = 1, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += amplitude * Sample(point * frequency);
                total += amplitude;
                amplitude *= persistence;
                frequency *= 2;
            }
            return sum / total * 1.6f; // A sum of noise rarely reaches its bound; this spreads it to about ±1.
        }

        /// <summary>
        /// Ridged fractal noise: each layer folded at zero so its zero lines become sharp crests, as mountain ridges
        /// are; from about −1 (valleys) to 1 (crests).
        /// </summary>
        public float Ridged(Vector3 point, int octaves, float persistence, float frequency = 1)
        {
            float sum = 0, amplitude = 1, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                float ridge = 1 - MathF.Abs(Sample(point * frequency));
                sum += amplitude * ridge * ridge;
                total += amplitude;
                amplitude *= persistence;
                frequency *= 2;
            }
            return 2 * (sum / total) - 1;
        }

        private static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

        private static float Lerp(float t, float a, float b) => a + t * (b - a);

        private static float Grad(int hash, float x, float y, float z)
        {
            int h = hash & 15;
            float u = h < 8 ? x : y, v = h < 4 ? y : h == 12 || h == 14 ? x : z;
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }
    }
}
