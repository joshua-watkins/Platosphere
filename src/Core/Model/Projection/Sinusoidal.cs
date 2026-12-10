using System;

namespace Platosphere.Core.Model.Projection
{
    /// <summary>
    /// Sinusoidal (Sanson–Flamsteed) equal-area projection: x = λ·cos φ, y = φ.
    /// The map is bounded by two sine curves meeting at the poles.
    /// </summary>
    internal class Sinusoidal : Projection
    {
        public override string Name => "Sinusoidal";
        public override string DisplayName => "Sinusoidal";

        public override void CoordToImage(float longitude, float latitude, out float x, out float y)
        {
            ValidateCoord(longitude, latitude);

            double lambda = longitude * DegreesToRadians;
            double phi = latitude * DegreesToRadians;

            x = (float)(lambda * Math.Cos(phi) / Math.PI);
            y = (float)(phi / (Math.PI / 2));
        }

        public override void ImageToCoord(float x, float y, out float longitude, out float latitude)
        {
            ValidateImage(x, y);
            if (!Contains(x, y))
                throw new ArgumentOutOfRangeException(nameof(x), "The point is outside the map.");

            double phi = y * (Math.PI / 2);
            double cosPhi = Math.Cos(phi);
            // At the poles every longitude maps to x = 0; report 0.
            double lambda = cosPhi < 1e-9 ? 0 : x * Math.PI / cosPhi;

            longitude = (float)Math.Clamp(lambda * RadiansToDegrees, -180, 180);
            latitude = (float)(phi * RadiansToDegrees);
        }

        public override bool Contains(float x, float y)
        {
            if (!(MathF.Abs(y) <= 1f))
                return false;
            // Half-width of the map at this latitude, with a little tolerance for rounding.
            return MathF.Abs(x) <= MathF.Cos(y * MathF.PI / 2) + 1e-6f;
        }
    }
}
