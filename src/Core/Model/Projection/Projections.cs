using System;
using System.Collections.Generic;
using System.Linq;

namespace Platosphere.Core.Model.Projection
{
    /// <summary>The projections a map can be drawn in.</summary>
    public static class Projections
    {
        /// <summary>Equirectangular: longitude and latitude straight across and up, twice as wide as tall.</summary>
        public static Projection PlateCarree { get; } = new PlateCarree();

        /// <summary>Mollweide's equal-area ellipse.</summary>
        public static Projection Mollweide { get; } = new Mollweide();

        /// <summary>Hammer's equal-area ellipse, whose meridians curve less towards the edges than Mollweide's.</summary>
        public static Projection Hammer { get; } = new Hammer();

        /// <summary>The sinusoidal equal-area projection, with straight parallels and sine-curved meridians.</summary>
        public static Projection Sinusoidal { get; } = new Sinusoidal();

        /// <summary>Every projection a map can be drawn in, plate carrée first.</summary>
        public static IReadOnlyList<Projection> All { get; } = new[] { PlateCarree, Sinusoidal, Hammer, Mollweide };

        /// <summary>The projection whose <see cref="Projection.Name"/> is <paramref name="name"/>, or null if none is.</summary>
        public static Projection Find(string name)
            => All.FirstOrDefault(projection => string.Equals(projection.Name, name, StringComparison.Ordinal));
    }
}
