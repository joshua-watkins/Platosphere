using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model.World;

namespace PlateCarree.Tests
{
    [TestClass]
    public class WorldTests
    {
        [TestMethod]
        public void ApplyMaps_ReadsEachVertexsCoordinateFromItsDirection()
        {
            World world = new PlatonicSolidWorld(0, Geometry.Octahedron); // Its six vertices are the unit axes.

            // Elevation 1 at longitude 90 (the +Y vertex), 0 elsewhere, on the unit sphere.
            world.ApplyMaps(Geoids.UnitSphere, (lon, lat) => MathF.Abs(lon - 90) < 1e-3f && MathF.Abs(lat) < 1e-3f ? 1 : 0,
                (lon, lat) => 0, (lon, lat, channel) => 0);

            float[] v = world.GetVertexBuffer();
            int raised = 0;
            for (int i = 0; i < v.Length; i += 3)
            {
                float length = MathF.Sqrt(v[i] * v[i] + v[i + 1] * v[i + 1] + v[i + 2] * v[i + 2]);
                if (MathF.Abs(length - 2) < 1e-4f)
                {
                    raised++;
                    Assert.AreEqual(2, v[i + 1], 1e-4f, "the raised vertex is the one on +Y");
                }
                else
                    Assert.AreEqual(1, length, 1e-4f);
            }
            Assert.AreEqual(1, raised);
        }

        [TestMethod]
        public void MapDetail_IsWidthSquaredOverPi()
        {
            Assert.AreEqual(0, World.MapDetail(0));
            Assert.AreEqual(333_772, World.MapDetail(1024)); // 1024² / π = 333,772.1
            Assert.AreEqual(148_510_660, World.MapDetail(21600)); // NASA Blue Marble's 500 m map.
        }

        // Icosahedron vertices by level: 10 × 4^level + 2.
        [TestMethod]
        [DataRow(1024, 7)] // 333,772 points: level 7 has 163,842 vertices; level 8 would add 491,520, only 169,930 of them new detail.
        [DataRow(5400, 10)] // 9,281,916 points: level 10's 10,485,762 vertices (from 2,621,442) are mostly new detail.
        [DataRow(21600, 11)] // Would be 12, but auto stays within the usual range.
        [DataRow(16, 1)] // Too little detail for anything above the minimum.
        public void AutoResolution_Icosahedron(int mapWidth, int level)
            => Assert.AreEqual(level, World.AutoResolution(Geometry.Icosahedron, mapWidth));

        /// <summary>Each step is taken when at least half the vertices it adds bring new detail, and only then.</summary>
        [TestMethod]
        public void AutoResolution_TakesEveryStepThatMostlyAddsDetail()
        {
            foreach (Geometry geometry in new[] { Geometry.Projection, Geometry.Tetrahedron, Geometry.Cube, Geometry.Octahedron, Geometry.Dodecahedron, Geometry.Icosahedron })
            {
                int previous = World.MinResolution;
                for (int width = 1; width <= 40_000; width = width * 5 / 4 + 1)
                {
                    int level = World.AutoResolution(geometry, width);
                    long detail = World.MapDetail(width);
                    bool StepAddsDetail(int from)
                    {
                        long vertices = World.MeshSize(geometry, from).Vertices;
                        return detail - vertices >= (World.MeshSize(geometry, from + 1).Vertices - vertices) / 2;
                    }

                    string at = $"{geometry}, {width} px";
                    Assert.IsTrue(level >= World.MinResolution && level <= World.MaxExpectedResolution, at);
                    if (level > World.MinResolution)
                        Assert.IsTrue(StepAddsDetail(level - 1), at + ": the last step taken adds detail");
                    if (level < World.MaxExpectedResolution)
                        Assert.IsFalse(StepAddsDetail(level), at + ": the next step would mostly add memory");
                    Assert.IsGreaterThanOrEqualTo(previous, level, at + ": a more detailed map never gets a coarser mesh");
                    previous = level;
                }
            }
        }

        [TestMethod]
        public void AutoResolution_RejectsUnknownGeometry()
            => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => World.AutoResolution(Geometry.Unknown, 1024));

        [TestMethod]
        public void ApplyMaps_CanOnlyBeAppliedOnce()
        {
            World world = World.Create(Geometry.Tetrahedron, 1);
            world.ApplyMaps(Geoids.WGS84, (lon, lat) => 1, (lon, lat) => 0, (lon, lat, channel) => 0);

            // A second pass would read coordinates from vertices already moved onto the ellipsoid.
            InvalidOperationException e = Assert.ThrowsExactly<InvalidOperationException>(
                () => world.ApplyMaps(Geoids.WGS84, (lon, lat) => 1, (lon, lat) => 0, (lon, lat, channel) => 0));
            StringAssert.Contains(e.Message, "new world");
        }
    }
}
