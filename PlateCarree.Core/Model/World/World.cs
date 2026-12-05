using System;
using System.Collections.Generic;
using System.Threading.Tasks;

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

        protected Geometry Geometry { get; set; } = Geometry.Unknown;
        protected Geoid Geoid { get; private set; } = Geoids.UnitSphere;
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

        public async Task ApplyMaps(Geoid geoid, Func<float, float, float> topoPicker, Func<float, float, float> bathPicker, Func<float, float, int, float> vegiPicker)
        {
            Colors.Clear();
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
                Vertex position = ellipsoid + elevation;

                VertexMap.Remove(VertexList[i]);
                VertexList[i] = position;
                VertexMap.Add(VertexList[i], i);

                Colors.Add(new Vertex()
                {
                    X = vegiPicker(longitude, latitude, 2),
                    Y = vegiPicker(longitude, latitude, 1),
                    Z = vegiPicker(longitude, latitude, 0)
                });
            }
            Geoid = geoid;
        }

        public IEnumerable<float> GetVertexBuffer()
        {
            for (int i = 0; i < VertexList.Count; i++)
            {
                yield return VertexList[i].X;
                yield return VertexList[i].Y;
                yield return VertexList[i].Z;
            }
        }

        public IEnumerable<float> GetColorBuffer()
        {
            for (int i = 0; i < Colors.Count; i++)
            {
                yield return Colors[i].X;
                yield return Colors[i].Y;
                yield return Colors[i].Z;
            }
        }

        public IEnumerable<int> GetIndexBuffer()
        {
            for (int i = 0; i < Faces.Count; i++)
            {
                yield return Faces[i].A;
                yield return Faces[i].B;
                yield return Faces[i].C;
            }
        }
    }
}