using System;

namespace Platosphere.Core.Model.Projection
{
    /// <summary>
    /// Maps between geographic coordinates and normalized image coordinates.
    /// Longitude is in [-180, 180] and latitude in [-90, 90] degrees.
    /// Image coordinates are in [-1, 1] on both axes, with +y towards the north;
    /// the whole map just fits in that square.
    /// </summary>
    public abstract class Projection
    {
        /// <summary>The name a saved world records the projection by. It mustn't change, or older files won't open.</summary>
        public abstract string Name { get; }

        /// <summary>The name shown to the user.</summary>
        public abstract string DisplayName { get; }

        /// <summary>Projections are only Core's own (see <see cref="Projections"/>), so a saved world can always name its maps'.</summary>
        private protected Projection()
        {
        }

        /// <summary>The <see cref="DisplayName"/>.</summary>
        public override string ToString() => DisplayName;

        /// <summary>
        /// Where a longitude and latitude, in degrees, fall on the map, from −1 to 1 across and up. Throws
        /// <see cref="ArgumentOutOfRangeException"/> for a longitude or latitude out of range.
        /// </summary>
        public abstract void CoordToImage(float longitude, float latitude, out float x, out float y);

        /// <summary>
        /// The inverse of <see cref="CoordToImage"/>.
        /// Throws <see cref="ArgumentOutOfRangeException"/> for points outside the map's outline.
        /// </summary>
        public abstract void ImageToCoord(float x, float y, out float longitude, out float latitude);

        /// <summary>True if the image point lies on the map (inside its outline).</summary>
        public abstract bool Contains(float x, float y);

        /// <summary>
        /// True if the map's left and right edges are the same meridian along their whole length,
        /// so sampling across x = ±1 should wrap around.
        /// </summary>
        public virtual bool WrapsHorizontally => false;

        private protected static void ValidateCoord(float longitude, float latitude)
        {
            if (!(MathF.Abs(longitude) <= 180f))
                throw new ArgumentOutOfRangeException(nameof(longitude), "Must be between -180 and 180.");
            if (!(MathF.Abs(latitude) <= 90f))
                throw new ArgumentOutOfRangeException(nameof(latitude), "Must be between -90 and 90.");
        }

        private protected static void ValidateImage(float x, float y)
        {
            if (!(MathF.Abs(x) <= 1f))
                throw new ArgumentOutOfRangeException(nameof(x), "Must be between -1 and 1.");
            if (!(MathF.Abs(y) <= 1f))
                throw new ArgumentOutOfRangeException(nameof(y), "Must be between -1 and 1.");
        }

        private protected const double DegreesToRadians = Math.PI / 180.0;
        private protected const double RadiansToDegrees = 180.0 / Math.PI;
    }
}
