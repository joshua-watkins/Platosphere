using System;

namespace PlateCarree.Model.World
{
    /// <summary>
    /// A latitude/longitude grid on the unit sphere: a vertex at each pole, and rings of vertices
    /// at evenly spaced latitudes and longitudes in between.
    /// </summary>
    public class ProjectionWorld : World
    {
        /// <summary>An empty world, filled in by <see cref="World.Deserialize"/>.</summary>
        internal ProjectionWorld()
        {
        }

        /// <param name="numLongitudes">Vertices per ring of latitude (at least 3).</param>
        /// <param name="numLatitudes">Rows of the grid, counting each pole as one row (at least 3).</param>
        public ProjectionWorld(int numLongitudes, int numLatitudes)
        {
            if (numLongitudes < 3)
                throw new ArgumentOutOfRangeException(nameof(numLongitudes), numLongitudes, "At least 3 longitudes are needed.");
            if (numLatitudes < 3)
                throw new ArgumentOutOfRangeException(nameof(numLatitudes), numLatitudes, "At least 3 latitudes (both poles and one ring) are needed.");

            Geometry = Geometry.Projection;
            int rings = numLatitudes - 2;

            int south = AddVertex(new Vertex() { X = 0, Y = 0, Z = -1 });
            for (int a = 1; a <= rings; a++)
            {
                float latitude = MathF.PI * a / (numLatitudes - 1) - MathF.PI / 2;
                for (int o = 0; o < numLongitudes; o++)
                {
                    float longitude = 2 * MathF.PI * o / numLongitudes - MathF.PI;
                    AddVertex(new Vertex()
                    {
                        X = MathF.Cos(latitude) * MathF.Cos(longitude),
                        Y = MathF.Cos(latitude) * MathF.Sin(longitude),
                        Z = MathF.Sin(latitude)
                    });
                }
            }
            int north = AddVertex(new Vertex() { X = 0, Y = 0, Z = 1 });

            // Index of the vertex in ring r (0 = southernmost) at longitude o, wrapping around the date line.
            int At(int r, int o) => 1 + r * numLongitudes + o % numLongitudes;

            for (int o = 0; o < numLongitudes; o++)
            {
                AddTriangle(south, At(0, o), At(0, o + 1));
                for (int r = 0; r + 1 < rings; r++)
                {
                    AddTriangle(At(r, o), At(r + 1, o), At(r + 1, o + 1));
                    AddTriangle(At(r, o), At(r + 1, o + 1), At(r, o + 1));
                }
                AddTriangle(north, At(rings - 1, o), At(rings - 1, o + 1));
            }
        }

        /// <summary>
        /// The grid for a resolution level: 2^(level+1) longitudes by 2^level + 1 latitudes. That gives about
        /// 2·4^level vertices, the same as a tetrahedron subdivided to that level (other solids start with more
        /// triangles, so they have more at the same level; see <see cref="World.MeshSize"/>).
        /// </summary>
        public ProjectionWorld(int resolutionLevel) : this(2 << resolutionLevel, (1 << resolutionLevel) + 1)
        {
        }
    }
}
