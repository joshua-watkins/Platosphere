using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class ResolutionTests
    {
        private static readonly Geometry[] AllGeometries =
        {
            Geometry.Projection, Geometry.Tetrahedron, Geometry.Cube, Geometry.Octahedron, Geometry.Dodecahedron, Geometry.Icosahedron,
            Geometry.StackedTetrahedron
        };

        [TestMethod]
        public void MeshSize_MatchesTheBuiltMesh()
        {
            foreach (Geometry geometry in AllGeometries)
                for (int level = 1; level <= 4; level++)
                {
                    World world = World.Create(geometry, level);
                    (long vertices, long triangles) = World.MeshSize(geometry, level);

                    Assert.AreEqual(world.GetVertexBuffer().Length / 3, vertices, $"{geometry} {level} vertices");
                    Assert.AreEqual(world.GetIndexBuffer().Length / 3, triangles, $"{geometry} {level} triangles");
                }
        }

        [TestMethod]
        [DataRow(Geometry.Tetrahedron, 4L)]
        [DataRow(Geometry.Octahedron, 8L)]
        [DataRow(Geometry.Icosahedron, 20L)]
        [DataRow(Geometry.Cube, 24L)] // 6 squares, each a fan of 4.
        [DataRow(Geometry.Dodecahedron, 60L)] // 12 pentagons, each a fan of 5.
        [DataRow(Geometry.StackedTetrahedron, 6L)]
        public void MeshSize_GrowsFourfoldFromTheBaseSolid(Geometry geometry, long baseTriangles)
        {
            Assert.AreEqual(baseTriangles, World.MeshSize(geometry, 0).Triangles);
            Assert.AreEqual(baseTriangles << 30, World.MeshSize(geometry, 15).Triangles);
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(16)]
        [DataRow(-1)]
        public void Create_RejectsLevelsOutsideTheValidRange(int level)
        {
            Assert.IsNotNull(World.GetResolutionError(Geometry.Tetrahedron, level));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => World.Create(Geometry.Tetrahedron, level));
        }

        [TestMethod]
        public void Create_AcceptsTheLowestLevel()
        {
            foreach (Geometry geometry in AllGeometries)
                Assert.IsNotNull(World.Create(geometry, World.MinResolution));
        }

        [TestMethod]
        [DataRow(Geometry.Tetrahedron, 13)]
        [DataRow(Geometry.Projection, 13)]
        [DataRow(Geometry.Octahedron, 13)]
        [DataRow(Geometry.Icosahedron, 12)]
        [DataRow(Geometry.Cube, 12)]
        [DataRow(Geometry.Dodecahedron, 11)]
        [DataRow(Geometry.StackedTetrahedron, 13)]
        public void LargestBuildableLevel(Geometry geometry, int largest)
        {
            // Not built (that would take gigabytes): only the size check is tested.
            Assert.IsNull(World.GetResolutionError(geometry, largest));
            Assert.IsLessThanOrEqualTo(World.MaxTriangles, World.MeshSize(geometry, largest).Triangles);

            string error = World.GetResolutionError(geometry, largest + 1);
            Assert.IsNotNull(error);
            StringAssert.Contains(error, "at most");
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => World.Create(geometry, largest + 1));
        }

        [TestMethod]
        public void MaxTriangles_FitsAnIndexArray()
        {
            Assert.AreEqual(World.MaxTriangles, Array.MaxLength / 3L);
        }

        [TestMethod]
        public void NoGeometryCanBeBuiltAtTheTopOfTheValidRange()
        {
            // The range is 1–15 as decided, but 14 and 15 exceed the array limit for every geometry.
            foreach (Geometry geometry in AllGeometries)
            {
                Assert.IsNotNull(World.GetResolutionError(geometry, 14), geometry.ToString());
                Assert.IsNotNull(World.GetResolutionError(geometry, 15), geometry.ToString());
            }
        }

        [TestMethod]
        public void ExpectedRange()
        {
            Assert.IsFalse(World.IsExpectedResolution(4));
            Assert.IsTrue(World.IsExpectedResolution(5));
            Assert.IsTrue(World.IsExpectedResolution(11));
            Assert.IsFalse(World.IsExpectedResolution(12));
            Assert.IsTrue(Enumerable.Range(World.MinExpectedResolution, World.MaxExpectedResolution - World.MinExpectedResolution + 1)
                .All(level => level >= World.MinResolution && level <= World.MaxResolution));
        }

        [TestMethod]
        public void Create_RejectsUnknownGeometry()
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => World.Create(Geometry.Unknown, 5));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => World.Create((Geometry)99, 5));
            Assert.IsNotNull(World.GetResolutionError(Geometry.Unknown, 5));
        }
    }
}
