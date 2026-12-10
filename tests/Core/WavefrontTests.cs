using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model.Export;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class WavefrontTests
    {
        private static string Write(Action<WavefrontObjectWriter> write)
        {
            using MemoryStream stream = new MemoryStream();
            using (WavefrontObjectWriter writer = new WavefrontObjectWriter(stream, leaveOpen: true))
                write(writer);
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        [TestMethod]
        public void Writer_UsesInvariantCultureWhateverTheCurrentCulture()
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                // German uses ',' as the decimal separator.
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                string text = Write(w =>
                {
                    w.WriteGeometricVertex(1.5f, -0.25f, 1000.125f);
                    w.WriteTextureCoordinates(0.5f, 0.75f);
                    w.WriteFaceElement(1, 2, -1);
                });

                Assert.AreEqual("v 1.5 -0.25 1000.125\nvt 0.5 0.75\nf 1 2 -1\n", text);
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [TestMethod]
        public void Writer_FormatsEachStatement()
        {
            string text = Write(w =>
            {
                w.WriteComment("two\nlines");
                w.WriteGeometricVertex(1, 2, 3, 0.5f);
                w.WriteColoredVertex(1, 2, 3, 0.25f, 0.5f, 1);
                w.WriteParameterSpaceVertex(0.5f);
                w.WriteTextureCoordinates(0.5f);
                w.WriteVertexNormal(0, 0, 1);
                w.WriteFaceElement(1, 2, 3, 4, 5, 6);
                w.WriteFaceElement(1, 2, 3, 4, 5, 6, isTextureNotNormal: false);
                w.WriteFaceElement(1, 2, 3, 4, 5, 6, 7, 8, 9);
                w.WriteLineElement(1, 2, 3);
            });

            Assert.AreEqual(
                "# two\n# lines\n" +
                "v 1 2 3 0.5\n" +
                "v 1 2 3 0.25 0.5 1\n" +
                "vp 0.5\n" +
                "vt 0.5\n" +
                "vn 0 0 1\n" +
                "f 1/4 2/5 3/6\n" +
                "f 1//4 2//5 3//6\n" +
                "f 1/4/7 2/5/8 3/6/9\n" +
                "l 1 2 3\n", text);
        }

        [TestMethod]
        public void Writer_FloatsRoundTrip()
        {
            float value = 6378.1372f;
            string text = Write(w => w.WriteGeometricVertex(value, MathF.PI, 1e-7f));

            float[] parsed = text.Trim().Split(' ').Skip(1).Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            CollectionAssert.AreEqual(new[] { value, MathF.PI, 1e-7f }, parsed);
        }

        [TestMethod]
        public void ExportObj_WritesEveryVertexAndFace()
        {
            World world = World.Create(Geometry.Icosahedron, 1);
            string[] lines = Export(world);

            Assert.AreEqual(world.GetVertexBuffer().Count() / 3, lines.Count(l => l.StartsWith("v ", StringComparison.Ordinal)));
            Assert.AreEqual(world.GetIndexBuffer().Count() / 3, lines.Count(l => l.StartsWith("f ", StringComparison.Ordinal)));
            Assert.IsTrue(lines.Where(l => l.StartsWith("v ", StringComparison.Ordinal)).All(l => l.Split(' ').Length == 4), "no colours before mapping");
        }

        [TestMethod]
        public void ExportObj_IncludesColoursOnceMapped()
        {
            World world = World.Create(Geometry.Tetrahedron, 1);
            world.ApplyMaps(Geoids.UnitSphere, (lon, lat) => 0, (lon, lat) => 0, (lon, lat, channel) => 0.5f);

            string[] vertexLines = Export(world).Where(l => l.StartsWith("v ", StringComparison.Ordinal)).ToArray();

            Assert.IsTrue(vertexLines.All(l => l.EndsWith(" 0.5 0.5 0.5", StringComparison.Ordinal)));
        }

        /// <summary>OBJ faces are 1-based and counter-clockwise seen from outside, so their normals point outward.</summary>
        [TestMethod]
        public void ExportObj_FacesAreOneBasedAndFaceOutward()
        {
            string[] lines = Export(World.Create(Geometry.Cube, 1));
            Vector3[] v = lines.Where(l => l.StartsWith("v ", StringComparison.Ordinal)).Select(l =>
            {
                float[] p = l.Split(' ').Skip(1).Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                return new Vector3(p[0], p[1], p[2]);
            }).ToArray();

            foreach (string line in lines.Where(l => l.StartsWith("f ", StringComparison.Ordinal)))
            {
                int[] f = line.Split(' ').Skip(1).Select(int.Parse).ToArray();
                Assert.IsTrue(f.All(i => i >= 1 && i <= v.Length), line);
                Vector3 a = v[f[0] - 1], b = v[f[1] - 1], c = v[f[2] - 1];
                Assert.IsGreaterThan(0f, Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c), line);
            }
        }

        private static string[] Export(World world)
        {
            using MemoryStream stream = new MemoryStream();
            world.ExportObj(stream);
            return Encoding.UTF8.GetString(stream.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
