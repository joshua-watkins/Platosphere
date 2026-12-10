namespace Platosphere.Core.Model.World
{
    /// <summary>An ellipsoid's three semi-axes, in kilometres: A and B in the equator's plane (A through 0° longitude), C to the north pole.</summary>
    public struct Geoid
    {
        /// <summary>An ellipsoid with these semi-axes.</summary>
        public static Geoid FromAxes(float A, float B, float C)
        {
            return new Geoid()
            {
                A = A,
                B = B,
                C = C
            };
        }

        /// <summary>The semi-axis through the equator at 0° longitude.</summary>
        public float A { get; set; }

        /// <summary>The semi-axis through the equator at 90° east.</summary>
        public float B { get; set; }

        /// <summary>The polar semi-axis.</summary>
        public float C { get; set; }
    }
}