using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model.Export;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class ExportTests
    {
        #region PNG

        /// <summary>Reads back a PNG this app wrote: its header, and its rows unfiltered.</summary>
        private static (int Width, int Height, int BitDepth, int ColourType, byte[] Pixels) ReadPng(byte[] png)
        {
            CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
            int width = 0, height = 0, bitDepth = 0, colourType = 0;
            MemoryStream idat = new MemoryStream();
            for (int at = 8; at < png.Length;)
            {
                int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
                string type = Encoding.ASCII.GetString(png, at + 4, 4);
                byte[] data = png[(at + 8)..(at + 8 + length)];
                uint crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at + 8 + length));
                Assert.AreEqual(PngWriter.Crc32.Update(PngWriter.Crc32.Update(0xFFFFFFFF, Encoding.ASCII.GetBytes(type)), data) ^ 0xFFFFFFFF, crc, type + " CRC");
                if (type == "IHDR")
                {
                    width = BinaryPrimitives.ReadInt32BigEndian(data);
                    height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(4));
                    (bitDepth, colourType) = (data[8], data[9]);
                }
                else if (type == "IDAT")
                    idat.Write(data);
                at += 12 + length;
            }
            idat.Position = 0;
            MemoryStream raw = new MemoryStream();
            new ZLibStream(idat, CompressionMode.Decompress).CopyTo(raw);
            byte[] filtered = raw.ToArray();
            int bpp = (colourType switch { 2 => 3, 6 => 4, _ => 1 }) * bitDepth / 8, stride = width * bpp;
            byte[] pixels = new byte[stride * height];
            for (int row = 0; row < height; row++)
            {
                int filter = filtered[row * (stride + 1)];
                for (int i = 0; i < stride; i++)
                {
                    int x = filtered[row * (stride + 1) + 1 + i];
                    int a = i >= bpp ? pixels[row * stride + i - bpp] : 0, b = row > 0 ? pixels[(row - 1) * stride + i] : 0;
                    int c = i >= bpp && row > 0 ? pixels[(row - 1) * stride + i - bpp] : 0;
                    int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                    int predicted = filter switch { 0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2, 4 => pa <= pb && pa <= pc ? a : pb <= pc ? b : c, _ => throw new AssertFailedException("filter") };
                    pixels[row * stride + i] = (byte)(x + predicted);
                }
            }
            return (width, height, bitDepth, colourType, pixels);
        }

        [TestMethod]
        public void Png_Grey16_ReadsBackItsValues()
        {
            ushort[] values = { 0, 1, 255, 256, 32768, 65535, 1234, 4321, 40000 };
            MemoryStream stream = new MemoryStream();
            PngWriter.WriteGrey16(stream, values, 3, 3);

            var png = ReadPng(stream.ToArray());
            Assert.AreEqual((3, 3, 16, 0), (png.Width, png.Height, png.BitDepth, png.ColourType));
            for (int i = 0; i < values.Length; i++)
                Assert.AreEqual(values[i], BinaryPrimitives.ReadUInt16BigEndian(png.Pixels.AsSpan(2 * i)));
        }

        [TestMethod]
        public void Png_Rgb_ComesFromBgra()
        {
            byte[] bgra = { 1, 2, 3, 255, 10, 20, 30, 255, 100, 110, 120, 0, 7, 8, 9, 255 };
            MemoryStream stream = new MemoryStream();
            PngWriter.WriteRgbFromBgra(stream, bgra, 2, 2);

            var png = ReadPng(stream.ToArray());
            Assert.AreEqual((2, 2, 8, 2), (png.Width, png.Height, png.BitDepth, png.ColourType));
            CollectionAssert.AreEqual(new byte[] { 3, 2, 1, 30, 20, 10, 120, 110, 100, 9, 8, 7 }, png.Pixels);
        }

        [TestMethod]
        public void PngRgba_KeepsTransparency()
        {
            byte[] bgra = { 1, 2, 3, 255, 10, 20, 30, 128, 100, 110, 120, 0, 7, 8, 9, 255 };
            MemoryStream stream = new MemoryStream();
            PngWriter.WriteRgbaFromBgra(stream, bgra, 2, 2);

            var png = ReadPng(stream.ToArray());
            Assert.AreEqual((2, 2, 8, 6), (png.Width, png.Height, png.BitDepth, png.ColourType));
            CollectionAssert.AreEqual(new byte[] { 3, 2, 1, 255, 30, 20, 10, 128, 120, 110, 100, 0, 9, 8, 7, 255 }, png.Pixels);
        }

        #endregion

        #region glTF

        private static World MappedWorld(int level = 2)
        {
            World world = World.Create(Geometry.Octahedron, level);
            // A raised northern hemisphere, on a sphere of 6000 km.
            world.ApplyMaps(Geoid.FromAxes(6000, 6000, 6000), (lon, lat) => lat > 0 ? 5 : 0, (lon, lat) => lat < 0 ? -3 : 0, (lon, lat, channel) => channel / 2f);
            return world;
        }

        private static Gltf GltfOf(World world, bool withColours = true)
            => new Gltf("Test", world.GetVertexBuffer(), world.GetNormals(), world.GetIndexBuffer()) { Colors = withColours ? world.GetColorBuffer() : null };

        [TestMethod]
        public void Glb_HasAValidHeaderAndChunks()
        {
            World world = MappedWorld();
            MemoryStream stream = new MemoryStream();
            GltfOf(world).WriteGlb(stream);
            byte[] glb = stream.ToArray();

            Assert.AreEqual(0x46546C67u, BinaryPrimitives.ReadUInt32LittleEndian(glb));
            Assert.AreEqual(2u, BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(4)));
            Assert.AreEqual((uint)glb.Length, BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(8)));
            int jsonLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(12));
            Assert.AreEqual(0, jsonLength % 4);
            Assert.AreEqual(0x4E4F534Au, BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(16)));
            int binAt = 20 + jsonLength;
            uint binLength = BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(binAt));
            Assert.AreEqual(0x004E4942u, BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(binAt + 4)));
            Assert.AreEqual(glb.Length, binAt + 8 + (int)binLength);

            using JsonDocument json = JsonDocument.Parse(glb.AsMemory(20, jsonLength));
            JsonElement root = json.RootElement;
            Assert.AreEqual("2.0", root.GetProperty("asset").GetProperty("version").GetString());
            Assert.AreEqual(binLength, root.GetProperty("buffers")[0].GetProperty("byteLength").GetUInt32());
            JsonElement attributes = root.GetProperty("meshes")[0].GetProperty("primitives")[0].GetProperty("attributes");
            Assert.IsTrue(attributes.TryGetProperty("COLOR_0", out _));
            int vertices = world.GetVertexBuffer().Length / 3;
            Assert.AreEqual(vertices, root.GetProperty("accessors")[0].GetProperty("count").GetInt32());
            Assert.AreEqual(world.GetIndexBuffer().Length, root.GetProperty("accessors")[2].GetProperty("count").GetInt32());

            // The north pole, 6005 km up +Z here, is 6 005 000 m up +Y in glTF.
            Assert.AreEqual(6_005_000, root.GetProperty("accessors")[0].GetProperty("max")[1].GetSingle(), 1);
            Assert.AreEqual(-5_997_000, root.GetProperty("accessors")[0].GetProperty("min")[1].GetSingle(), 1, "the south pole, 3 km deep: nearer the centre");
        }

        [TestMethod]
        public void Glb_TrianglesFaceOutwardCounterClockwise()
        {
            World world = MappedWorld();
            MemoryStream stream = new MemoryStream();
            GltfOf(world).WriteGlb(stream);
            byte[] glb = stream.ToArray();
            int jsonLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(12));
            using JsonDocument json = JsonDocument.Parse(glb.AsMemory(20, jsonLength));
            JsonElement views = json.RootElement.GetProperty("bufferViews");
            int bin = 20 + jsonLength + 8;
            int positionsAt = bin + views[0].GetProperty("byteOffset").GetInt32(), indicesAt = bin + views[2].GetProperty("byteOffset").GetInt32();
            int triangles = views[2].GetProperty("byteLength").GetInt32() / 12;

            Vector3 Position(uint i) => new Vector3(BitConverter.ToSingle(glb, positionsAt + (int)i * 12), BitConverter.ToSingle(glb, positionsAt + (int)i * 12 + 4), BitConverter.ToSingle(glb, positionsAt + (int)i * 12 + 8));
            for (int t = 0; t < triangles; t++)
            {
                uint a = BitConverter.ToUInt32(glb, indicesAt + 12 * t), b = BitConverter.ToUInt32(glb, indicesAt + 12 * t + 4), c = BitConverter.ToUInt32(glb, indicesAt + 12 * t + 8);
                Vector3 pa = Position(a), pb = Position(b), pc = Position(c);
                Assert.IsGreaterThan(0f, Vector3.Dot(Vector3.Cross(pb - pa, pc - pa), pa + pb + pc), "triangle " + t);
            }
        }

        [TestMethod]
        public void Gltf_RefersToItsBinAndImageFiles()
        {
            World world = MappedWorld();
            (float[] vertices, float[] coordinates, int[] indices) = world.GetTexturedBuffers();
            float[] normals = new float[vertices.Length];
            for (int i = 0; i < normals.Length; i += 3)
            {
                Vector3 n = Vector3.Normalize(new Vector3(vertices[i], vertices[i + 1], vertices[i + 2]));
                (normals[i], normals[i + 1], normals[i + 2]) = (n.X, n.Y, n.Z);
            }
            Gltf gltf = new Gltf("Textured", vertices, normals, indices) { TextureCoordinates = coordinates, TexturePng = new byte[] { 1, 2, 3, 4, 5 } };
            MemoryStream json = new MemoryStream(), bin = new MemoryStream(), image = new MemoryStream();

            gltf.WriteGltf(json, "Textured.bin", bin, "Textured.png", image);

            using JsonDocument document = JsonDocument.Parse(json.ToArray());
            JsonElement root = document.RootElement;
            Assert.AreEqual("Textured.bin", root.GetProperty("buffers")[0].GetProperty("uri").GetString());
            Assert.AreEqual(bin.Length, root.GetProperty("buffers")[0].GetProperty("byteLength").GetInt64());
            Assert.AreEqual("Textured.png", root.GetProperty("images")[0].GetProperty("uri").GetString());
            Assert.IsTrue(root.GetProperty("meshes")[0].GetProperty("primitives")[0].GetProperty("attributes").TryGetProperty("TEXCOORD_0", out _));
            Assert.AreEqual(5, image.Length);
            Assert.IsTrue(gltf.WritesImage);
        }

        [TestMethod]
        public void Normals_PointOutward()
        {
            World world = MappedWorld(3);
            float[] positions = world.GetVertexBuffer(), normals = world.GetNormals();
            for (int i = 0; i < positions.Length; i += 3)
            {
                Vector3 n = new Vector3(normals[i], normals[i + 1], normals[i + 2]);
                Assert.AreEqual(1, n.Length(), 1e-4);
                Assert.IsGreaterThan(0.5f, Vector3.Dot(n, Vector3.Normalize(new Vector3(positions[i], positions[i + 1], positions[i + 2]))));
            }
        }

        [TestMethod]
        public void SrgbToLinear_MatchesTheStandard()
        {
            Assert.AreEqual(0, Gltf.SrgbToLinear(0));
            Assert.AreEqual(1, Gltf.SrgbToLinear(1), 1e-6);
            Assert.AreEqual(0.2140, Gltf.SrgbToLinear(0.5f), 1e-3);
        }

        #endregion

        #region Unreal heightmap

        [TestMethod]
        public void Unreal_SeaLevelIsTheMiddle()
        {
            Assert.AreEqual(32768, UnrealHeightmap.ToValue(0, 9));
            Assert.AreEqual(65535, UnrealHeightmap.ToValue(9, 9));
            Assert.AreEqual(1, UnrealHeightmap.ToValue(-9, 9));
            Assert.AreEqual(0, UnrealHeightmap.ToValue(-20, 9), "beyond the range: clamped");
        }

        [TestMethod]
        public void Unreal_SamplesEveryVertexEndToEnd()
        {
            List<(float Lon, float Lat)> asked = new List<(float, float)>();
            ushort[] values = UnrealHeightmap.Sample((lon, lat) => { lock (asked) asked.Add((lon, lat)); return lat / 90f; }, 5, 3, 1);

            Assert.HasCount(15, values);
            Assert.AreEqual(65535, values[0], "the top row is the north pole");
            Assert.AreEqual(32768, values[5], "the middle row the equator");
            Assert.AreEqual(1, values[14], "the bottom row the south pole");
            CollectionAssert.IsSubsetOf(new[] { (-180f, 90f), (180f, 90f), (0f, 0f), (-180f, -90f) }, asked);
        }

        [TestMethod]
        public void Unreal_SizesAreWholeComponents_TwiceAsWideAsTall()
        {
            foreach ((int width, int height) in UnrealHeightmap.Sizes)
            {
                Assert.AreEqual(0, (width - 1) % 127);
                Assert.AreEqual(0, (height - 1) % 127);
                Assert.AreEqual(width - 1, 2 * (height - 1));
            }
        }

        [TestMethod]
        public void Unreal_RawIsLittleEndian_AndTheNotesGiveTheScale()
        {
            MemoryStream stream = new MemoryStream();
            UnrealHeightmap.WriteRaw(stream, new ushort[] { 0x1234, 0xABCD });
            CollectionAssert.AreEqual(new byte[] { 0x34, 0x12, 0xCD, 0xAB }, stream.ToArray());

            (double x, double z) = UnrealHeightmap.TrueScale(6378.137f, 2033, 8.848f);
            Assert.AreEqual(3456.25, z, 0.01, "±8848 m over ±256 m at 100%");
            Assert.AreEqual(2 * Math.PI * 6378137 * 100 / 2032, x, 1);
            StringAssert.Contains(UnrealHeightmap.Notes("Earth", 2033, 1017, 8.848f, 6378.137f), "Z: 3456.25");
        }

        #endregion

        #region Contours and SVG

        /// <summary>A world whose height is its z: contours are circles of latitude.</summary>
        private static (float[] Directions, float[] Elevations, int[] Indices) ZWorld(int level = 5)
        {
            World world = World.Create(Geometry.Icosahedron, level);
            float[] directions = world.GetDirections();
            float[] elevations = new float[directions.Length / 3];
            for (int i = 0; i < elevations.Length; i++)
                elevations[i] = directions[3 * i + 2];
            return (directions, elevations, world.GetIndexBuffer());
        }

        [TestMethod]
        public void Contours_OfAHeightThatIsZ_AreOneClosedCircleEach()
        {
            (float[] directions, float[] elevations, int[] indices) = ZWorld();
            foreach (float level in new[] { -0.7f, 0f, 0.5f })
            {
                List<GlobeLine> lines = Contours.Trace(directions, elevations, indices, level);
                Assert.HasCount(1, lines, "level " + level);
                Assert.IsTrue(lines[0].IsClosed);
                foreach (Vector3 p in lines[0].Points)
                {
                    Assert.AreEqual(1, p.Length(), 1e-5);
                    Assert.AreEqual(level, p.Z, 0.01, "on the circle");
                }
            }
        }

        [TestMethod]
        public void Contours_JoinWithoutGaps()
        {
            (float[] directions, float[] elevations, int[] indices) = ZWorld(4);
            GlobeLine line = Contours.Trace(directions, elevations, indices, 0.3f).Single();
            // The circle's points are no more than a mesh edge apart, all the way round.
            for (int i = 0; i < line.Points.Count; i++)
                Assert.IsLessThan(0.15f, Vector3.Distance(line.Points[i], line.Points[(i + 1) % line.Points.Count]));
        }

        [TestMethod]
        public void Levels_SkipSeaLevel_AndMarkEveryFifth()
        {
            List<(float Level, bool IsIndex)> levels = Contours.Levels(-1.2f, 2.6f, 0.5f);
            CollectionAssert.AreEqual(new[] { -1f, -0.5f, 0.5f, 1f, 1.5f, 2f, 2.5f }, levels.Select(l => l.Level).ToArray());
            CollectionAssert.AreEqual(new[] { 2.5f }, levels.Where(l => l.IsIndex).Select(l => l.Level).ToArray());
        }

        [TestMethod]
        public void WorldView_CutsALineCrossingTheDateLine()
        {
            static Vector3 At(float lon, float lat) => new Vector3(MathF.Cos(lat * MathF.PI / 180) * MathF.Cos(lon * MathF.PI / 180), MathF.Cos(lat * MathF.PI / 180) * MathF.Sin(lon * MathF.PI / 180), MathF.Sin(lat * MathF.PI / 180));
            GlobeLine line = new GlobeLine(new[] { At(170, 10), At(178, 10), At(-178, 10), At(-170, 10) }, IsClosed: false);

            var pieces = MapView.Create("Plate carrée", 0, 0).Project(line);

            Assert.HasCount(2, pieces);
            Assert.AreEqual(1, pieces[0].Points[^1].X, 1e-5, "the first piece runs to the right edge");
            Assert.AreEqual(-1, pieces[1].Points[0].X, 1e-5, "the second starts at the left");
            Assert.AreEqual(10 / 90f, pieces[0].Points[^1].Y, 1e-3);

            var centred = MapView.Create("Plate carrée", 180, 0).Project(line);
            Assert.HasCount(1, centred, "centred on 180°, the line is in the middle of the map");
        }

        [TestMethod]
        public void OrthographicView_HidesTheFarSide_AndCutsAtTheHorizon()
        {
            static Vector3 At(float lon) => new Vector3(MathF.Cos(lon * MathF.PI / 180), MathF.Sin(lon * MathF.PI / 180), 0);
            List<Vector3> equator = Enumerable.Range(0, 36).Select(i => At(i * 10)).ToList();

            var pieces = MapView.Create(MapView.OrthographicName, 0, 0).Project(new GlobeLine(equator, IsClosed: true));

            Assert.HasCount(1, pieces, "the near half of the equator, in one piece");
            Assert.IsFalse(pieces[0].IsClosed);
            Assert.AreEqual(-1, pieces[0].Points[0].X, 1e-4, "from the west horizon");
            Assert.AreEqual(1, pieces[0].Points[^1].X, 1e-4, "to the east horizon");
        }

        [TestMethod]
        public void Simplify_KeepsCornersAndDropsStraightRuns()
        {
            List<Vector2> points = Enumerable.Range(0, 11).Select(i => new Vector2(i, 0)).Concat(Enumerable.Range(1, 10).Select(i => new Vector2(10, i))).ToList();
            CollectionAssert.AreEqual(new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10) }, SvgMap.Simplify(points, 0.1f, closed: false));
        }

        [TestMethod]
        [DataRow("Plate carrée", 360, 180)]
        [DataRow("Mollweide", 360, 180)]
        [DataRow("Orthographic", 360, 360)]
        public void SvgMap_IsValidSvg_WithEachLayer(string projection, int width, int height)
        {
            (float[] directions, float[] elevations, int[] indices) = ZWorld(4);
            MemoryStream stream = new MemoryStream();

            SvgMap.Write(stream, "Z & co", new SvgMapOptions { Projection = projection, Width = width, ContourInterval = 0.25f }, directions, elevations, indices);

            XDocument svg = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
            XNamespace ns = "http://www.w3.org/2000/svg";
            Assert.AreEqual(width, (int)svg.Root.Attribute("width"));
            Assert.AreEqual(height, (int)svg.Root.Attribute("height"));
            Assert.AreEqual("Z & co", svg.Root.Element(ns + "title").Value);
            string[] ids = svg.Descendants().Select(e => (string)e.Attribute("id")).Where(id => id != null).ToArray();
            CollectionAssert.AreEquivalent(new[] { "ocean", "graticule", "depth-contours", "height-contours", "coastline", "outline" }, ids);
            Assert.AreNotEqual("", svg.Descendants().Single(e => (string)e.Attribute("id") == "coastline").Attribute("d").Value);
            // −0.75 to 0.75 every 0.25, sea level apart: 3 below and 3 above (not −1 and 1, the poles' single points).
            Assert.AreEqual(3, svg.Descendants(ns + "g").Single(e => (string)e.Attribute("id") == "depth-contours").Elements().Count());
            Assert.AreEqual(3, svg.Descendants(ns + "g").Single(e => (string)e.Attribute("id") == "height-contours").Elements().Count());
        }

        [TestMethod]
        public void SvgMap_PlateCarree_PutsTheCoastAtItsLatitude()
        {
            (float[] directions, float[] elevations, int[] indices) = ZWorld(5);
            for (int i = 0; i < elevations.Length; i++)
                elevations[i] -= 0.5f; // Sea level at z = 0.5: latitude 30°.
            MemoryStream stream = new MemoryStream();

            SvgMap.Write(stream, "Thirty", new SvgMapOptions { Width = 360, GraticuleSpacing = 0 }, directions, elevations, indices);

            XDocument svg = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
            string d = svg.Descendants().Single(e => (string)e.Attribute("id") == "coastline").Attribute("d").Value;
            float[] ys = d.Split(new[] { 'M', 'L', ' ', 'Z' }, StringSplitOptions.RemoveEmptyEntries).Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).Where((v, i) => i % 2 == 1).ToArray();
            foreach (float y in ys)
                Assert.AreEqual(60, y, 1.5, "30° N is a third of the way down");
        }

        #endregion
    }
}
