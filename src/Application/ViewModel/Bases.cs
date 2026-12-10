using System.Collections.Generic;
using System.Linq;
using Platosphere.Core.Model.World;

namespace Platosphere.ViewModel
{
    /// <summary>
    /// The shapes a world's mesh can be built on, by the names the Base lists show. WinUI 3 can't display boxed .NET
    /// enums in a ComboBox (items render blank), so the lists bind to names.
    /// </summary>
    public static class Bases
    {
        /// <summary>The default for a new world, from maps or procedural: even triangles, with a vertex at each pole.</summary>
        public const Geometry Default = Geometry.Octahedron;

        // The stacked tetrahedron sits beside the tetrahedron, though it was added last; the grid comes after the solids.
        private static readonly Geometry[] Order =
        {
            Geometry.Tetrahedron, Geometry.StackedTetrahedron, Geometry.Cube, Geometry.Octahedron, Geometry.Dodecahedron,
            Geometry.Icosahedron, Geometry.Projection,
        };

        /// <summary>A base's shown name: its own, with spaces between words ("Stacked tetrahedron"), or "Latitude-longitude grid".</summary>
        public static string DisplayName(Geometry geometry) => geometry == Geometry.Projection ? "Latitude-longitude grid"
            : System.Text.RegularExpressions.Regex.Replace(geometry.ToString(), "(?<=[a-z])([A-Z])", m => " " + m.Value.ToLowerInvariant());

        /// <summary>The shown names, in order; the latitude-longitude grid only if <paramref name="includeGrid"/>.</summary>
        public static List<string> Names(bool includeGrid)
            => Order.Where(g => includeGrid || g != Geometry.Projection).Select(DisplayName).ToList();

        /// <summary>The base with a shown name, or null if there's none (or it's the grid and that isn't allowed).</summary>
        public static Geometry? Find(string name, bool includeGrid)
            => Order.Where(g => includeGrid || g != Geometry.Projection).Select(g => (Geometry?)g).FirstOrDefault(g => DisplayName(g.Value) == name);
    }
}
