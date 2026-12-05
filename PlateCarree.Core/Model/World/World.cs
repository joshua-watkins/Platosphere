using System;
using System.Collections.Generic;
using System.IO;

namespace PlateCarree.Model.World
{
    public abstract class World
    {
        /// <summary>
        /// An unmapped world on the unit sphere. <paramref name="resolutionLevel"/> sets the mesh density;
        /// every geometry has about 2·4^level vertices at a given level.
        /// </summary>
        public static World Create(Geometry geometry, int resolutionLevel)
        {
            return geometry switch
            {
                Geometry.Projection => new ProjectionWorld(resolutionLevel),
                Geometry.Tetrahedron or Geometry.Cube or Geometry.Octahedron or Geometry.Dodecahedron or Geometry.Icosahedron
                    => new PlatonicSolidWorld(resolutionLevel, geometry),
                _ => throw new ArgumentOutOfRangeException(nameof(geometry), geometry, "Unrecognized geometry.")
            };
        }

        public Geometry Geometry { get; protected set; } = Geometry.Unknown;
        public Geoid Geoid { get; private set; } = Geoids.UnitSphere;
        protected Dictionary<Vertex, int> VertexMap { get; } = new Dictionary<Vertex, int>();
        protected List<Vertex> VertexList { get; } = new List<Vertex>();
        protected List<Face> Faces { get; } = new List<Face>();
        protected List<Vertex> Colors { get; } = new List<Vertex>();

        /// <summary>Adds a vertex, or finds the existing one at the same position. Returns its index.</summary>
        protected int AddVertex(Vertex vertex)
        {
            if (!VertexMap.TryGetValue(vertex, out int i))
            {
                i = VertexList.Count;
                VertexMap.Add(vertex, i);
                VertexList.Add(vertex);
            }
            return i;
        }

        /// <summary>
        /// Adds a triangle of a mesh around the origin, wound the way the renderer draws as front-facing:
        /// (B − A) × (C − A) points towards the origin. The order of <paramref name="b"/> and
        /// <paramref name="c"/> is swapped if needed.
        /// </summary>
        protected void AddTriangle(int a, int b, int c)
        {
            Vertex va = VertexList[a], vb = VertexList[b], vc = VertexList[c];
            float nx = (vb.Y - va.Y) * (vc.Z - va.Z) - (vb.Z - va.Z) * (vc.Y - va.Y);
            float ny = (vb.Z - va.Z) * (vc.X - va.X) - (vb.X - va.X) * (vc.Z - va.Z);
            float nz = (vb.X - va.X) * (vc.Y - va.Y) - (vb.Y - va.Y) * (vc.X - va.X);
            bool pointsOutward = nx * (va.X + vb.X + vc.X) + ny * (va.Y + vb.Y + vc.Y) + nz * (va.Z + vb.Z + vc.Z) > 0;

            Faces.Add(pointsOutward ? new Face() { A = a, B = c, C = b } : new Face() { A = a, B = b, C = c });
        }

