using System;
using System.Collections.Generic;
using System.Numerics;

namespace Platosphere.Core.Model.Procedural
{
    /// <summary>
    /// The world as the stages work on it: the mesh's vertices (as directions on the unit sphere) and which are
    /// neighbours, and a value of each field per vertex. Each stage reads the fields before it and writes its own.
    /// </summary>
    internal sealed class Planet
    {
        public Planet(float[] directions, int[] indices, float radius)
        {
            Count = directions.Length / 3;
            Directions = new Vector3[Count];
            for (int i = 0; i < Count; i++)
                Directions[i] = new Vector3(directions[3 * i], directions[3 * i + 1], directions[3 * i + 2]);
            Indices = indices;
            Radius = radius;
            (NeighbourStart, Neighbours) = Adjacency(Count, indices);
            Height = new float[Count];
        }

        public int Count { get; }

        /// <summary>Each vertex's direction from the centre: unit length.</summary>
        public Vector3[] Directions { get; }

        public int[] Indices { get; }

        /// <summary>The world's mean radius in km, to turn angles into distances.</summary>
        public float Radius { get; }

        /// <summary>Vertex i's neighbours are Neighbours[NeighbourStart[i]] up to Neighbours[NeighbourStart[i + 1]].</summary>
        public int[] NeighbourStart { get; }
        public int[] Neighbours { get; }

        /// <summary>Height in km above sea level (negative below it), once the shape is set; raw relief before that.</summary>
        public float[] Height { get; set; }

        /// <summary>
        /// Mean yearly temperature at the surface in °C, the warmest and coldest months' means, and rain in mm a
        /// year; null until climate runs.
        /// </summary>
        public float[] Temperature { get; set; }
        public float[] Summer { get; set; }
        public float[] Winter { get; set; }
        public float[] Rain { get; set; }

        /// <summary>The share of the sky clouds cover in a typical year, 0 to 1; null until climate runs.</summary>
        public float[] Cloud { get; set; }

        /// <summary>The ocean's currents and the warmth they carry; null until climate runs.</summary>
        public Ocean Ocean { get; set; }

        /// <summary>Which vertices are lakes: basins with no way out that water fills. Null until erosion or hydrology runs.</summary>
        public bool[] Lake { get; set; }

        /// <summary>
        /// Where each land vertex's water goes (−1 for the sea), and how much water passes through it: during erosion
        /// in km² of catchment times m of rain a year; after hydrology, the river's mean flow in m³/s. Null until
        /// erosion or hydrology runs.
        /// </summary>
        public int[] Receiver { get; set; }
        public float[] Flow { get; set; }

        /// <summary>The angle between two vertices, in radians.</summary>
        public float Angle(int a, int b) => MathF.Acos(Math.Clamp(Vector3.Dot(Directions[a], Directions[b]), -1f, 1f));

        /// <summary>The distance along the surface between two vertices, in km.</summary>
        public float Distance(int a, int b) => Angle(a, b) * Radius;

        /// <summary>Each vertex's latitude, in radians.</summary>
        public float Latitude(int i) => MathF.Asin(Math.Clamp(Directions[i].Z, -1f, 1f));

        /// <summary>The share of the sphere's surface each vertex stands for (they sum to about 1).</summary>
        public float[] Areas()
        {
            float[] areas = new float[Count];
            double total = 0;
            for (int t = 0; t + 2 < Indices.Length; t += 3)
            {
                Vector3 a = Directions[Indices[t]], b = Directions[Indices[t + 1]], c = Directions[Indices[t + 2]];
                float area = Vector3.Cross(b - a, c - a).Length() / 6; // A third of the triangle each.
                areas[Indices[t]] += area;
                areas[Indices[t + 1]] += area;
                areas[Indices[t + 2]] += area;
                total += 3 * area;
            }
            for (int i = 0; i < Count; i++)
                areas[i] = (float)(areas[i] / total);
            return areas;
        }

        private static (int[] Start, int[] Neighbours) Adjacency(int count, int[] indices)
        {
            // Every edge both ways, as (from << 32 | to), sorted: each vertex's neighbours are then a run, in order.
            long[] pairs = new long[indices.Length * 2];
            int n = 0;
            for (int t = 0; t + 2 < indices.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    long a = indices[t + k], b = indices[t + (k + 1) % 3];
                    pairs[n++] = a << 32 | b;
                    pairs[n++] = b << 32 | a;
                }
            Array.Sort(pairs, 0, n);
            int[] start = new int[count + 1];
            List<int> neighbours = new List<int>(n / 2);
            int vertex = 0;
            for (int i = 0; i < n; i++)
            {
                if (i > 0 && pairs[i] == pairs[i - 1])
                    continue; // An edge shared by two triangles appears twice.
                int from = (int)(pairs[i] >> 32);
                while (vertex < from)
                    start[++vertex] = neighbours.Count;
                neighbours.Add((int)(pairs[i] & 0xFFFFFFFF));
            }
            while (vertex < count)
                start[++vertex] = neighbours.Count;
            return (start, neighbours.ToArray());
        }

        /// <summary>
        /// Distances over the mesh from a set of starting vertices (Dijkstra's algorithm), along edges
        /// <paramref name="allowed"/> lets through, each costing <paramref name="cost"/>. Returns each vertex's
        /// cost and the start it was reached from (−1 if never reached).
        /// </summary>
        public (float[] Cost, int[] From) Spread(IEnumerable<int> starts, Func<int, int, float> cost, Func<int, int, bool> allowed = null, float limit = float.PositiveInfinity)
        {
            float[] best = new float[Count];
            int[] from = new int[Count];
            Array.Fill(best, float.PositiveInfinity);
            Array.Fill(from, -1);
            PriorityQueue<int, float> queue = new PriorityQueue<int, float>();
            foreach (int s in starts)
            {
                best[s] = 0;
                from[s] = s;
                queue.Enqueue(s, 0);
            }
            while (queue.TryDequeue(out int i, out float d))
            {
                if (d > best[i])
                    continue;
                for (int n = NeighbourStart[i]; n < NeighbourStart[i + 1]; n++)
                {
                    int j = Neighbours[n];
                    if (allowed != null && !allowed(i, j))
                        continue;
                    float next = d + cost(i, j);
                    if (next < best[j] && next <= limit)
                    {
                        best[j] = next;
                        from[j] = from[i];
                        queue.Enqueue(j, next);
                    }
                }
            }
            return (best, from);
        }
    }
}
