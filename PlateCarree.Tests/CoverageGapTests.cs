using System;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model;
using PlateCarree.Model.Projection;
using PlateCarree.Model.World;
using Wavefront;

namespace PlateCarree.Tests
{
    /// <summary>Behaviour the other test classes didn't reach, found by measuring coverage.</summary>
    [TestClass]
    public class CoverageGapTests
    {
        [TestMethod]
        public void Vertex_EqualsObject()
        {
            Vertex a = new Vertex() { X = 1, Y = 2, Z = 3 };
            Assert.IsTrue(a.Equals((object)new Vertex() { X = 1, Y = 2, Z = 3 }));
            Assert.IsFalse(a.Equals((object)new Vertex() { X = 1, Y = 2, Z = 4 }));
            Assert.IsFalse(a.Equals("not a vertex"));
            Assert.IsFalse(a.Equals(null));
        }

        [TestMethod]
        public void Projections_RejectImageYOutOfRange()
        {
            foreach (Projection projection in new Projection[] { Projections.PlateCarree, Projections.Sinusoidal, Projections.Hammer, Projections.Mollweide })
            {
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => projection.ImageToCoord(0, 1.5f, out _, out _), projection.GetType().Name);
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => projection.ImageToCoord(0, float.NaN, out _, out _), projection.GetType().Name);
            }
        }

        [TestMethod]
        public void Sinusoidal_ContainsIsFalseAboveAndBelowTheMap()
        {
            Assert.IsFalse(Projections.Sinusoidal.Contains(0, 1.01f));
            Assert.IsFalse(Projections.Sinusoidal.Contains(0, -1.01f));
            Assert.IsFalse(Projections.Sinusoidal.Contains(0, float.NaN));
        }

        [TestMethod]
        public void Deserialize_RejectsAColourCountThatDoesntMatch()
        {
            // Header: magic, version, geometry, geoid (3 floats); then the vertex count (offset 24), vertices, and
            // the colour count, which must be 0 or the vertex count.
            byte[] data = World.Create(Geometry.Tetrahedron, 1).ToSerializedData();
            int vertexCount = BitConverter.ToInt32(data, 24);
            int colourCountOffset = 28 + vertexCount * 12;
            BitConverter.GetBytes(1).CopyTo(data, colourCountOffset);

            InvalidDataException e = Assert.ThrowsExactly<InvalidDataException>(() => World.FromSerializedData(data));
            StringAssert.Contains(e.Message, "Colour count");
        }

        [TestMethod]
        public void Deserialize_RejectsAnUnknownGeometry()
        {
            byte[] data = World.Create(Geometry.Tetrahedron, 1).ToSerializedData();
            BitConverter.GetBytes(99).CopyTo(data, 8);

            Assert.ThrowsExactly<InvalidDataException>(() => World.FromSerializedData(data));
        }

        [TestMethod]
        public void Writer_RemainingStatements()
        {
            using MemoryStream stream = new MemoryStream();
            using (WavefrontObjectWriter writer = new WavefrontObjectWriter(stream))
            {
                writer.WriteParameterSpaceVertex(0.5f, 0.25f);
                writer.WriteParameterSpaceVertex(0.5f, 0.25f, 2);
                writer.WriteTextureCoordinates(0.5f, 0.25f, 1);
            }

            // The single-argument constructor closes the stream with the writer.
            Assert.IsFalse(stream.CanWrite);
            Assert.AreEqual("vp 0.5 0.25\nvp 0.5 0.25 2\nvt 0.5 0.25 1\n", Encoding.UTF8.GetString(stream.ToArray()));
        }

        [TestMethod]
        public void Writer_LineNeedsTwoVertices()
        {
            using WavefrontObjectWriter writer = new WavefrontObjectWriter(new MemoryStream());
            Assert.ThrowsExactly<ArgumentException>(() => writer.WriteLineElement(1));
            Assert.ThrowsExactly<ArgumentException>(() => writer.WriteLineElement());
        }
    }
}