        /// <summary>
        /// Moves each vertex onto the geoid, raised by topography and lowered by bathymetry, and colours it from
        /// the vegetation map. The pickers take longitude and latitude in degrees. CPU-bound: run it off the UI thread.
        /// </summary>
        public void ApplyMaps(Geoid geoid, Func<float, float, float> topoPicker, Func<float, float, float> bathPicker, Func<float, float, int, float> vegiPicker)
        {
            // The map is only for finding shared vertices while the mesh is built; positions change from here on.
            VertexMap.Clear();
            Colors.Clear();
            Colors.Capacity = VertexList.Count;
            for (int i = 0; i < VertexList.Count; i++)
            {
                // TODO: if the current model is transformed, unwind the transform (hopefully on the fly).
                // ASSUMPTION (for now): the vertices are on a sphere.

                Vertex normal = VertexList[i].Normalize();
                // Trig uses radians; the pickers take degrees. Clamp to guard against float error (Asin of 1.0000001 is NaN).
                float longitudeRad = MathF.Atan2(normal.Y, normal.X);
                float latitudeRad = MathF.Asin(MathF.Max(-1f, MathF.Min(1f, normal.Z)));
                float longitude = MathF.Max(-180f, MathF.Min(180f, longitudeRad * 180f / MathF.PI));
                float latitude = MathF.Max(-90f, MathF.Min(90f, latitudeRad * 180f / MathF.PI));

                Vertex ellipsoid = new Vertex()
                {
                    X = geoid.A * MathF.Cos(latitudeRad) * MathF.Cos(longitudeRad),
                    Y = geoid.B * MathF.Cos(latitudeRad) * MathF.Sin(longitudeRad),
                    Z = geoid.C * MathF.Sin(latitudeRad)
                };
                // Surface normal is the gradient of x²/A² + y²/B² + z²/C².
                normal = new Vertex()
                {
                    X = ellipsoid.X / (geoid.A * geoid.A),
                    Y = ellipsoid.Y / (geoid.B * geoid.B),
                    Z = ellipsoid.Z / (geoid.C * geoid.C)
                }.Normalize();
                // bathPicker returns signed depth (negative below sea level), so it is added, not subtracted.
                Vertex elevation = normal * (topoPicker(longitude, latitude) + bathPicker(longitude, latitude));
                VertexList[i] = ellipsoid + elevation;

                Colors.Add(new Vertex()
                {
                    X = vegiPicker(longitude, latitude, 2),
                    Y = vegiPicker(longitude, latitude, 1),
                    Z = vegiPicker(longitude, latitude, 0)
                });
            }
            Geoid = geoid;
        }

        // Binary format: magic, version, geometry, geoid axes, then counted vertex, colour and face arrays.
        // BinaryWriter is always little-endian, so files are portable between x64 and ARM64.
        private const uint SerializationMagic = 0x44574350; // "PCWD" read as little-endian ASCII.
        private const int SerializationVersion = 1;

        /// <summary>Writes the mesh, its colours, geometry and geoid to <paramref name="stream"/>.</summary>
        public void Serialize(Stream stream)
        {
            using BinaryWriter writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            writer.Write(SerializationMagic);
            writer.Write(SerializationVersion);
            writer.Write((int)Geometry);
            writer.Write(Geoid.A);
            writer.Write(Geoid.B);
            writer.Write(Geoid.C);

            writer.Write(VertexList.Count);
            foreach (Vertex v in VertexList)
            {
                writer.Write(v.X);
                writer.Write(v.Y);
                writer.Write(v.Z);
            }
            writer.Write(Colors.Count);
            foreach (Vertex c in Colors)
            {
                writer.Write(c.X);
                writer.Write(c.Y);
                writer.Write(c.Z);
            }
            writer.Write(Faces.Count);
            foreach (Face f in Faces)
            {
                writer.Write(f.A);
                writer.Write(f.B);
                writer.Write(f.C);
            }
        }

