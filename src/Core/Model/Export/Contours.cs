using System;
using System.Collections.Generic;
using System.Numerics;

namespace Platosphere.Core.Model.Export
{
    /// <summary>
    /// Hashes an edge key (one vertex index in the high 32 bits, the other in the low) by mixing all its bits:
    /// long's own hash is the halves XORed, which for neighbouring vertices collides almost every time.
    /// </summary>
    internal sealed class EdgeKeyComparer : IEqualityComparer<long>
    {
        public static readonly EdgeKeyComparer Instance = new EdgeKeyComparer();

        public bool Equals(long x, long y) => x == y;

        public int GetHashCode(long key) => (int)((ulong)key * 0x9E3779B97F4A7C15UL >> 32);
    }

    /// <summary>A line on the globe: points on the unit sphere, in order, and whether it closes back on its start.</summary>
    internal sealed record GlobeLine(IReadOnlyList<Vector3> Points, bool IsClosed);

    /// <summary>
    /// Contour lines traced from a world's mesh by marching triangles: a triangle whose corners lie either side of a
    /// height holds a stretch of that contour, between the two edges where the height is crossed, and the stretches
    /// join, edge by shared edge, into lines. On a closed mesh every contour closes.
    /// </summary>
    internal static class Contours
    {
        /// <summary>
        /// The lines at <paramref name="level"/>. A corner counts as above it only if it's strictly higher, so a coast
        /// at level 0 runs round land, and ground exactly at sea level is sea.
        /// </summary>
        /// <param name="directions">Each vertex's direction from the centre, as x, y, z triples (see <see cref="World.World.GetDirections"/>).</param>
        /// <param name="elevations">Each vertex's height.</param>
        /// <param name="indices">Three vertex indices a triangle.</param>
        public static List<GlobeLine> Trace(float[] directions, float[] elevations, int[] indices, float level)
        {
            ArgumentNullException.ThrowIfNull(directions);
            ArgumentNullException.ThrowIfNull(elevations);
            ArgumentNullException.ThrowIfNull(indices);
            if (directions.Length != elevations.Length * 3)
                throw new ArgumentException("There must be a direction for each height.");

            // Each crossed edge, keyed by its two vertices, gets a point; each crossing triangle a stretch between two.
            Dictionary<long, int> pointOfEdge = new Dictionary<long, int>(EdgeKeyComparer.Instance);
            List<Vector3> points = new List<Vector3>();
            List<(int A, int B)> stretches = new List<(int, int)>();
            Span<int> corner = stackalloc int[3];
            Span<int> crossing = stackalloc int[2];
            for (int t = 0; t + 2 < indices.Length; t += 3)
            {
                (corner[0], corner[1], corner[2]) = (indices[t], indices[t + 1], indices[t + 2]);
                int above = 0;
                for (int k = 0; k < 3; k++)
                    if (elevations[corner[k]] > level)
                        above++;
                if (above == 0 || above == 3)
                    continue;
                int found = 0;
                for (int k = 0; k < 3; k++)
                {
                    int a = corner[k], b = corner[(k + 1) % 3];
                    if (elevations[a] > level != elevations[b] > level)
                        crossing[found++] = PointOn(a, b);
                }
                stretches.Add((crossing[0], crossing[1]));
            }

            int PointOn(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (!pointOfEdge.TryGetValue(key, out int index))
                {
                    float ea = elevations[a], eb = elevations[b], f = (level - ea) / (eb - ea);
                    Vector3 pa = new Vector3(directions[3 * a], directions[3 * a + 1], directions[3 * a + 2]);
                    Vector3 pb = new Vector3(directions[3 * b], directions[3 * b + 1], directions[3 * b + 2]);
                    index = points.Count;
                    points.Add(Vector3.Normalize(Vector3.Lerp(pa, pb, f)));
                    pointOfEdge.Add(key, index);
                }
                return index;
            }

            return Join(points, stretches);
        }

        /// <summary>Joins stretches that share points into lines. A point is shared by at most two stretches.</summary>
        internal static List<GlobeLine> Join(List<Vector3> points, List<(int A, int B)> stretches)
        {
            // Each point's stretches (at most two), as indices into stretches; −1 for none.
            int[] first = new int[points.Count], second = new int[points.Count];
            Array.Fill(first, -1);
            Array.Fill(second, -1);
            void Link(int point, int stretch)
            {
                if (first[point] < 0)
                    first[point] = stretch;
                else
                    second[point] = stretch;
            }
            for (int s = 0; s < stretches.Count; s++)
            {
                Link(stretches[s].A, s);
                Link(stretches[s].B, s);
            }

            bool[] used = new bool[stretches.Count];
            List<GlobeLine> lines = new List<GlobeLine>();
            int Other(int point, int stretch) => first[point] == stretch ? second[point] : first[point];
            int Far(int stretch, int point) => stretches[stretch].A == point ? stretches[stretch].B : stretches[stretch].A;

            for (int s = 0; s < stretches.Count; s++)
            {
                if (used[s])
                    continue;
                used[s] = true;
                // Forward from B, then, unless it came round, backward from A; the backward part goes first.
                List<int> forward = new List<int> { stretches[s].A, stretches[s].B };
                bool closed = false;
                for (int point = stretches[s].B, stretch = s; ;)
                {
                    int next = Other(point, stretch);
                    if (next < 0 || used[next])
                        break; // An open end.
                    used[next] = true;
                    point = Far(next, point);
                    stretch = next;
                    if (point == forward[0])
                    {
                        closed = true;
                        break;
                    }
                    forward.Add(point);
                }
                if (!closed)
                {
                    List<int> backward = new List<int>();
                    for (int point = stretches[s].A, stretch = s; ;)
                    {
                        int next = Other(point, stretch);
                        if (next < 0 || used[next])
                            break;
                        used[next] = true;
                        point = Far(next, point);
                        stretch = next;
                        backward.Add(point);
                    }
                    backward.Reverse();
                    backward.AddRange(forward);
                    forward = backward;
                }
                Vector3[] line = new Vector3[forward.Count];
                for (int i = 0; i < line.Length; i++)
                    line[i] = points[forward[i]];
                lines.Add(new GlobeLine(line, closed));
            }
            return lines;
        }

        /// <summary>
        /// The levels for contours every <paramref name="interval"/> from <paramref name="lowest"/> to
        /// <paramref name="highest"/> (strictly between them), except sea level, in order, each with whether it's an index contour (every
        /// <paramref name="indexEvery"/>th from sea level, drawn heavier).
        /// </summary>
        public static List<(float Level, bool IsIndex)> Levels(float lowest, float highest, float interval, int indexEvery = 5)
        {
            if (!(interval > 0))
                throw new ArgumentOutOfRangeException(nameof(interval), interval, "The interval must be above zero.");
            List<(float, bool)> levels = new List<(float, bool)>();
            // Strictly between the extremes: a contour at the very lowest or highest point would be a dot.
            for (long k = (long)MathF.Floor(lowest / interval) + 1; k * interval < highest; k++)
                if (k != 0) // Sea level is the coastline, drawn on its own.
                    levels.Add((k * interval, indexEvery > 0 && k % indexEvery == 0));
            return levels;
        }
    }
}
