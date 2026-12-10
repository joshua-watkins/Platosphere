using System;
using System.Collections.Generic;
using System.Linq;

namespace Platosphere.Core.Model.World
{
    /// <summary>
    /// A named shape for a world at sea level, in kilometres, with how high its highest ground and how deep its
    /// deepest point are, which white in a height or depth map stands for.
    /// </summary>
    /// <param name="Name">The name it's chosen and saved by.</param>
    /// <param name="Axes">The semi-axes: A and B in the equator (along longitude 0° and 90°), C to the pole.</param>
    /// <param name="Highest">Kilometres above sea level of the highest ground.</param>
    /// <param name="Deepest">Kilometres below sea level of the deepest point.</param>
    public sealed record ReferenceEllipsoid(string Name, Geoid Axes, float Highest, float Deepest);

    /// <summary>The ellipsoids a world can be built on, and Custom, for setting the axes by hand.</summary>
    public static class ReferenceEllipsoids
    {
        /// <summary>The name of a shape set axis by axis rather than taken from <see cref="All"/>.</summary>
        public const string Custom = "Custom";

        /// <summary>Earth's highest ground (Mount Everest) and the deepest a bathymetry map has meant here.</summary>
        private const float EarthHighest = 8.848f, EarthDeepest = 8f;

        /// <summary>Earth, as GPS models it, with its highest ground and a deep sea floor.</summary>
        public static ReferenceEllipsoid WGS84 { get; } = new("WGS84", Geoids.WGS84, EarthHighest, EarthDeepest);

        /// <summary>
        /// The presets, Earth's first. WGS84 is GPS's; GRS80 differs from it by a tenth of a millimetre at the
        /// pole, but is the one many national surveys name. The Moon and Mars are the IAU's; their heights are
        /// their highest and lowest points, measured from a mean surface rather than the ellipsoid, so they're
        /// approximate.
        /// </summary>
        public static IReadOnlyList<ReferenceEllipsoid> All { get; } = new[]
        {
            WGS84,
            new ReferenceEllipsoid("GRS80", Geoid.FromAxes(6378.137f, 6378.137f, 6356.7523141f), EarthHighest, EarthDeepest),
            new ReferenceEllipsoid("International 1924", Geoid.FromAxes(6378.388f, 6378.388f, 6356.911946f), EarthHighest, EarthDeepest),
            new ReferenceEllipsoid("Clarke 1866", Geoid.FromAxes(6378.2064f, 6378.2064f, 6356.5838f), EarthHighest, EarthDeepest),
            new ReferenceEllipsoid("Earth sphere", Geoid.FromAxes(6371.0088f, 6371.0088f, 6371.0088f), EarthHighest, EarthDeepest),
            new ReferenceEllipsoid("Moon", Geoid.FromAxes(1737.4f, 1737.4f, 1737.4f), 10.786f, 9.178f),
            new ReferenceEllipsoid("Mars", Geoid.FromAxes(3396.19f, 3396.19f, 3376.2f), 21.9f, 8.2f),
        };

        /// <summary>The preset called <paramref name="name"/>, or null for Custom or a name that isn't one.</summary>
        public static ReferenceEllipsoid Find(string name)
            => All.FirstOrDefault(ellipsoid => string.Equals(ellipsoid.Name, name, StringComparison.Ordinal));

        /// <summary>The most a semi-axis may be, in kilometres: well past Jupiter's 71,492.</summary>
        public const float MaxAxis = 1_000_000f;

        /// <summary>True for semi-axes a world can be built on: every one finite and above zero.</summary>
        public static bool AreValidAxes(Geoid axes)
            => IsValidAxis(axes.A) && IsValidAxis(axes.B) && IsValidAxis(axes.C);

        /// <summary>True for a semi-axis a world can be built on: finite, above zero and at most <see cref="MaxAxis"/>.</summary>
        public static bool IsValidAxis(float axis) => float.IsFinite(axis) && axis > 0 && axis <= MaxAxis;

        /// <summary>
        /// The most the highest ground or the deepest point may be, in kilometres. The highest must be above
        /// zero, so a height map has a range; the deepest may be zero.
        /// </summary>
        public const float MaxHeight = 1000f;

        /// <summary>True for a highest point a world can have: finite, above zero and at most <see cref="MaxHeight"/>.</summary>
        public static bool IsValidHighest(float highest) => float.IsFinite(highest) && highest > 0 && highest <= MaxHeight;
        /// <summary>True for a deepest point a world can have: finite, zero or more and at most <see cref="MaxHeight"/>.</summary>
        public static bool IsValidDeepest(float deepest) => float.IsFinite(deepest) && deepest >= 0 && deepest <= MaxHeight;
    }
}
