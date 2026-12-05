using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PlateCarree.Model.World
{
    public class PlatonicSolidWorld : World
    {
        public static PlatonicSolidWorld FromSerializedData(byte[] data)
        {
            return Task.Run(() => FromSerializedDataAsync(data)).Result;
        }

        public async static Task<PlatonicSolidWorld> FromSerializedDataAsync(byte[] data)
        {
            int vertexCount = BitConverter.ToInt32(data, 0);
            int offset = sizeof(int) + vertexCount * sizeof(float) * 3 + sizeof(int);
            int faceCount = BitConverter.ToInt32(data, offset - sizeof(int));
            PlatonicSolidWorld tetrahedron = new PlatonicSolidWorld(Geometry.Tetrahedron);
            //tetrahedron.VertexMap.EnsureCapacity(vertexCount); // Removed from .NET Core?
            tetrahedron.VertexList.Capacity = vertexCount;
            tetrahedron.Faces.Capacity = faceCount;

            Task copyVertices = Task.Run(() =>
            {
                for (int i = 0; i < vertexCount; i++)
                {
                    tetrahedron.VertexList[i] = new Vertex()
                    {
                        X = BitConverter.ToSingle(data, i * sizeof(float) * 3 + 0 * sizeof(float)),
                        Y = BitConverter.ToSingle(data, i * sizeof(float) * 3 + 1 * sizeof(float)),
                        Z = BitConverter.ToSingle(data, i * sizeof(float) * 3 + 2 * sizeof(float))
                    };
                    tetrahedron.VertexMap.Add(tetrahedron.VertexList[i], i);
                }
            });
            Task copyIndices = Task.Run(() =>
            {
                for (int i = 0; i < faceCount; i++)
                    tetrahedron.Faces[i] = new Face()
                    {
                        A = BitConverter.ToInt32(data, offset + i * sizeof(int) * 3 + 0 * sizeof(int)),
                        B = BitConverter.ToInt32(data, offset + i * sizeof(int) * 3 + 1 * sizeof(int)),
                        C = BitConverter.ToInt32(data, offset + i * sizeof(int) * 3 + 2 * sizeof(int))
                    };
            });

            await copyVertices;
            await copyIndices;

            // TODO: set geoid, geometry

            return tetrahedron;
        }

        /// <summary>
        /// Builds the base solid: its vertices on the unit sphere and its faces as triangles.
        /// Square and pentagonal faces are split into a fan around a new centre vertex,
        /// which gives more even triangles than splitting along diagonals.
        /// </summary>
        public PlatonicSolidWorld(Geometry geometry)
        {
            Geometry = geometry;

            (System.Numerics.Vector3[] vertices, int[][] polygons) = PlatonicSolids.Create(geometry);

            int[] index = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                index[i] = AddVertex(new Vertex() { X = vertices[i].X, Y = vertices[i].Y, Z = vertices[i].Z });

            foreach (int[] polygon in polygons)
            {
                if (polygon.Length == 3)
                {
                    AddTriangle(index[polygon[0]], index[polygon[1]], index[polygon[2]]);
                    continue;
                }

                Vertex centre = new Vertex();
                foreach (int i in polygon)
                    centre += VertexList[index[i]];
                int centreIndex = AddVertex(centre.Normalize());

                for (int i = 0; i < polygon.Length; i++)
                    AddTriangle(centreIndex, index[polygon[i]], index[polygon[(i + 1) % polygon.Length]]);
            }
        }

        private int AddVertex(Vertex vertex)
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
        /// Adds a triangle wound like the original tetrahedron's faces, which the renderer draws as front-facing:
        /// (B − A) × (C − A) points into the sphere.
        /// </summary>
        private void AddTriangle(int a, int b, int c)
        {
            Vertex va = VertexList[a], vb = VertexList[b], vc = VertexList[c];
            float nx = (vb.Y - va.Y) * (vc.Z - va.Z) - (vb.Z - va.Z) * (vc.Y - va.Y);
            float ny = (vb.Z - va.Z) * (vc.X - va.X) - (vb.X - va.X) * (vc.Z - va.Z);
            float nz = (vb.X - va.X) * (vc.Y - va.Y) - (vb.Y - va.Y) * (vc.X - va.X);
            bool pointsOutward = nx * (va.X + vb.X + vc.X) + ny * (va.Y + vb.Y + vc.Y) + nz * (va.Z + vb.Z + vc.Z) > 0;

            Faces.Add(pointsOutward ? new Face() { A = a, B = c, C = b } : new Face() { A = a, B = b, C = c });
        }

        public PlatonicSolidWorld(int resolutionLevel, Geometry geometry) : this(geometry)
        {
            for (int i = 0; i < resolutionLevel; i++)
                IncreaseResolution();
        }

        private void IncreaseResolution()
        {
            List<Face> faces = new List<Face>();
            foreach (Face face in Faces)
            {
                Vertex AB, BC, CA;
                AB = new Vertex()
                {
                    X = (VertexList[face.A].X + VertexList[face.B].X) / 2,
                    Y = (VertexList[face.A].Y + VertexList[face.B].Y) / 2,
                    Z = (VertexList[face.A].Z + VertexList[face.B].Z) / 2
                }.Normalize();
                if (!VertexMap.ContainsKey(AB))
                {
                    VertexMap.Add(AB, VertexMap.Count);
                    VertexList.Add(AB);
                }
                BC = new Vertex()
                {
                    X = (VertexList[face.B].X + VertexList[face.C].X) / 2,
                    Y = (VertexList[face.B].Y + VertexList[face.C].Y) / 2,
                    Z = (VertexList[face.B].Z + VertexList[face.C].Z) / 2
                }.Normalize();
                if (!VertexMap.ContainsKey(BC))
                {
                    VertexMap.Add(BC, VertexMap.Count);
                    VertexList.Add(BC);
                }
                CA = new Vertex()
                {
                    X = (VertexList[face.C].X + VertexList[face.A].X) / 2,
                    Y = (VertexList[face.C].Y + VertexList[face.A].Y) / 2,
                    Z = (VertexList[face.C].Z + VertexList[face.A].Z) / 2
                }.Normalize();
                if (!VertexMap.ContainsKey(CA))
                {
                    VertexMap.Add(CA, VertexMap.Count);
                    VertexList.Add(CA);
                }

                faces.Add(new Face()
                {
                    A = face.A,
                    B = VertexMap[AB],
                    C = VertexMap[CA]
                });
                faces.Add(new Face()
                {
                    A = VertexMap[AB],
                    B = face.B,
                    C = VertexMap[BC]
                });
                faces.Add(new Face()
                {
                    A = VertexMap[CA],
                    B = VertexMap[BC],
                    C = face.C
                });
                faces.Add(new Face()
                {
                    A = VertexMap[AB],
                    B = VertexMap[BC],
                    C = VertexMap[CA]
                });
            }
            Faces.Clear();
            Faces.AddRange(faces);
        }

        public byte[] ToSerializedData()
        {
            return Task.Run(() => ToSerializedDataAsync()).Result;
        }

        public async Task<byte[]> ToSerializedDataAsync()
        {
            byte[] data = new byte[sizeof(int) + VertexList.Count * sizeof(float) * 3 + sizeof(int) + Faces.Count * sizeof(int) * 3];
            Task copyVertices = Task.Run(() =>
            {
                BitConverter.GetBytes(VertexList.Count).CopyTo(data, 0);
                for (int i = 0; i < VertexList.Count; i++)
                {
                    BitConverter.GetBytes(VertexList[i].X).CopyTo(data, i * sizeof(float) * 3 + 0 * sizeof(float));
                    BitConverter.GetBytes(VertexList[i].Y).CopyTo(data, i * sizeof(float) * 3 + 1 * sizeof(float));
                    BitConverter.GetBytes(VertexList[i].Z).CopyTo(data, i * sizeof(float) * 3 + 2 * sizeof(float));
                }
            });

            int offset = sizeof(int) + VertexList.Count * sizeof(float) * 3 + sizeof(int);
            Task copyIndices = Task.Run(() =>
            {
                BitConverter.GetBytes(Faces.Count).CopyTo(data, offset - sizeof(int));
                for (int i = 0; i < Faces.Count; i++)
                {
                    BitConverter.GetBytes(Faces[i].A).CopyTo(data, offset + i * sizeof(int) * 3 + 0 * sizeof(int));
                    BitConverter.GetBytes(Faces[i].B).CopyTo(data, offset + i * sizeof(int) * 3 + 1 * sizeof(int));
                    BitConverter.GetBytes(Faces[i].C).CopyTo(data, offset + i * sizeof(int) * 3 + 2 * sizeof(int));
                }
            });

            await copyVertices;
            await copyIndices;

            return data;
        }
    }
}