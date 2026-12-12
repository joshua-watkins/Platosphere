using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Platosphere.Core.Model.World
{
    /// <summary>
    /// A world's mesh: a solid (or the latitude-longitude grid) subdivided into triangles, then placed on an
    /// ellipsoid at each vertex's height and coloured. Make one with <see cref="Create"/>, or, with its heights,
    /// with <see cref="WorldGenerator"/>.
    /// </summary>
    public abstract class World
    {
        /// <summary>Only Core's own solids are worlds.</summary>
        private protected World()
        {
        }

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

        internal static bool IsExpectedResolution(int resolutionLevel)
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
                Geometry.Tetrahedron or Geometry.Cube or Geometry.Octahedron or Geometry.Dodecahedron or Geometry.Icosahedron or Geometry.StackedTetrahedron
                    => new PlatonicSolidWorld(resolutionLevel, geometry),
                _ => throw new ArgumentOutOfRangeException(nameof(geometry), geometry, "Unrecognized geometry.")
            };
        }

        /// <summary>The resolution <see cref="CreatePreview"/> uses for the Projection grid.</summary>
        public const int PreviewProjectionResolution = 2;

        /// <summary>
        /// The geometry before any subdivision, to show which one is chosen: a Platonic solid as it is (squares and
        /// pentagons fanned into triangles around their centre), or a coarse Projection grid. Unmapped, on the unit
        /// sphere.
        /// </summary>
        public static World CreatePreview(Geometry geometry) => geometry switch
        {
            Geometry.Projection => new ProjectionWorld(PreviewProjectionResolution),
            Geometry.Tetrahedron or Geometry.Cube or Geometry.Octahedron or Geometry.Dodecahedron or Geometry.Icosahedron or Geometry.StackedTetrahedron
                => new PlatonicSolidWorld(geometry),
            _ => throw new ArgumentOutOfRangeException(nameof(geometry), geometry, "Unrecognized geometry.")
        };

        /// <summary>What the mesh was subdivided from.</summary>
        public Geometry Geometry { get; private protected set; } = Geometry.Unknown;

        /// <summary>The ellipsoid the vertices were placed on, once heights are applied; a unit sphere until then.</summary>
        public Geoid Geoid { get; private set; } = Geoids.UnitSphere;
        private protected Dictionary<Vertex, int> VertexMap { get; } = new Dictionary<Vertex, int>();
        private protected List<Vertex> VertexList { get; } = new List<Vertex>();
        private protected List<Face> Faces { get; } = new List<Face>();
        private protected List<Vertex> Colors { get; } = new List<Vertex>();

        /// <summary>Adds a vertex, or finds the existing one at the same position. Returns its index.</summary>
        private protected int AddVertex(Vertex vertex)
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
        private protected void AddTriangle(int a, int b, int c)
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
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled; the world can't be used.</exception>
        public void ApplyMaps(Geoid geoid, Func<float, float, float> topoPicker, Func<float, float, float> bathPicker, Func<float, float, int, float> vegiPicker,
            CancellationToken cancellationToken = default)
            // bathPicker returns signed depth (negative below sea level), so it is added, not subtracted.
            => Apply(geoid, (i, lon, lat) => topoPicker(lon, lat) + bathPicker(lon, lat),
                (i, lon, lat) => new Vertex() { X = vegiPicker(lon, lat, 2), Y = vegiPicker(lon, lat, 1), Z = vegiPicker(lon, lat, 0) }, cancellationToken);

        /// <summary>
        /// Moves each vertex onto the geoid, raised by its own height, and gives it its own colour: for worlds made
        /// vertex by vertex (procedural ones), as <see cref="ApplyMaps"/> does from maps. Also only once.
        /// </summary>
        /// <param name="elevations">Each vertex's height above sea level (negative below), in the order of <see cref="GetVertexBuffer"/>.</param>
        /// <param name="colors">r, g, b from 0 to 1 per vertex.</param>
        public void ApplyHeights(Geoid geoid, float[] elevations, float[] colors, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(elevations);
            ArgumentNullException.ThrowIfNull(colors);
            if (elevations.Length != VertexList.Count || colors.Length != 3 * VertexList.Count)
                throw new ArgumentException("There must be a height and a colour for each vertex.");
            Apply(geoid, (i, lon, lat) => elevations[i], (i, lon, lat) => new Vertex() { X = colors[3 * i], Y = colors[3 * i + 1], Z = colors[3 * i + 2] }, cancellationToken);
        }

        /// <summary>Places each vertex at its height along the geoid's normal, and colours it. Takes vertex, longitude and latitude.</summary>
        private void Apply(Geoid geoid, Func<int, float, float, float> elevationOf, Func<int, float, float, Vertex> colorOf, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (mapsApplied)
                throw new InvalidOperationException("Maps have already been applied to this world. Create a new world to apply others.");
            mapsApplied = true;

            // The map is only for finding shared vertices while the mesh is built; positions change from here on.
            VertexMap.Clear();
            Colors.Clear();
            Colors.Capacity = VertexList.Count;
            coordinates = GetCoordinates();
            elevations = new float[VertexList.Count];
            for (int i = 0; i < VertexList.Count; i++)
            {
                if ((i & 4095) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                // Trig uses radians; the pickers take degrees.
                (float longitude, float latitude) = coordinates[i];
                float longitudeRad = longitude * MathF.PI / 180f, latitudeRad = latitude * MathF.PI / 180f;

                Vertex ellipsoid = new Vertex()
                {
                    X = geoid.A * MathF.Cos(latitudeRad) * MathF.Cos(longitudeRad),
                    Y = geoid.B * MathF.Cos(latitudeRad) * MathF.Sin(longitudeRad),
                    Z = geoid.C * MathF.Sin(latitudeRad)
                };
                // Surface normal is the gradient of x²/A² + y²/B² + z²/C².
                Vertex normal = new Vertex()
                {
                    X = ellipsoid.X / (geoid.A * geoid.A),
                    Y = ellipsoid.Y / (geoid.B * geoid.B),
                    Z = ellipsoid.Z / (geoid.C * geoid.C)
                }.Normalize();
                elevations[i] = elevationOf(i, longitude, latitude);
                VertexList[i] = ellipsoid + normal * elevations[i];
                Colors.Add(colorOf(i, longitude, latitude));
            }
            Geoid = geoid;
        }

        /// <summary>
        /// Writes the mesh as a Wavefront OBJ file, with vertex colours (if mapped) as extra "v" values.
        /// Coordinates are as generated: Z points to the north pole, and units are the geoid's (km for WGS84).
        /// </summary>
        public void ExportObj(Stream stream)
        {
            using Export.WavefrontObjectWriter writer = new Export.WavefrontObjectWriter(stream, leaveOpen: true);
            writer.WriteComment(string.Create(CultureInfo.InvariantCulture, $"Platosphere world: {Geometry}, {VertexList.Count} vertices, {Faces.Count} faces. +Z is north."));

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

        /// <summary>Each vertex's longitude and latitude, once maps are applied (when its position no longer gives them).</summary>
        private (float Longitude, float Latitude)[] coordinates;

        /// <summary>Each vertex's height above sea level (negative below it), in the geoid's units; null until maps are applied.</summary>
        private float[] elevations;

        /// <summary>True once <see cref="ApplyMaps"/> has given the vertices their heights and colours.</summary>
        public bool IsMapped => elevations != null;

        /// <summary>
        /// Each vertex's height above sea level (negative below it), in the geoid's units (km for the presets), in the
        /// order of <see cref="GetVertexBuffer"/>. Before maps are applied, every vertex is at sea level.
        /// </summary>
        public float[] GetElevations() => (float[])elevations?.Clone() ?? new float[VertexList.Count];

        /// <summary>
        /// Each vertex's direction from the centre on the unit sphere, as x, y, z triples: where the maps were read
        /// for it. Its longitude and latitude, not its position, which an ellipsoid and its height move.
        /// </summary>
        public float[] GetDirections()
        {
            (float Longitude, float Latitude)[] lonLat = GetCoordinates();
            float[] buffer = new float[lonLat.Length * 3];
            for (int i = 0; i < lonLat.Length; i++)
            {
                float longitude = lonLat[i].Longitude * MathF.PI / 180f, latitude = lonLat[i].Latitude * MathF.PI / 180f;
                buffer[3 * i] = MathF.Cos(latitude) * MathF.Cos(longitude);
                buffer[3 * i + 1] = MathF.Cos(latitude) * MathF.Sin(longitude);
                buffer[3 * i + 2] = MathF.Sin(latitude);
            }
            return buffer;
        }

        /// <summary>
        /// Each vertex's normal, pointing out of the world, as x, y, z triples in the order of
        /// <see cref="GetVertexBuffer"/>: the average of its triangles' normals, each weighted by the triangle's area.
        /// </summary>
        public float[] GetNormals()
        {
            float[] normals = new float[VertexList.Count * 3];
            foreach (Face f in Faces)
            {
                Vertex a = VertexList[f.A], b = VertexList[f.B], c = VertexList[f.C];
                // The faces are wound so (B − A) × (C − A) points inwards (see AddTriangle): the cross product the
                // other way round points out, and its length is twice the area.
                float ux = c.X - a.X, uy = c.Y - a.Y, uz = c.Z - a.Z, vx = b.X - a.X, vy = b.Y - a.Y, vz = b.Z - a.Z;
                float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                Add(f.A);
                Add(f.B);
                Add(f.C);

                void Add(int i)
                {
                    normals[3 * i] += nx;
                    normals[3 * i + 1] += ny;
                    normals[3 * i + 2] += nz;
                }
            }
            for (int i = 0; i < normals.Length; i += 3)
            {
                float length = MathF.Sqrt(normals[i] * normals[i] + normals[i + 1] * normals[i + 1] + normals[i + 2] * normals[i + 2]);
                if (length > 0)
                {
                    normals[i] /= length;
                    normals[i + 1] /= length;
                    normals[i + 2] /= length;
                }
            }
            return normals;
        }

        /// <summary>
        /// Each vertex's longitude and latitude in degrees, from its direction from the origin. Before maps are
        /// applied that's exact; afterwards, the coordinates the maps were sampled at are kept and returned.
        /// </summary>
        private (float Longitude, float Latitude)[] GetCoordinates()
        {
            if (coordinates != null)
                return coordinates;
            (float, float)[] result = new (float, float)[VertexList.Count];
            for (int i = 0; i < result.Length; i++)
            {
                Vertex normal = VertexList[i].Normalize();
                // Clamp to guard against float error (Asin of 1.0000001 is NaN).
                float longitude = MathF.Atan2(normal.Y, normal.X) * 180f / MathF.PI;
                float latitude = MathF.Asin(MathF.Max(-1f, MathF.Min(1f, normal.Z))) * 180f / MathF.PI;
                result[i] = (MathF.Max(-180f, MathF.Min(180f, longitude)), MathF.Max(-90f, MathF.Min(90f, latitude)));
            }
            return result;
        }

        /// <summary>A vertex this close to a pole (in degrees of latitude) has no meaningful longitude.</summary>
        private const float PoleTolerance = 1e-3f;

        /// <summary>
        /// The mesh with texture coordinates for a plate carrée texture, for drawing a map over it: u = 0 at
        /// longitude −180° to 1 at +180°, v = 0 at the north pole to 1 at the south pole.
        /// </summary>
        /// <remarks>
        /// Two kinds of vertex can't have just one texture coordinate, and are duplicated, so the result has a few
        /// more vertices than <see cref="GetVertexBuffer"/>. The first <c>n</c> are the world's own, in the same
        /// order; the copies follow.
        /// <list type="bullet">
        /// <item>
        /// <b>The seam.</b> A triangle that crosses the date line has vertices with u near 1 and near 0. Drawn
        /// as they are, the GPU interpolates back across the whole map in that one triangle. The vertices on the
        /// near-0 side get a copy with u + 1, which the sampler wraps round to the same place.
        /// </item>
        /// <item>
        /// <b>The poles.</b> A pole is one point but the map's whole top (or bottom) row. Each triangle that
        /// touches it gets its own copy of the pole, with the u of the triangle's other two vertices' middle, so
        /// the texture fans into the pole instead of twisting.
        /// </item>
        /// </list>
        /// A pole that's inside a triangle rather than at a vertex (a tetrahedron's south pole is the middle of a
        /// face, at every level) can't be fixed this way: that triangle surrounds every longitude. It shows a small
        /// twist there.
        /// </remarks>
        public (float[] Vertices, float[] Coordinates, int[] Indices) GetTexturedBuffers() => GetTexturedBuffers(out _);

        /// <summary>
        /// As <see cref="GetTexturedBuffers()"/>, and for each of its vertices, the world vertex it is (or copies), so
        /// per-vertex values such as normals can be given to the copies too.
        /// </summary>
        public (float[] Vertices, float[] Coordinates, int[] Indices) GetTexturedBuffers(out int[] sources)
        {
            (float Longitude, float Latitude)[] lonLat = GetCoordinates();
            int count = VertexList.Count;
            List<Vertex> positions = new List<Vertex>(VertexList);
            List<int> sourceList = new List<int>(Enumerable.Range(0, count));
            List<float> us = new List<float>(count), vs = new List<float>(count);
            bool[] isPole = new bool[count];
            for (int i = 0; i < count; i++)
            {
                isPole[i] = MathF.Abs(lonLat[i].Latitude) >= 90f - PoleTolerance;
                us.Add(isPole[i] ? 0.5f : (lonLat[i].Longitude + 180f) / 360f);
                vs.Add((90f - lonLat[i].Latitude) / 180f);
            }

            Dictionary<(int Vertex, float U), int> copies = new Dictionary<(int, float), int>();
            int IndexWithU(int vertex, float u)
            {
                if (u == us[vertex])
                    return vertex;
                if (!copies.TryGetValue((vertex, u), out int copy))
                {
                    copy = positions.Count;
                    positions.Add(VertexList[vertex]);
                    sourceList.Add(vertex);
                    us.Add(u);
                    vs.Add(vs[vertex]);
                    copies.Add((vertex, u), copy);
                }
                return copy;
            }

            int[] indices = new int[Faces.Count * 3];
            Span<int> corner = stackalloc int[3];
            Span<float> u = stackalloc float[3];
            for (int f = 0; f < Faces.Count; f++)
            {
                (corner[0], corner[1], corner[2]) = (Faces[f].A, Faces[f].B, Faces[f].C);
                float min = float.MaxValue, max = float.MinValue, sum = 0;
                int edgeCorners = 0;
                for (int k = 0; k < 3; k++)
                {
                    u[k] = us[corner[k]];
                    if (!isPole[corner[k]])
                    {
                        min = MathF.Min(min, u[k]);
                        max = MathF.Max(max, u[k]);
                    }
                }
                // Crossing the seam: move the near-0 side past 1, next to the others.
                bool crossesSeam = max - min > 0.5f;
                for (int k = 0; k < 3; k++)
                    if (!isPole[corner[k]])
                    {
                        if (crossesSeam && u[k] < 0.5f)
                            u[k] += 1f;
                        sum += u[k];
                        edgeCorners++;
                    }
                // A pole takes the middle of the triangle's other corners.
                for (int k = 0; k < 3; k++)
                    if (isPole[corner[k]] && edgeCorners > 0)
                        u[k] = sum / edgeCorners;

                for (int k = 0; k < 3; k++)
                    indices[3 * f + k] = IndexWithU(corner[k], u[k]);
            }

            float[] coordinateBuffer = new float[us.Count * 2];
            for (int i = 0; i < us.Count; i++)
            {
                coordinateBuffer[2 * i] = us[i];
                coordinateBuffer[2 * i + 1] = vs[i];
            }
            sources = sourceList.ToArray();
            return (Flatten(positions), coordinateBuffer, indices);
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