        /// <summary>Reads a world written by <see cref="Serialize"/>.</summary>
        /// <exception cref="InvalidDataException">The data is not a serialized world, or is corrupt.</exception>
        public static World Deserialize(Stream stream)
        {
            using BinaryReader reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            try
            {
                if (reader.ReadUInt32() != SerializationMagic)
                    throw new InvalidDataException("Not a serialized world.");
                int version = reader.ReadInt32();
                if (version != SerializationVersion)
                    throw new InvalidDataException($"Unsupported world format version {version}.");

                Geometry geometry = (Geometry)reader.ReadInt32();
                World world = geometry switch
                {
                    Geometry.Projection => new ProjectionWorld(),
                    Geometry.Tetrahedron or Geometry.Cube or Geometry.Octahedron or Geometry.Dodecahedron or Geometry.Icosahedron
                        => new PlatonicSolidWorld(),
                    _ => throw new InvalidDataException($"Unrecognized geometry {(int)geometry}.")
                };
                world.Geometry = geometry;
                world.Geoid = Geoid.FromAxes(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

                int vertexCount = ReadCount(reader, 3 * sizeof(float));
                world.VertexList.Capacity = vertexCount;
                for (int i = 0; i < vertexCount; i++)
                {
                    Vertex v = new Vertex() { X = reader.ReadSingle(), Y = reader.ReadSingle(), Z = reader.ReadSingle() };
                    world.VertexList.Add(v);
                }

                int colorCount = ReadCount(reader, 3 * sizeof(float));
                if (colorCount != 0 && colorCount != vertexCount)
                    throw new InvalidDataException("Colour count doesn't match vertex count.");
                world.Colors.Capacity = colorCount;
                for (int i = 0; i < colorCount; i++)
                    world.Colors.Add(new Vertex() { X = reader.ReadSingle(), Y = reader.ReadSingle(), Z = reader.ReadSingle() });

                int faceCount = ReadCount(reader, 3 * sizeof(int));
                world.Faces.Capacity = faceCount;
                for (int i = 0; i < faceCount; i++)
                {
                    Face f = new Face() { A = reader.ReadInt32(), B = reader.ReadInt32(), C = reader.ReadInt32() };
                    if ((uint)f.A >= (uint)vertexCount || (uint)f.B >= (uint)vertexCount || (uint)f.C >= (uint)vertexCount)
                        throw new InvalidDataException($"Face {i} refers to a vertex that doesn't exist.");
                    world.Faces.Add(f);
                }
                return world;
            }
            catch (EndOfStreamException e)
            {
                throw new InvalidDataException("The world data is truncated.", e);
            }
        }

        /// <summary>Reads an element count, rejecting values the rest of the stream can't hold.</summary>
        private static int ReadCount(BinaryReader reader, int elementSize)
        {
            int count = reader.ReadInt32();
            Stream s = reader.BaseStream;
            if (count < 0 || (s.CanSeek && (long)count * elementSize > s.Length - s.Position))
                throw new InvalidDataException("The world data is truncated or corrupt.");
            return count;
        }

        public byte[] ToSerializedData()
        {
            using MemoryStream stream = new MemoryStream();
            Serialize(stream);
            return stream.ToArray();
        }

        public static World FromSerializedData(byte[] data)
        {
            using MemoryStream stream = new MemoryStream(data, writable: false);
            return Deserialize(stream);
        }

        /// <summary>
        /// Writes the mesh as a Wavefront OBJ file, with vertex colours (if mapped) as extra "v" values.
        /// Coordinates are as generated: Z points to the north pole, and units are the geoid's (km for WGS84).
        /// </summary>
        public void ExportObj(Stream stream)
        {
            using Wavefront.WavefrontObjectWriter writer = new Wavefront.WavefrontObjectWriter(stream, leaveOpen: true);
            writer.WriteComment($"PlateCarree world: {Geometry}, {VertexList.Count} vertices, {Faces.Count} faces. +Z is north.");

            bool hasColors = Colors.Count == VertexList.Count;
            for (int i = 0; i < VertexList.Count; i++)
            {
                Vertex v = VertexList[i];
                if (hasColors)
                    writer.WriteColoredVertex(v.X, v.Y, v.Z, Colors[i].X, Colors[i].Y, Colors[i].Z);
                else
                    writer.WriteGeometricVertex(v.X, v.Y, v.Z);
            }

            // OBJ indices are 1-based, and OBJ viewers treat counter-clockwise faces (seen from outside) as
            // front-facing: the opposite of this mesh's winding, so B and C swap.
            foreach (Face f in Faces)
                writer.WriteFaceElement(f.A + 1, f.C + 1, f.B + 1);
        }

        /// <summary>Vertex positions as x, y, z triples, ready for a vertex buffer.</summary>
        public float[] GetVertexBuffer() => Flatten(VertexList);

        /// <summary>Vertex colours as r, g, b triples (empty until maps are applied).</summary>
        public float[] GetColorBuffer() => Flatten(Colors);

        /// <summary>Triangle vertex indices, three per face.</summary>
        public int[] GetIndexBuffer()
        {
            int[] buffer = new int[Faces.Count * 3];
            for (int i = 0; i < Faces.Count; i++)
            {
                buffer[3 * i] = Faces[i].A;
                buffer[3 * i + 1] = Faces[i].B;
                buffer[3 * i + 2] = Faces[i].C;
            }
            return buffer;
        }

        private static float[] Flatten(List<Vertex> vertices)
        {
            float[] buffer = new float[vertices.Count * 3];
            for (int i = 0; i < vertices.Count; i++)
            {
                buffer[3 * i] = vertices[i].X;
                buffer[3 * i + 1] = vertices[i].Y;
                buffer[3 * i + 2] = vertices[i].Z;
            }
            return buffer;
        }
    }
}