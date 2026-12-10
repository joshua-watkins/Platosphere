using System;

namespace Platosphere.Core.Model.Projection
{
    /// <summary>
    /// Mollweide equal-area projection. The map is a 2:1 ellipse;
    /// in normalized image coordinates it is the unit circle x² + y² ≤ 1.
    /// </summary>
    internal class Mollweide : Projection
    {
        public override string Name => "Mollweide";
        public override string DisplayName => "Mollweide";

        // Standard form: X = (2√2/π)·λ·cos θ, Y = √2·sin θ, where 2θ + sin 2θ = π·sin φ.
        // Normalized: x = X / 2√2 = λ·cos θ / π, y = Y / √2 = sin θ.

        public override void CoordToImage(float longitude, float latitude, out float x, out float y)
        {
            ValidateCoord(longitude, latitude);

            double lambda = longitude * DegreesToRadians;
            double phi = latitude * DegreesToRadians;
            double theta = AuxiliaryAngle(phi);

            x = (float)(lambda * Math.Cos(theta) / Math.PI);
            y = (float)Math.Sin(theta);
        }

        public override void ImageToCoord(float x, float y, out float longitude, out float latitude)
        {
            ValidateImage(x, y);
            if (!Contains(x, y))
                throw new ArgumentOutOfRangeException(nameof(x), "The point is outside the map.");

            double theta = Math.Asin(Math.Clamp(y, -1, 1));
            double phi = Math.Asin(Math.Clamp((2 * theta + Math.Sin(2 * theta)) / Math.PI, -1, 1));
            double cosTheta = Math.Cos(theta);
            // At the poles every longitude maps to x = 0; report 0.
            double lambda = cosTheta < 1e-9 ? 0 : Math.PI * x / cosTheta;

            longitude = (float)Math.Clamp(lambda * RadiansToDegrees, -180, 180);
            latitude = (float)(phi * RadiansToDegrees);
        }

        public override bool Contains(float x, float y) => x * x + y * y <= 1f + 1e-6f;

        /// <summary>
        /// Solves 2θ + sin 2θ = π·sin φ for θ by Newton's method.
        /// </summary>
        internal static double AuxiliaryAngle(double phi)
        {
            if (Math.Abs(Math.Abs(phi) - Math.PI / 2) < 1e-12)
                return phi; // At the poles θ = φ; the derivative vanishes there.

            double target = Math.PI * Math.Sin(phi);
            double u = 2 * phi; // u = 2θ; φ is a good first guess for θ.
            for (int i = 0; i < 50; i++)
            {
                double delta = (u + Math.Sin(u) - target) / (1 + Math.Cos(u));
                u -= delta;
                if (Math.Abs(delta) < 1e-12)
                    break;
            }
            return u / 2;
        }
    }
}
