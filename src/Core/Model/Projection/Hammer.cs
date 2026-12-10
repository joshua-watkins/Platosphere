using System;

namespace Platosphere.Core.Model.Projection
{
    /// <summary>
    /// Hammer (Hammer–Aitoff) equal-area projection. The map is a 2:1 ellipse;
    /// in normalized image coordinates it is the unit circle x² + y² ≤ 1.
    /// </summary>
    internal class Hammer : Projection
    {
        public override string Name => "Hammer";
        public override string DisplayName => "Hammer";

        // Standard form: X = 2√2·cos φ·sin(λ/2) / d, Y = √2·sin φ / d, d = √(1 + cos φ·cos(λ/2)),
        // with X in [-2√2, 2√2] and Y in [-√2, √2]. Normalized: x = X / 2√2, y = Y / √2.

        public override void CoordToImage(float longitude, float latitude, out float x, out float y)
        {
            ValidateCoord(longitude, latitude);

            double lambda = longitude * DegreesToRadians;
            double phi = latitude * DegreesToRadians;

            double cosPhi = Math.Cos(phi);
            double d = Math.Sqrt(1 + cosPhi * Math.Cos(lambda / 2));

            x = (float)(cosPhi * Math.Sin(lambda / 2) / d);
            y = (float)(Math.Sin(phi) / d);
        }

        public override void ImageToCoord(float x, float y, out float longitude, out float latitude)
        {
            ValidateImage(x, y);
            if (!Contains(x, y))
                throw new ArgumentOutOfRangeException(nameof(x), "The point is outside the map.");

            double bigX = x * 2 * Math.Sqrt(2);
            double bigY = y * Math.Sqrt(2);
            double z = Math.Sqrt(Math.Max(0, 1 - (bigX / 4) * (bigX / 4) - (bigY / 2) * (bigY / 2)));

            double phi = Math.Asin(Math.Clamp(z * bigY, -1, 1));
            // At the poles every longitude maps to x = 0; report 0 (atan2 of ±0 is unstable there).
            double lambda = Math.Cos(phi) < 1e-6 ? 0 : 2 * Math.Atan2(z * bigX, 2 * (2 * z * z - 1));

            longitude = (float)Math.Clamp(lambda * RadiansToDegrees, -180, 180);
            latitude = (float)(phi * RadiansToDegrees);
        }

        public override bool Contains(float x, float y) => x * x + y * y <= 1f + 1e-6f;
    }
}
