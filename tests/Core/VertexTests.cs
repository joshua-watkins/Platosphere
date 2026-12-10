using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;

namespace Platosphere.Core.Tests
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

        [TestMethod]
        public void Equality_IsByValue_AndHashAgrees()
        {
            Vertex a = new Vertex() { X = 1, Y = 2, Z = 3 };
            Vertex b = new Vertex() { X = 1, Y = 2, Z = 3 };
            Vertex c = new Vertex() { X = 1, Y = 2, Z = 3.0001f };

            Assert.IsTrue(a == b);
            Assert.IsTrue(a != c);
            Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        }

        [TestMethod]
        public void Equality_TreatsNegativeZeroAsZero()
        {
            // Midpoints and normalization can produce −0; it must still find the same dictionary entry.
            Vertex positive = new Vertex() { X = 0f, Y = 1, Z = 0f };
            Vertex negative = new Vertex() { X = -0f, Y = 1, Z = -0f };

            Assert.AreEqual(positive, negative);
            Assert.AreEqual(positive.GetHashCode(), negative.GetHashCode());
        }
    }
}
