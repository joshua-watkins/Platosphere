using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PlateCarree.Model.World
{
    public abstract class World
    {
        public static World FromMaps(Geometry geometry, float[,] topography, float[,] bathymetry, byte[,,] vegetation, Geoid geoid)
        {
            World world;
            switch (geometry)
            {
                case Geometry.Unknown:
                case Geometry.Projection:
                    world = new ProjectionWorld(topography.GetLength(0), topography.GetLength(1));
                    break;
                case Geometry.Tetrahedron:
                case Geometry.Cube:
                case Geometry.Octahedron:
                case Geometry.Dodecahedron:
                case Geometry.Icosahedron:
                    int resolution = (int)Math.Round(Math.Log(topography.GetLength(0) * topography.GetLength(1)) / Math.Log(4)) - 1;
                    world = new PlatonicSolidWorld(resolution, geometry);
                    break;
                default:
                    throw new NotSupportedException("Unrecognized Geometry.");
            }
            world.ApplyMaps(topography, bathymetry, vegetation, geoid);
            return world;
        }

        protected Geometry Geometry { get; set; } = Geometry.Unknown;
        protected Geoid Geoid { get; private set; } = Geoids.UnitSphere;
        protected Dictionary<Vertex, int> VertexMap { get; } = new Dictionary<Vertex, int>();
        protected List<Vertex> VertexList { get; } = new List<Vertex>();
        protected List<Face> Faces { get; } = new List<Face>();
        protected List<Vertex> Colors { get; } = new List<Vertex>();

        public void ApplyMaps(float[,] topography, float[,] bathymetry, byte[,,] vegetation, Geoid geoid)
        {
            Colors.Clear();
            for (int i = 0; i < VertexList.Count; i++)
            {
                // TODO: if the current model is transformed, unwind the transform (hopefully on the fly).
                // ASSUMPTION (for now): the vertices are on a sphere.

                Vertex normal = VertexList[i].Normalize();
                float longitude, latitude;
                longitude = MathF.Atan2(normal.Y, normal.X);
                latitude = MathF.Asin(normal.Z);

                int x, y; // ASSUMPTION: topo, bath and veg all have the same dimensions.
                x = (int)Math.Round((longitude + Math.PI) / (2 * Math.PI) * (topography.GetLength(0) - 1));
                y = (int)Math.Round((1 - (latitude + Math.PI / 2) / Math.PI) * (topography.GetLength(1) - 1));

                Vertex ellipsoid = new Vertex()
                {
                    X = geoid.A * MathF.Cos(latitude) * MathF.Cos(longitude),
                    Y = geoid.B * MathF.Cos(latitude) * MathF.Sin(longitude),
                    Z = geoid.C * MathF.Sin(latitude)
                };
                // Surface normal is the gradient of x²/A² + y²/B² + z²/C².
                normal = new Vertex()
                {
                    X = ellipsoid.X / (geoid.A * geoid.A),
                    Y = ellipsoid.Y / (geoid.B * geoid.B),
                    Z = ellipsoid.Z / (geoid.C * geoid.C)
                }.Normalize();
                Vertex elevation = normal * (topography[x, y] - bathymetry[x, y]);
                Vertex position = ellipsoid + elevation;

                VertexMap.Remove(VertexList[i]);
                VertexList[i] = position;
                VertexMap.Add(VertexList[i], i);

                Colors.Add(new Vertex()
                {
                    X = vegetation[x, y, 0] / 255f,
                    Y = vegetation[x, y, 1] / 255f,
                    Z = vegetation[x, y, 2] / 255f
                });
            }
            Geoid = geoid;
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