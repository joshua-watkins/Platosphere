namespace Platosphere.Core.Model.World
{
    /// <summary>
    /// What a world's mesh is subdivided from: a solid whose faces are split into triangles, each step four times as
    /// many, or the latitude-longitude grid.
    /// </summary>
    public enum Geometry
    {
        /// <summary>None chosen.</summary>
        Unknown,
        /// <summary>A grid of longitude and latitude, like a plate carrée map wrapped round: crowded at the poles.</summary>
        Projection,
        /// <summary>Four triangles.</summary>
        Tetrahedron,
        /// <summary>Six squares, each split in two.</summary>
        Cube,
        /// <summary>Eight triangles, with a vertex at each pole and four on the equator.</summary>
        Octahedron,
        /// <summary>Twelve pentagons, each split into triangles.</summary>
        Dodecahedron,
        /// <summary>Twenty triangles: the most even triangles of all.</summary>
        Icosahedron,
        /// <summary>
        /// Two tetrahedra joined at a face (a triangular bipyramid): a vertex at each pole and three on the equator.
        /// Not a Platonic solid, but subdivided like one. Last, so the others keep their values.
        /// </summary>
        StackedTetrahedron
    }
}