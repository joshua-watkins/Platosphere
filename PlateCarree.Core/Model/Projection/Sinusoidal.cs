using System;

namespace PlateCarree.Model.Projection
{
    internal class Sinusoidal : Projection
    {
        public override void CoordToImage(float longitude, float latitude, out float x, out float y)
        {
            if (MathF.Abs(longitude) > 180f)
                throw new ArgumentOutOfRangeException(nameof(longitude), "Must be between -180 and 180.");
            if (MathF.Abs(latitude) > 90f)
                throw new ArgumentOutOfRangeException(nameof(latitude), "Must be between -90 and 90.");

            longitude *= MathF.PI / 180f;
            latitude *= MathF.PI / 180f;

            x = longitude * MathF.Cos(latitude);
            y = latitude;

            x /= MathF.PI;
            y /= MathF.PI / 2;
        }

        public override void ImageToCoord(float x, float y, out float longitude, out float latitude)
        {
            if (MathF.Abs(x) > 1f)
                throw new ArgumentOutOfRangeException(nameof(x), "Must be between -1 and 1.");
            if (MathF.Abs(y) > 1f)
                throw new ArgumentOutOfRangeException(nameof(y), "Must be between -1 and 1.");

            throw new NotImplementedException();
        }
    }
}