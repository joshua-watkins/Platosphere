using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model.World;

namespace PlateCarree.Tests
{
    [TestClass]
    public class SerializationTests
    {
        [TestMethod]
        [DataRow(Geometry.Tetrahedron)]
        [DataRow(Geometry.Icosahedron)]
        [DataRow(Geometry.Projection)]
        public void RoundTrip_PreservesUnmappedWorld(Geometry geometry)
        {
            World original = World.Create(geometry, 2);

            World copy = World.FromSerializedData(original.ToSerializedData());

            AssertSameWorld(original, copy);
        }

        [TestMethod]
        public async Task RoundTrip_PreservesMappedWorld()
        {
            World original = World.Create(Geometry.Cube, 2);
            await original.ApplyMaps(Geoids.WGS84,
                (lon, lat) => (lon + 180) / 360,
                (lon, lat) => -lat / 90,
                (lon, lat, channel) => channel / 2f);

            World copy = World.FromSerializedData(original.ToSerializedData());

            AssertSameWorld(original, copy);
            Assert.AreEqual(Geoids.WGS84, copy.Geoid);
            CollectionAssert.AreEqual(original.GetColorBuffer().ToArray(), copy.GetColorBuffer().ToArray());
        }

        [TestMethod]
        public void Serialize_StartsWithMagicAndVersion()
        {
            byte[] data = World.Create(Geometry.Tetrahedron, 0).ToSerializedData();

            CollectionAssert.AreEqual("PCWD"u8.ToArray(), data.Take(4).ToArray());
            Assert.AreEqual(1, BitConverter.ToInt32(data, 4));
        }

        [TestMethod]
        public void Deserialize_RejectsOtherData()
        {
            Assert.ThrowsExactly<InvalidDataException>(() => World.FromSerializedData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
            Assert.ThrowsExactly<InvalidDataException>(() => World.FromSerializedData(Array.Empty<byte>()));
        }

        [TestMethod]
        public void Deserialize_RejectsUnknownVersion()
        {
            byte[] data = World.Create(Geometry.Tetrahedron, 0).ToSerializedData();
            BitConverter.GetBytes(99).CopyTo(data, 4);

            Assert.ThrowsExactly<InvalidDataException>(() => World.FromSerializedData(data));
        }

        [TestMethod]
        public void Deserialize_RejectsTruncatedData()
        {
            byte[] data = World.Create(Geometry.Tetrahedron, 1).ToSerializedData();

            // Cut at several points, including inside the header and inside each array.
            foreach (int length in new[] { 6, 20, data.Length / 3, data.Length / 2, data.Length - 1 })
                Assert.ThrowsExactly<InvalidDataException>(() => World.FromSerializedData(data[..length]), $"length {length}");
        }

        [TestMethod]
        public void Deserialize_RejectsFaceIndexOutOfRange()
        {
            byte[] data = World.Create(Geometry.Tetrahedron, 0).ToSerializedData();
            // The last int is the third index of the last face.
            BitConverter.GetBytes(1000).CopyTo(data, data.Length - sizeof(int));

            Assert.ThrowsExactly<InvalidDataException>(() => World.FromSerializedData(data));
        }

        [TestMethod]
        public void Deserialize_ReadsFromStreamPosition()
        {
            World original = World.Create(Geometry.Octahedron, 1);
            using MemoryStream stream = new MemoryStream();
            stream.WriteByte(42);
            original.Serialize(stream);
            stream.WriteByte(43);

            stream.Position = 1;
            World copy = World.Deserialize(stream);

            AssertSameWorld(original, copy);
            Assert.AreEqual(43, stream.ReadByte(), "the stream is left just after the world");
        }

        private static void AssertSameWorld(World expected, World actual)
        {
            Assert.AreEqual(expected.Geometry, actual.Geometry);
            Assert.AreEqual(expected.GetType(), actual.GetType());
            CollectionAssert.AreEqual(expected.GetVertexBuffer().ToArray(), actual.GetVertexBuffer().ToArray());
            CollectionAssert.AreEqual(expected.GetIndexBuffer().ToArray(), actual.GetIndexBuffer().ToArray());
        }
    }
}
