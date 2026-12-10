using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Platosphere.Core.Model.Export
{
    /// <summary>
    /// A generated world as glTF 2.0, the format game engines and Blender import: one mesh with positions, normals,
    /// and either a texture (with texture coordinates) or vertex colours. It's converted on the way out to what glTF
    /// asks for: metres, +Y up (this app has +Z to the north), and triangles counter-clockwise seen from outside.
    /// </summary>
    public sealed class Gltf
    {
        /// <param name="positions">x, y, z triples, +Z to the north, in kilometres.</param>
        /// <param name="normals">Unit normals, one per position.</param>
        /// <param name="indices">Three per triangle, wound as <see cref="World.World"/> winds them (clockwise from outside).</param>
        public Gltf(string name, float[] positions, float[] normals, int[] indices)
        {
            ArgumentNullException.ThrowIfNull(positions);
            ArgumentNullException.ThrowIfNull(normals);
            ArgumentNullException.ThrowIfNull(indices);
            if (positions.Length % 3 != 0 || normals.Length != positions.Length || indices.Length % 3 != 0)
                throw new ArgumentException("The buffers don't make a mesh: three numbers a vertex, a normal for each, three indices a triangle.");
            Name = name ?? "World";
            Positions = positions;
            Normals = normals;
            Indices = indices;
        }

        /// <summary>The mesh's name, as written in the file.</summary>
        public string Name { get; }

        /// <summary>x, y, z per vertex.</summary>
        public float[] Positions { get; }

        /// <summary>A unit normal per vertex.</summary>
        public float[] Normals { get; }

        /// <summary>Three vertex indices per triangle.</summary>
        public int[] Indices { get; }

        /// <summary>r, g, b from 0 to 1 per vertex, as the map gives them (sRGB); or null, for a texture or none.</summary>
        public float[] Colors { get; set; }

        /// <summary>u, v per vertex for <see cref="TexturePng"/>: v = 0 at the top of the image, as glTF has it.</summary>
        public float[] TextureCoordinates { get; set; }

        /// <summary>The texture, as a PNG file's bytes; or null.</summary>
        public byte[] TexturePng { get; set; }

        /// <summary>Kilometres to glTF's metres.</summary>
        public const float Scale = 1000f;

        private bool HasTexture => TexturePng != null && TextureCoordinates != null;
        private bool HasColors => !HasTexture && Colors != null;
        private int VertexCount => Positions.Length / 3;

        /// <summary>Where each part lies in the binary buffer. Each starts on a 4-byte boundary.</summary>
        private (long Positions, long Normals, long Extra, long Indices, long Image, long Length) Layout(bool includeImage)
        {
            long positions = 0, normals = positions + 4L * Positions.Length, extra = normals + 4L * Normals.Length;
            long indices = extra + (HasTexture ? 4L * 2 * VertexCount : HasColors ? 4L * 3 * VertexCount : 0);
            long image = indices + 4L * Indices.Length;
            long length = image + (includeImage && HasTexture ? TexturePng.Length : 0);
            return (positions, normals, extra, indices, image, (length + 3) & ~3L);
        }

        /// <summary>Writes a .glb: the description and the data in one file.</summary>
        public void WriteGlb(Stream stream)
        {
            ArgumentNullException.ThrowIfNull(stream);
            var layout = Layout(includeImage: true);
            byte[] json = Pad(Encoding.UTF8.GetBytes(Json(binUri: null, imageUri: null)), 0x20);
            long total = 12 + 8 + json.Length + 8 + layout.Length;
            if (total > uint.MaxValue)
                throw new InvalidOperationException("The world is too large for a .glb file, which can't pass 4 GB. Export it as .gltf, or at a lower resolution.");

            byte[] word = new byte[4];
            void WriteUInt(uint value) { BinaryPrimitives.WriteUInt32LittleEndian(word, value); stream.Write(word); }
            WriteUInt(0x46546C67); // "glTF"
            WriteUInt(2);
            WriteUInt((uint)total);
            WriteUInt((uint)json.Length);
            WriteUInt(0x4E4F534A); // "JSON"
            stream.Write(json);
            WriteUInt((uint)layout.Length);
            WriteUInt(0x004E4942); // "BIN"
            WriteBinary(stream, includeImage: true);
        }

        /// <summary>
        /// Writes a .gltf: the description as JSON, which refers to the data and the texture as files beside it
        /// (<paramref name="binUri"/> and <paramref name="imageUri"/>, written to their own streams).
        /// </summary>
        /// <param name="image">Where the texture goes; unused if there's none.</param>
        public void WriteGltf(Stream json, string binUri, Stream bin, string imageUri, Stream image)
        {
            ArgumentNullException.ThrowIfNull(json);
            ArgumentNullException.ThrowIfNull(bin);
            WriteGltfJson(json, binUri, imageUri);
            WriteGltfBinary(bin);
            if (HasTexture)
                image?.Write(TexturePng);
        }

        /// <summary>A .gltf's JSON alone, referring to its data as <paramref name="binUri"/> and its texture as <paramref name="imageUri"/>.</summary>
        public void WriteGltfJson(Stream json, string binUri, string imageUri)
        {
            ArgumentNullException.ThrowIfNull(json);
            ArgumentNullException.ThrowIfNull(binUri);
            json.Write(Encoding.UTF8.GetBytes(Json(binUri, imageUri)));
        }

        /// <summary>A .gltf's data alone: the .bin file beside it.</summary>
        public void WriteGltfBinary(Stream bin)
        {
            ArgumentNullException.ThrowIfNull(bin);
            WriteBinary(bin, includeImage: false);
        }

        /// <summary>True if <see cref="WriteGltf"/> writes a texture file.</summary>
        public bool WritesImage => HasTexture;

        private static byte[] Pad(byte[] bytes, byte with)
        {
            int padded = (bytes.Length + 3) & ~3;
            if (padded == bytes.Length)
                return bytes;
            byte[] result = new byte[padded];
            bytes.CopyTo(result, 0);
            result.AsSpan(bytes.Length).Fill(with);
            return result;
        }

        private string Json(string binUri, string imageUri)
        {
            bool glb = binUri == null;
            var layout = Layout(includeImage: glb);
            // Bounds of the converted positions, which glTF requires.
            float[] min = { float.MaxValue, float.MaxValue, float.MaxValue }, max = { float.MinValue, float.MinValue, float.MinValue };
            for (int i = 0; i < Positions.Length; i += 3)
            {
                (float x, float y, float z) = Convert(Positions, i, Scale);
                min[0] = Math.Min(min[0], x); max[0] = Math.Max(max[0], x);
                min[1] = Math.Min(min[1], y); max[1] = Math.Max(max[1], y);
                min[2] = Math.Min(min[2], z); max[2] = Math.Max(max[2], z);
            }

            using MemoryStream output = new MemoryStream();
            using (Utf8JsonWriter w = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = !glb }))
            {
                w.WriteStartObject();
                w.WriteStartObject("asset");
                w.WriteString("version", "2.0");
                w.WriteString("generator", "Platosphere");
                w.WriteEndObject();
                w.WriteNumber("scene", 0);
                w.WriteStartArray("scenes");
                w.WriteStartObject(); w.WriteString("name", Name); w.WriteStartArray("nodes"); w.WriteNumberValue(0); w.WriteEndArray(); w.WriteEndObject();
                w.WriteEndArray();
                w.WriteStartArray("nodes");
                w.WriteStartObject(); w.WriteString("name", Name); w.WriteNumber("mesh", 0); w.WriteEndObject();
                w.WriteEndArray();

                // Accessors: 0 positions, 1 normals, 2 indices, 3 texture coordinates or colours.
                w.WriteStartArray("meshes");
                w.WriteStartObject();
                w.WriteString("name", Name);
                w.WriteStartArray("primitives");
                w.WriteStartObject();
                w.WriteStartObject("attributes");
                w.WriteNumber("POSITION", 0);
                w.WriteNumber("NORMAL", 1);
                if (HasTexture)
                    w.WriteNumber("TEXCOORD_0", 3);
                else if (HasColors)
                    w.WriteNumber("COLOR_0", 3);
                w.WriteEndObject();
                w.WriteNumber("indices", 2);
                w.WriteNumber("material", 0);
                w.WriteNumber("mode", 4); // Triangles.
                w.WriteEndObject();
                w.WriteEndArray();
                w.WriteEndObject();
                w.WriteEndArray();

                // Matte ground: no metal, fully rough. Without a texture, white, so the vertex colours show as they are.
                w.WriteStartArray("materials");
                w.WriteStartObject();
                w.WriteString("name", "Ground");
                w.WriteStartObject("pbrMetallicRoughness");
                if (HasTexture)
                {
                    w.WriteStartObject("baseColorTexture"); w.WriteNumber("index", 0); w.WriteEndObject();
                }
                w.WriteNumber("metallicFactor", 0);
                w.WriteNumber("roughnessFactor", 1);
                w.WriteEndObject();
                w.WriteEndObject();
                w.WriteEndArray();

                if (HasTexture)
                {
                    w.WriteStartArray("textures");
                    w.WriteStartObject(); w.WriteNumber("sampler", 0); w.WriteNumber("source", 0); w.WriteEndObject();
                    w.WriteEndArray();
                    // Linear filtering with mipmaps; the default wrapping repeats, which the seam's copies rely on (u past 1).
                    w.WriteStartArray("samplers");
                    w.WriteStartObject(); w.WriteNumber("magFilter", 9729); w.WriteNumber("minFilter", 9987); w.WriteEndObject();
                    w.WriteEndArray();
                    w.WriteStartArray("images");
                    w.WriteStartObject();
                    if (glb)
                    {
                        w.WriteNumber("bufferView", 4);
                        w.WriteString("mimeType", "image/png");
                    }
                    else
                        w.WriteString("uri", imageUri);
                    w.WriteEndObject();
                    w.WriteEndArray();
                }

                w.WriteStartArray("buffers");
                w.WriteStartObject();
                w.WriteNumber("byteLength", layout.Length);
                if (!glb)
                    w.WriteString("uri", binUri);
                w.WriteEndObject();
                w.WriteEndArray();

                w.WriteStartArray("bufferViews");
                void View(long offset, long length, int? target)
                {
                    w.WriteStartObject();
                    w.WriteNumber("buffer", 0);
                    w.WriteNumber("byteOffset", offset);
                    w.WriteNumber("byteLength", length);
                    if (target is int t)
                        w.WriteNumber("target", t);
                    w.WriteEndObject();
                }
                View(layout.Positions, layout.Normals - layout.Positions, 34962);
                View(layout.Normals, layout.Extra - layout.Normals, 34962);
                View(layout.Indices, layout.Image - layout.Indices, 34963);
                if (HasTexture || HasColors)
                    View(layout.Extra, layout.Indices - layout.Extra, 34962);
                if (glb && HasTexture) // View 4: with a texture there are always texture coordinates in view 3.
                    View(layout.Image, TexturePng.Length, null);
                w.WriteEndArray();

                w.WriteStartArray("accessors");
                void Accessor(int view, int componentType, long count, string type, float[] low = null, float[] high = null)
                {
                    w.WriteStartObject();
                    w.WriteNumber("bufferView", view);
                    w.WriteNumber("componentType", componentType);
                    w.WriteNumber("count", count);
                    w.WriteString("type", type);
                    if (low != null)
                    {
                        w.WriteStartArray("min"); foreach (float v in low) w.WriteNumberValue(v); w.WriteEndArray();
                        w.WriteStartArray("max"); foreach (float v in high) w.WriteNumberValue(v); w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                Accessor(0, 5126, VertexCount, "VEC3", min, max);
                Accessor(1, 5126, VertexCount, "VEC3");
                Accessor(2, 5125, Indices.Length, "SCALAR"); // Unsigned 32-bit.
                if (HasTexture)
                    Accessor(3, 5126, VertexCount, "VEC2");
                else if (HasColors)
                    Accessor(3, 5126, VertexCount, "VEC3");
                w.WriteEndArray();
                w.WriteEndObject();
            }
            return Encoding.UTF8.GetString(output.ToArray());
        }

        /// <summary>This app's x, y, z (north up the z axis) as glTF's: +Y up, still right-handed, so z becomes −y.</summary>
        private static (float X, float Y, float Z) Convert(float[] xyz, int i, float scale)
            => (xyz[i] * scale, xyz[i + 2] * scale, -xyz[i + 1] * scale);

        /// <summary>The binary buffer, written in pieces so a large world doesn't need it all in memory twice.</summary>
        private void WriteBinary(Stream stream, bool includeImage)
        {
            const int Chunk = 1 << 16;
            float[] floats = new float[Chunk * 3];

            void WriteTriples(float[] source, float scale)
            {
                for (int start = 0; start < source.Length; start += floats.Length)
                {
                    int count = Math.Min(floats.Length, source.Length - start);
                    for (int i = 0; i < count; i += 3)
                        (floats[i], floats[i + 1], floats[i + 2]) = Convert(source, start + i, scale);
                    WriteFloats(stream, floats.AsSpan(0, count));
                }
            }
            WriteTriples(Positions, Scale);
            WriteTriples(Normals, 1);
            if (HasTexture)
                WriteFloats(stream, TextureCoordinates);
            else if (HasColors)
            {
                // glTF's vertex colours are linear; the map's are sRGB.
                for (int start = 0; start < Colors.Length; start += floats.Length)
                {
                    int count = Math.Min(floats.Length, Colors.Length - start);
                    for (int i = 0; i < count; i++)
                        floats[i] = SrgbToLinear(Colors[start + i]);
                    WriteFloats(stream, floats.AsSpan(0, count));
                }
            }

            // Counter-clockwise from outside: B and C swap.
            uint[] indices = new uint[Chunk * 3];
            for (int start = 0; start < Indices.Length; start += indices.Length)
            {
                int count = Math.Min(indices.Length, Indices.Length - start);
                for (int i = 0; i < count; i += 3)
                    (indices[i], indices[i + 1], indices[i + 2]) = ((uint)Indices[start + i], (uint)Indices[start + i + 2], (uint)Indices[start + i + 1]);
                WriteLittleEndian(stream, MemoryMarshal.AsBytes(indices.AsSpan(0, count)));
            }

            long written = Layout(includeImage).Image;
            if (includeImage && HasTexture)
            {
                stream.Write(TexturePng);
                written += TexturePng.Length;
            }
            for (long end = Layout(includeImage).Length; written < end; written++)
                stream.WriteByte(0);
        }

        private static void WriteFloats(Stream stream, ReadOnlySpan<float> values) => WriteLittleEndian(stream, MemoryMarshal.AsBytes(values));

        private static void WriteLittleEndian(Stream stream, ReadOnlySpan<byte> bytes)
        {
            if (!BitConverter.IsLittleEndian)
                throw new PlatformNotSupportedException("glTF is little-endian; this writer expects a little-endian machine.");
            stream.Write(bytes);
        }

        internal static float SrgbToLinear(float c)
            => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }
}
