using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateCarree.Model.Projection
{
    public static class Projections
    {
        public static Projection PlateCarree { get; private set; } = new PlateCarree();
        public static Projection Mollweide { get; private set; } = new Mollweide();
        public static Projection Hammer { get; private set; } = new Hammer();
        public static Projection Sinusoidal { get; private set; } = new Sinusoidal();

        /// <summary>Every projection a map can be drawn in, plate carrée first.</summary>
        public static IReadOnlyList<Projection> All { get; } = new[] { PlateCarree, Sinusoidal, Hammer, Mollweide };

        /// <summary>The projection whose <see cref="Projection.Name"/> is <paramref name="name"/>, or null if none is.</summary>
        public static Projection Find(string name)
            => All.FirstOrDefault(projection => string.Equals(projection.Name, name, StringComparison.Ordinal));
    }
}
