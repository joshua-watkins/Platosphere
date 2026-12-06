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
