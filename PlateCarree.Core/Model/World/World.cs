using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PlateCarree.Model.World
{
    public abstract class World
    {
        /// <summary>The resolution levels <see cref="Create"/> accepts.</summary>
        public const int MinResolution = 1, MaxResolution = 15;

        /// <summary>
        /// The levels that are normally useful. Below, worlds look coarse; above, generating is slow and needs a
        /// lot of memory. They're allowed, but the app warns about them.
        /// </summary>
        public const int MinExpectedResolution = 5, MaxExpectedResolution = 11;

        /// <summary>
        /// The most triangles a mesh can have: its index buffer is one array of 3 ints per triangle, and a .NET
        /// array holds at most <see cref="Array.MaxLength"/> elements.
        /// </summary>
        public const long MaxTriangles = 0x7FFFFFC7 / 3; // Array.MaxLength, which isn't a constant.

        public static bool IsExpectedResolution(int resolutionLevel)
            => resolutionLevel >= MinExpectedResolution && resolutionLevel <= MaxExpectedResolution;

        /// <summary>
        /// The exact size of the mesh <see cref="Create"/> would build, without building it. Each level has four
        /// times the triangles of the one before, starting from the solid's own triangles (a cube's 6 squares
        /// make 24, a dodecahedron's 12 pentagons 60), so the same level is much larger for some geometries.
        /// </summary>
        public static (long Vertices, long Triangles) MeshSize(Geometry geometry, int resolutionLevel)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(resolutionLevel);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(resolutionLevel, 30);

            long triangles;
            if (geometry == Geometry.Projection)
            {
                // ProjectionWorld(level): 2^(level+1) longitudes by 2^level + 1 latitudes, two triangles per cell.
                long longitudes = 2L << resolutionLevel, innerRings = (1L << resolutionLevel) - 1;
                triangles = 2 * longitudes * innerRings;
            }
            else
            {
                long baseTriangles = PlatonicSolids.Create(geometry).Faces.Sum(face => face.Length == 3 ? 1 : face.Length);
                triangles = baseTriangles << (2 * resolutionLevel);
            }

            // A closed triangulated sphere: V − E + F = 2 with E = 3F/2.
            return (triangles / 2 + 2, triangles);
        }

        /// <summary>
        /// Why <see cref="Create"/> would refuse this level, or null if it can build it: the level is outside
        /// <see cref="MinResolution"/> to <see cref="MaxResolution"/>, or the mesh would be too large to build.
        /// </summary>
        public static string GetResolutionError(Geometry geometry, int resolutionLevel)
        {
            if (geometry is Geometry.Unknown || !Enum.IsDefined(geometry))
                return "Unrecognized geometry.";
            if (resolutionLevel < MinResolution || resolutionLevel > MaxResolution)
                return string.Create(CultureInfo.InvariantCulture,
                    $"Resolution must be from {MinResolution} to {MaxResolution}.");

            long triangles = MeshSize(geometry, resolutionLevel).Triangles;
            if (triangles > MaxTriangles)
                return string.Create(CultureInfo.InvariantCulture,
                    $"At resolution {resolutionLevel}, the {geometry.ToString().ToLowerInvariant()} would have {triangles:N0} triangles; a mesh can have at most {MaxTriangles:N0}.");
            return null;
        }

        /// <summary>
        /// How many distinct points a map <paramref name="mapWidth"/> pixels wide can describe on the globe. Its width
        /// spans 360° at the equator, so a pixel there is 2π / width radians across; the sphere's 4π steradians hold
        /// width² / π pixels of that size. (Plate carrée maps have more pixels than that, but the extra ones are
        /// near the poles, where they're stretched across the same ground.)
        /// </summary>
        public static long MapDetail(int mapWidth)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(mapWidth);
            return (long)Math.Round((double)mapWidth * mapWidth / Math.PI);
        }

        /// <summary>
        /// The resolution that shows all the detail a map <paramref name="mapWidth"/> pixels wide holds, without
        /// steps that only add memory. Each step multiplies the vertices by about four; it's taken when at least half
        /// of the vertices it adds bring new detail (see <see cref="MapDetail"/>), and not when most of them would
        /// only sample between the map's pixels. Kept within <see cref="MinResolution"/> to
        /// <see cref="MaxExpectedResolution"/>, so it never picks a size the app warns about as slow.
        /// </summary>
        public static int AutoResolution(Geometry geometry, int mapWidth)
        {
            if (geometry is Geometry.Unknown || !Enum.IsDefined(geometry))
                throw new ArgumentOutOfRangeException(nameof(geometry), geometry, "Unrecognized geometry.");
            long detail = MapDetail(mapWidth);

            int level = MinResolution;
            while (level < MaxExpectedResolution)
            {
                long vertices = MeshSize(geometry, level).Vertices, added = MeshSize(geometry, level + 1).Vertices - vertices;
                if (detail - vertices < added / 2)
                    break;
                level++;
            }
            return level;
        }

        /// <summary>
        /// An unmapped world on the unit sphere. <paramref name="resolutionLevel"/> sets the mesh density; see
        /// <see cref="MeshSize"/> for what each level gives.
        /// </summary>
        public static World Create(Geometry geometry, int resolutionLevel)
        {
            if (geometry is Geometry.Unknown || !Enum.IsDefined(geometry))
                throw new ArgumentOutOfRangeException(nameof(geometry), geometry, "Unrecognized geometry.");
            // Checked before anything is allocated, so an impossible size fails at once with a clear message.
            if (GetResolutionError(geometry, resolutionLevel) is string error)
                throw new ArgumentOutOfRangeException(nameof(resolutionLevel), resolutionLevel, error);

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

        private bool mapsApplied;

        /// <summary>
        /// Moves each vertex onto the geoid, raised by topography and lowered by bathymetry, and colours it from
        /// the vegetation map. The pickers take longitude and latitude in degrees. CPU-bound: run it off the UI thread.
        /// </summary>
        /// <remarks>
        /// Each vertex's longitude and latitude come from its direction from the origin, which is exact for the mesh
        /// as built: centred on the origin and never rotated (the view's tilt is applied only when drawing). Once
        /// maps are applied, the vertices sit on the ellipsoid at their elevation, where the direction no longer
        /// gives the same coordinate, so maps can be applied only once. Create a new world to apply others.
        /// </remarks>
        /// <exception cref="InvalidOperationException">Maps have already been applied to this world.</exception>
        public void ApplyMaps(Geoid geoid, Func<float, float, float> topoPicker, Func<float, float, float> bathPicker, Func<float, float, int, float> vegiPicker)
        {
            if (mapsApplied)
                throw new InvalidOperationException("Maps have already been applied to this world. Create a new world to apply others.");
            mapsApplied = true;

            // The map is only for finding shared vertices while the mesh is built; positions change from here on.
            VertexMap.Clear();
            Colors.Clear();
            Colors.Capacity = VertexList.Count;
            for (int i = 0; i < VertexList.Count; i++)
            {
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

        /// <summary>
        /// Writes the mesh as a Wavefront OBJ file, with vertex colours (if mapped) as extra "v" values.
        /// Coordinates are as generated: Z points to the north pole, and units are the geoid's (km for WGS84).
        /// </summary>
        public void ExportObj(Stream stream)
        {
            using Wavefront.WavefrontObjectWriter writer = new Wavefront.WavefrontObjectWriter(stream, leaveOpen: true);
            writer.WriteComment(string.Create(CultureInfo.InvariantCulture, $"PlateCarree world: {Geometry}, {VertexList.Count} vertices, {Faces.Count} faces. +Z is north."));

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
