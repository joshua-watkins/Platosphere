using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class PlatonicSolidWorldTests
    {
        // Triangles in the base mesh: squares and pentagons are fanned around a centre vertex.
        [TestMethod]
        [DataRow(Geometry.Tetrahedron, 4)]
        [DataRow(Geometry.Cube, 6 * 4)]
        [DataRow(Geometry.Octahedron, 8)]
        [DataRow(Geometry.Dodecahedron, 12 * 5)]
        [DataRow(Geometry.Icosahedron, 20)]
        [DataRow(Geometry.StackedTetrahedron, 6)]
        public void BaseSolid_HasExpectedTriangleCount(Geometry geometry, int triangles)
        {
            World world = new PlatonicSolidWorld(0, geometry);

            Assert.AreEqual(triangles, world.GetIndexBuffer().Count() / 3);
        }

        [TestMethod]
        [DataRow(Geometry.Tetrahedron)]
        [DataRow(Geometry.Cube)]
        [DataRow(Geometry.Octahedron)]
        [DataRow(Geometry.Dodecahedron)]
        [DataRow(Geometry.Icosahedron)]
        [DataRow(Geometry.StackedTetrahedron)]
        public void Subdivision_CountsFollowEuler(Geometry geometry)
        {
            int baseFaces = new PlatonicSolidWorld(0, geometry).GetIndexBuffer().Count() / 3;

            for (int resolution = 0; resolution <= 3; resolution++)
            {
                World world = new PlatonicSolidWorld(resolution, geometry);
                int faces = world.GetIndexBuffer().Count() / 3;
                int vertices = world.GetVertexBuffer().Count() / 3;

                Assert.AreEqual(baseFaces * (int)Math.Pow(4, resolution), faces, $"faces at {resolution}");
                // A closed triangulated sphere has V = F / 2 + 2.
                Assert.AreEqual(faces / 2 + 2, vertices, $"vertices at {resolution}");
            }
        }

        [TestMethod]
        [DataRow(Geometry.Tetrahedron)]
        [DataRow(Geometry.Cube)]
        [DataRow(Geometry.Octahedron)]
        [DataRow(Geometry.Dodecahedron)]
        [DataRow(Geometry.Icosahedron)]
        [DataRow(Geometry.StackedTetrahedron)]
        public void VerticesLieOnUnitSphere(Geometry geometry)
        {
            Vector3[] vertices = Vertices(new PlatonicSolidWorld(2, geometry));

            foreach (Vector3 v in vertices)
                Assert.AreEqual(1f, v.Length(), 1e-5f);
        }

        [TestMethod]
        [DataRow(Geometry.Tetrahedron)]
        [DataRow(Geometry.Cube)]
        [DataRow(Geometry.Octahedron)]
        [DataRow(Geometry.Dodecahedron)]
        [DataRow(Geometry.Icosahedron)]
        [DataRow(Geometry.StackedTetrahedron)]
        public void IndicesAreInRange(Geometry geometry)
        {
            World world = new PlatonicSolidWorld(2, geometry);
            int vertexCount = world.GetVertexBuffer().Count() / 3;

            Assert.IsTrue(world.GetIndexBuffer().All(i => i >= 0 && i < vertexCount));
        }

        /// <summary>
        /// Every triangle must be wound the same way as the original tetrahedron, which the renderer
        /// draws as front-facing: (B − A) × (C − A) points into the sphere.
        /// </summary>
        [TestMethod]
        [DataRow(Geometry.Tetrahedron)]
        [DataRow(Geometry.Cube)]
        [DataRow(Geometry.Octahedron)]
        [DataRow(Geometry.Dodecahedron)]
        [DataRow(Geometry.Icosahedron)]
        [DataRow(Geometry.StackedTetrahedron)]
        public void TrianglesAreWoundConsistently(Geometry geometry)
        {
            World world = new PlatonicSolidWorld(2, geometry);
            Vector3[] v = Vertices(world);
            int[] index = world.GetIndexBuffer().ToArray();

            for (int i = 0; i < index.Length; i += 3)
            {
                Vector3 a = v[index[i]], b = v[index[i + 1]], c = v[index[i + 2]];
                float facing = Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c);
                Assert.IsLessThan(0f, facing, $"triangle {i / 3}");
            }
        }

        /// <summary>
        /// The mesh is closed with no duplicate or missing triangles: every directed edge appears exactly once,
        /// and its reverse also appears exactly once.
        /// </summary>
        [TestMethod]
        [DataRow(Geometry.Tetrahedron)]
        [DataRow(Geometry.Cube)]
        [DataRow(Geometry.Octahedron)]
        [DataRow(Geometry.Dodecahedron)]
        [DataRow(Geometry.Icosahedron)]
        [DataRow(Geometry.StackedTetrahedron)]
        public void MeshIsClosed(Geometry geometry)
        {
            int[] index = new PlatonicSolidWorld(1, geometry).GetIndexBuffer().ToArray();
            HashSet<(int, int)> edges = new HashSet<(int, int)>();

            for (int i = 0; i < index.Length; i += 3)
                for (int k = 0; k < 3; k++)
                    Assert.IsTrue(edges.Add((index[i + k], index[i + (k + 1) % 3])), "duplicate directed edge");

            foreach ((int from, int to) in edges)
                Assert.Contains((to, from), edges, $"edge {from}->{to} has no neighbour");
        }

        [TestMethod]
        public void NonSolidGeometryThrows()
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PlatonicSolidWorld(0, Geometry.Projection));
        }

        private static Vector3[] Vertices(World world)
        {
            float[] v = world.GetVertexBuffer().ToArray();
            return Enumerable.Range(0, v.Length / 3).Select(i => new Vector3(v[3 * i], v[3 * i + 1], v[3 * i + 2])).ToArray();
        }
    }
}
