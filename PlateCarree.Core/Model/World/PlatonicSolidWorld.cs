using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PlateCarree.Model.World
{
    public class PlatonicSolidWorld : World
    {
        /// <summary>An empty world, filled in by <see cref="World.Deserialize"/>.</summary>
        internal PlatonicSolidWorld()
        {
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
    }
}