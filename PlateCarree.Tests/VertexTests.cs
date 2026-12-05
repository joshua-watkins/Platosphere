using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model;

namespace PlateCarree.Tests
{
    [TestClass]
    public class VertexTests
    {
        [TestMethod]
        public void Normalize_ProducesUnitLength()
        {
            Vertex v = new Vertex() { X = 3, Y = 4, Z = 12 }.Normalize();

            Assert.AreEqual(1f, MathF.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z), 1e-6f);
            Assert.AreEqual(3f / 13f, v.X, 1e-6f);
        }

        [TestMethod]
        public void Operators_AreComponentWise()
        {
            Vertex a = new Vertex() { X = 1, Y = 2, Z = 3 };
            Vertex b = new Vertex() { X = 4, Y = 5, Z = 6 };

            Assert.AreEqual(new Vertex() { X = 5, Y = 7, Z = 9 }, a + b);
            Assert.AreEqual(new Vertex() { X = 2, Y = 4, Z = 6 }, a * 2);
            Assert.AreEqual(new Vertex() { X = 0.5f, Y = 1, Z = 1.5f }, a / 2);
        }
    }
}
