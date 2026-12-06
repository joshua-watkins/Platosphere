namespace PlateCarree.Model.World
{
    public enum Geometry
    {
        Unknown,
        Projection,
        Tetrahedron,
        Cube,
        Octahedron,
        Dodecahedron,
        Icosahedron,
        /// <summary>
        /// Two tetrahedra joined at a face (a triangular bipyramid): a vertex at each pole and three on the equator.
        /// Not a Platonic solid, but subdivided like one. Last, so the others keep their values.
        /// </summary>
        StackedTetrahedron
    }
}