using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model.World;

namespace PlateCarree.Tests
{
    [TestClass]
    public class PlatonicSolidWorldTests
    {
        [TestMethod]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(3)]
        public void Tetrahedron_SubdivisionCountsFollowEuler(int resolution)
        {
            World world = new PlatonicSolidWorld(resolution, Geometry.Tetrahedron);

            int faces = world.GetIndexBuffer().Count() / 3;
            int vertices = world.GetVertexBuffer().Count() / 3;

            Assert.AreEqual(4 * (int)Math.Pow(4, resolution), faces);
            // A closed triangulated sphere has V = F / 2 + 2.
            Assert.AreEqual(faces / 2 + 2, vertices);
        }

        [TestMethod]
        public void Tetrahedron_VerticesLieOnUnitSphere()
        {
            World world = new PlatonicSolidWorld(2, Geometry.Tetrahedron);
            float[] v = world.GetVertexBuffer().ToArray();

            for (int i = 0; i < v.Length; i += 3)
                Assert.AreEqual(1f, MathF.Sqrt(v[i] * v[i] + v[i + 1] * v[i + 1] + v[i + 2] * v[i + 2]), 1e-5f);
        }

        [TestMethod]
        public void Tetrahedron_IndicesAreInRange()
        {
            World world = new PlatonicSolidWorld(2, Geometry.Tetrahedron);
            int vertexCount = world.GetVertexBuffer().Count() / 3;

            Assert.IsTrue(world.GetIndexBuffer().All(i => i >= 0 && i < vertexCount));
        }
    }
}
