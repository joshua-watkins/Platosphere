using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Platosphere.Core.Model.World
{
    /// <summary>
    /// The five Platonic solids, and the stacked tetrahedron, inscribed in the unit sphere.
    /// </summary>
    internal static class PlatonicSolids
    {
        /// <summary>
        /// Unit-length vertices, and faces as vertex indices in cyclic order around each face.
        /// Winding is not normalized; callers orient faces themselves.
        /// </summary>
        public static (Vector3[] Vertices, int[][] Faces) Create(Geometry geometry)
        {
            return geometry switch
            {
                Geometry.Tetrahedron => Tetrahedron(),
                Geometry.Cube => Cube(),
                Geometry.Octahedron => Octahedron(),
                Geometry.Dodecahedron => Dodecahedron(),
                Geometry.Icosahedron => Icosahedron(),
                Geometry.StackedTetrahedron => StackedTetrahedron(),
                _ => throw new ArgumentOutOfRangeException(nameof(geometry), geometry, "Not a Platonic solid.")
            };
        }

        private static readonly float GoldenRatio = (1 + MathF.Sqrt(5)) / 2;

        private static (Vector3[], int[][]) Tetrahedron()
        {
            // The original hand-placed tetrahedron: one vertex at the north pole.
            Vector3[] vertices =
            {
                new Vector3(0, 0, 1),
                new Vector3(-MathF.Sqrt(2.0f / 9), -MathF.Sqrt(2.0f / 3), -1.0f / 3),
                new Vector3(MathF.Sqrt(8.0f / 9), 0, -1.0f / 3),
                new Vector3(-MathF.Sqrt(2.0f / 9), MathF.Sqrt(2.0f / 3), -1.0f / 3),
            };
            return (vertices, TrianglesByEdgeLength(vertices));
        }

        /// <summary>
        /// A vertex at each pole and three on the equator, at longitudes 0°, 120° and −120°: the octahedron's
        /// arrangement with three equatorial vertices instead of four. Its edges aren't all the same length (√2 to
        /// a pole, √3 along the equator), so its faces are listed rather than found by edge length.
        /// </summary>
        private static (Vector3[], int[][]) StackedTetrahedron()
        {
            float s = MathF.Sqrt(3) / 2;
            Vector3[] vertices =
            {
                Vector3.UnitZ, -Vector3.UnitZ,
                Vector3.UnitX, new Vector3(-0.5f, s, 0), new Vector3(-0.5f, -s, 0),
            };
            int[][] faces =
            {
                new[] { 0, 2, 3 }, new[] { 0, 3, 4 }, new[] { 0, 4, 2 },
                new[] { 1, 2, 3 }, new[] { 1, 3, 4 }, new[] { 1, 4, 2 },
            };
            return (vertices, faces);
        }

        private static (Vector3[], int[][]) Octahedron()
        {
            Vector3[] vertices =
            {
                Vector3.UnitX, -Vector3.UnitX,
                Vector3.UnitY, -Vector3.UnitY,
                Vector3.UnitZ, -Vector3.UnitZ,
            };
            return (vertices, TrianglesByEdgeLength(vertices));
        }

        private static (Vector3[], int[][]) Icosahedron()
        {
            Vector3[] unit = CyclicPermutations(1, GoldenRatio).Select(Vector3.Normalize).ToArray();
            return (unit, TrianglesByEdgeLength(unit));
        }

        /// <summary>The 12 points (0, ±a, ±b), (±a, ±b, 0), (±b, 0, ±a).</summary>
        private static List<Vector3> CyclicPermutations(float a, float b)
        {
            List<Vector3> points = new List<Vector3>();
            foreach (float p in new[] { -a, a })
                foreach (float q in new[] { -b, b })
                {
                    points.Add(new Vector3(0, p, q));
                    points.Add(new Vector3(p, q, 0));
                    points.Add(new Vector3(q, 0, p));
                }
            return points;
        }

        private static (Vector3[], int[][]) Cube()
        {
            List<Vector3> vertices = new List<Vector3>();
            foreach (float x in new[] { -1f, 1f })
                foreach (float y in new[] { -1f, 1f })
                    foreach (float z in new[] { -1f, 1f })
                        vertices.Add(Vector3.Normalize(new Vector3(x, y, z)));
            Vector3[] unit = vertices.ToArray();

            // Face normals of the cube are the octahedron's vertices.
            return (unit, FacesByNormal(unit, Octahedron().Item1, 4));
        }

        private static (Vector3[], int[][]) Dodecahedron()
        {
            List<Vector3> vertices = new List<Vector3>();
            foreach (float x in new[] { -1f, 1f })
                foreach (float y in new[] { -1f, 1f })
                    foreach (float z in new[] { -1f, 1f })
                        vertices.Add(new Vector3(x, y, z));
            vertices.AddRange(CyclicPermutations(1 / GoldenRatio, GoldenRatio));
            Vector3[] unit = vertices.Select(Vector3.Normalize).ToArray();

            // Face normals are the vertices of the dual icosahedron. For this orientation that is
            // (0, ±φ, ±1) and its permutations, not the (0, ±1, ±φ) icosahedron above.
            Vector3[] normals = CyclicPermutations(GoldenRatio, 1).Select(Vector3.Normalize).ToArray();
            return (unit, FacesByNormal(unit, normals, 5));
        }

        /// <summary>
        /// For solids with triangular faces: every triple of mutually adjacent vertices (at edge length) is a face.
        /// </summary>
        private static int[][] TrianglesByEdgeLength(Vector3[] vertices)
        {
            float edge = float.MaxValue;
            for (int i = 0; i < vertices.Length; i++)
                for (int j = i + 1; j < vertices.Length; j++)
                    edge = MathF.Min(edge, Vector3.Distance(vertices[i], vertices[j]));

            bool Adjacent(int i, int j) => MathF.Abs(Vector3.Distance(vertices[i], vertices[j]) - edge) < 1e-4f;

            List<int[]> faces = new List<int[]>();
            for (int i = 0; i < vertices.Length; i++)
                for (int j = i + 1; j < vertices.Length; j++)
                    for (int k = j + 1; k < vertices.Length; k++)
                        if (Adjacent(i, j) && Adjacent(j, k) && Adjacent(i, k))
                            faces.Add(new[] { i, j, k });
            return faces.ToArray();
        }

        /// <summary>
        /// For each face normal, the face is the <paramref name="sides"/> vertices furthest along it,
        /// sorted into cyclic order around the normal.
        /// </summary>
        private static int[][] FacesByNormal(Vector3[] vertices, Vector3[] normals, int sides)
        {
            return normals.Select(normal =>
            {
                int[] face = Enumerable.Range(0, vertices.Length)
                    .OrderByDescending(i => Vector3.Dot(vertices[i], normal))
                    .Take(sides)
                    .ToArray();

                Vector3 centre = face.Aggregate(Vector3.Zero, (sum, i) => sum + vertices[i]) / sides;
                Vector3 u = Vector3.Normalize(vertices[face[0]] - centre);
                Vector3 w = Vector3.Cross(normal, u);
                return face
                    .OrderBy(i => MathF.Atan2(Vector3.Dot(vertices[i] - centre, w), Vector3.Dot(vertices[i] - centre, u)))
                    .ToArray();
            }).ToArray();
        }
    }
}
