using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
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
        [DataRow(Geometry.Tetrahedron, 4)]
        [DataRow(Geometry.Cube, 24)] // Six squares, each fanned into four triangles.
        [DataRow(Geometry.Octahedron, 8)]
        [DataRow(Geometry.Dodecahedron, 60)] // Twelve pentagons, each fanned into five.
        [DataRow(Geometry.Icosahedron, 20)]
        [DataRow(Geometry.StackedTetrahedron, 6)]
        public void CreatePreview_IsTheSolidBeforeSubdivision(Geometry geometry, int triangles)
        {
            World preview = World.CreatePreview(geometry);

            Assert.AreEqual(geometry, preview.Geometry);
            Assert.AreEqual(triangles * 3, preview.GetIndexBuffer().Length);
            Assert.AreEqual(World.MeshSize(geometry, 0).Vertices * 3, preview.GetVertexBuffer().Length);
        }

        [TestMethod]
        public void CreatePreview_OfProjection_IsACoarseGrid()
        {
            World preview = World.CreatePreview(Geometry.Projection);

            Assert.AreEqual(Geometry.Projection, preview.Geometry);
            Assert.AreEqual(World.MeshSize(Geometry.Projection, World.PreviewProjectionResolution).Triangles * 3, preview.GetIndexBuffer().Length);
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
            foreach (Geometry geometry in new[] { Geometry.Projection, Geometry.Tetrahedron, Geometry.Cube, Geometry.Octahedron, Geometry.Dodecahedron, Geometry.Icosahedron, Geometry.StackedTetrahedron })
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

        public static IEnumerable<object[]> AllGeometries()
            => new[] { Geometry.Projection, Geometry.Tetrahedron, Geometry.Cube, Geometry.Octahedron, Geometry.Dodecahedron, Geometry.Icosahedron, Geometry.StackedTetrahedron }
                .Select(geometry => new object[] { geometry });

        /// <summary>The longitude and latitude of a direction, in degrees.</summary>
        private static (float Longitude, float Latitude) CoordinateOf(float x, float y, float z)
        {
            float length = MathF.Sqrt(x * x + y * y + z * z);
            return (MathF.Atan2(y, x) * 180f / MathF.PI, MathF.Asin(z / length) * 180f / MathF.PI);
        }

        [TestMethod]
        [DynamicData(nameof(AllGeometries))]
        public void TexturedBuffers_NoTriangleSpansTheSeam_AndEveryCoordinateIsTheVertexsOwn(Geometry geometry)
        {
            World world = World.Create(geometry, 3);
            float[] original = world.GetVertexBuffer();
            int[] originalIndices = world.GetIndexBuffer();

            (float[] vertices, float[] uv, int[] indices) = world.GetTexturedBuffers();

            Assert.AreEqual(vertices.Length / 3, uv.Length / 2);
            Assert.HasCount(originalIndices.Length, indices);
            CollectionAssert.AreEqual(original, vertices[..original.Length], "the world's own vertices come first, unchanged");
            int seamCopies = 0;
            for (int t = 0; t < indices.Length; t += 3)
            {
                float min = float.MaxValue, max = float.MinValue;
                for (int k = 0; k < 3; k++)
                {
                    int i = indices[t + k];
                    Assert.AreEqual(original[3 * originalIndices[t + k]], vertices[3 * i], "a copy is at its vertex's position");
                    Assert.AreEqual(original[3 * originalIndices[t + k] + 2], vertices[3 * i + 2]);
                    (float longitude, float latitude) = CoordinateOf(vertices[3 * i], vertices[3 * i + 1], vertices[3 * i + 2]);
                    float u = uv[2 * i], v = uv[2 * i + 1];
                    Assert.AreEqual((90 - latitude) / 180, v, 1e-4f, "v follows latitude");
                    if (MathF.Abs(latitude) < 89.99f)
                    {
                        // u may be past 1 (the sampler wraps), but it's always the vertex's own longitude.
                        float wrapped = u - MathF.Floor(u);
                        float expected = (longitude + 180) / 360;
                        Assert.IsTrue(MathF.Abs(wrapped - expected) < 1e-4f || MathF.Abs(MathF.Abs(wrapped - expected) - 1) < 1e-4f,
                            $"u {u} at longitude {longitude}");
                    }
                    if (u > 1)
                        seamCopies++;
                    min = MathF.Min(min, u);
                    max = MathF.Max(max, u);
                }
                if (!ContainsAPole(vertices, indices[t], indices[t + 1], indices[t + 2]))
                    Assert.IsLessThanOrEqualTo(0.5f, max - min, "a triangle never stretches back across the map");
            }
            Assert.IsGreaterThan(0, seamCopies, "some triangles cross the date line and use copies past u = 1");
        }

        /// <summary>
        /// True if the triangle has a pole strictly inside it (a tetrahedron's south pole is the middle of a face,
        /// never a vertex). Such a triangle surrounds every longitude, so no texture coordinates can be right for it.
        /// </summary>
        private static bool ContainsAPole(float[] v, int a, int b, int c)
        {
            if (MathF.Sign(v[3 * a + 2]) != MathF.Sign(v[3 * b + 2]) || MathF.Sign(v[3 * b + 2]) != MathF.Sign(v[3 * c + 2]))
                return false;
            // Is the Z axis (0, 0) inside the triangle seen from above?
            float Side(int p, int q) => v[3 * p] * v[3 * q + 1] - v[3 * p + 1] * v[3 * q];
            float ab = Side(a, b), bc = Side(b, c), ca = Side(c, a);
            return (ab > 0 && bc > 0 && ca > 0) || (ab < 0 && bc < 0 && ca < 0);
        }

        [TestMethod]
        [DynamicData(nameof(AllGeometries))]
        public void TexturedBuffers_EachTriangleGetsItsOwnPole(Geometry geometry)
        {
            World world = World.Create(geometry, 3);
            (float[] vertices, float[] uv, int[] indices) = world.GetTexturedBuffers();

            int poleCorners = 0;
            HashSet<float> poleUs = new HashSet<float>();
            for (int t = 0; t < indices.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int pole = indices[t + k];
                    if (MathF.Abs(MathF.Abs(vertices[3 * pole + 2]) - 1) > 1e-6f)
                        continue;
                    poleCorners++;
                    int a = indices[t + (k + 1) % 3], b = indices[t + (k + 2) % 3];
                    Assert.AreEqual((uv[2 * a] + uv[2 * b]) / 2, uv[2 * pole], 1e-6f, "the pole sits at the middle of its triangle's edge");
                    poleUs.Add(uv[2 * pole]);
                }

            // Every solid used here has a vertex at each pole except the tetrahedron and dodecahedron, which have
            // one at the north pole at most; all have triangles touching some pole once subdivided, or none at all.
            if (poleCorners > 0)
                Assert.IsGreaterThan(1, poleUs.Count, "the pole's copies spread across the map's top or bottom row");
        }

        [TestMethod]
        public void TexturedBuffers_AfterMapsAreApplied_KeepTheCoordinatesTheMapsUsed()
        {
            World world = World.Create(Geometry.Octahedron, 2);
            (_, float[] before, _) = world.GetTexturedBuffers();
            world.ApplyMaps(Geoids.WGS84, (lon, lat) => lat > 0 ? 8 : 0, (lon, lat) => 0, (lon, lat, channel) => 1);

            (float[] vertices, float[] after, _) = world.GetTexturedBuffers();

            CollectionAssert.AreEqual(before, after, "the vertices moved, but they're at the same place on the map");
            CollectionAssert.AreEqual(world.GetVertexBuffer(), vertices[..world.GetVertexBuffer().Length]);
        }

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
