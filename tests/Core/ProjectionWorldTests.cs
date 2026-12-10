using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class ProjectionWorldTests
    {
        [TestMethod]
        [DataRow(3, 3)]
        [DataRow(8, 5)]
        [DataRow(36, 19)]
        public void Grid_HasExpectedCounts(int longitudes, int latitudes)
        {
            World world = new ProjectionWorld(longitudes, latitudes);
            int rings = latitudes - 2;

            Assert.AreEqual(2 + rings * longitudes, world.GetVertexBuffer().Count() / 3);
            // Two polar caps of one triangle per longitude, and two triangles per quad between rings.
            Assert.AreEqual(2 * longitudes + 2 * (rings - 1) * longitudes, world.GetIndexBuffer().Count() / 3);
        }

        [TestMethod]
        public void Grid_VerticesAreAtGridCoordinates()
        {
            // 8 longitudes, 5 latitudes: rings at −45°, 0°, 45°, longitudes every 45° from −180°.
            Vector3[] v = Vertices(new ProjectionWorld(8, 5));

            Assert.AreEqual(-Vector3.UnitZ, v[0]);
            Assert.AreEqual(Vector3.UnitZ, v[^1]);
            for (int r = 0; r < 3; r++)
                for (int o = 0; o < 8; o++)
                {
                    Vector3 p = v[1 + 8 * r + o];
                    Assert.AreEqual(-45 + 45 * r, MathF.Asin(p.Z) * 180 / MathF.PI, 1e-4f, $"latitude of ring {r}");
                    // Compare modulo 360°: −180° and 180° are the same meridian.
                    float longitude = MathF.Atan2(p.Y, p.X) * 180 / MathF.PI;
                    float difference = MathF.IEEERemainder(longitude - (-180 + 45 * o), 360);
                    Assert.AreEqual(0f, difference, 1e-4f, $"longitude {o}");
                }
        }

        [TestMethod]
        public void Grid_TrianglesAreWoundConsistently()
        {
            World world = new ProjectionWorld(16, 9);
            Vector3[] v = Vertices(world);
            int[] index = world.GetIndexBuffer().ToArray();

            for (int i = 0; i < index.Length; i += 3)
            {
                Vector3 a = v[index[i]], b = v[index[i + 1]], c = v[index[i + 2]];
                Assert.IsLessThan(0f, Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c), $"triangle {i / 3}");
            }
        }

        [TestMethod]
        public void Grid_MeshIsClosed()
        {
            int[] index = new ProjectionWorld(16, 9).GetIndexBuffer().ToArray();
            HashSet<(int, int)> edges = new HashSet<(int, int)>();

            for (int i = 0; i < index.Length; i += 3)
                for (int k = 0; k < 3; k++)
                    Assert.IsTrue(edges.Add((index[i + k], index[i + (k + 1) % 3])), "duplicate directed edge");

            foreach ((int from, int to) in edges)
                Assert.Contains((to, from), edges, $"edge {from}->{to} has no neighbour");
        }

        [TestMethod]
        public void Grid_RejectsDegenerateSizes()
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProjectionWorld(2, 5));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProjectionWorld(8, 2));
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(4)]
        [DataRow(6)]
        public void ResolutionLevel_MatchesPlatonicVertexCount(int level)
        {
            int projection = new ProjectionWorld(level).GetVertexBuffer().Count() / 3;
            int tetrahedron = new PlatonicSolidWorld(level, Geometry.Tetrahedron).GetVertexBuffer().Count() / 3;

            // 2·4^level + 2 for the tetrahedron; within one ring of that for the grid.
            Assert.AreEqual(tetrahedron, projection, 2 << level);
        }

        [TestMethod]
        public void Create_BuildsEachGeometry()
        {
            Assert.IsInstanceOfType<ProjectionWorld>(World.Create(Geometry.Projection, 3));
            Assert.IsInstanceOfType<PlatonicSolidWorld>(World.Create(Geometry.Cube, 3));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => World.Create(Geometry.Unknown, 3));
        }

        private static Vector3[] Vertices(World world)
        {
            float[] v = world.GetVertexBuffer().ToArray();
            return Enumerable.Range(0, v.Length / 3).Select(i => new Vector3(v[3 * i], v[3 * i + 1], v[3 * i + 2])).ToArray();
        }
    }
}
