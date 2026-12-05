using System;
using System.Collections.Generic;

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
            // Each triangle splits into four at its edge midpoints (pushed out onto the sphere). Neighbouring
            // triangles compute the same midpoint for a shared edge, and AddVertex finds it, so none are duplicated.
            List<Face> faces = new List<Face>(Faces.Count * 4);
            foreach (Face face in Faces)
            {
                int ab = AddVertex(((VertexList[face.A] + VertexList[face.B]) / 2).Normalize());
                int bc = AddVertex(((VertexList[face.B] + VertexList[face.C]) / 2).Normalize());
                int ca = AddVertex(((VertexList[face.C] + VertexList[face.A]) / 2).Normalize());

                faces.Add(new Face() { A = face.A, B = ab, C = ca });
                faces.Add(new Face() { A = ab, B = face.B, C = bc });
                faces.Add(new Face() { A = ca, B = bc, C = face.C });
                faces.Add(new Face() { A = ab, B = bc, C = ca });
            }
            Faces.Clear();
            Faces.AddRange(faces);
        }
    }
}