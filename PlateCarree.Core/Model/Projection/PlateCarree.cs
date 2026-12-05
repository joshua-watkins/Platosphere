using System;

namespace PlateCarree.Model.Projection
{
    internal class PlateCarree : Projection
    {
        public override void CoordToImage(float longitude, float latitude, out float x, out float y)
        {
            if (MathF.Abs(longitude) > 180f)
                throw new ArgumentOutOfRangeException(nameof(longitude), "Must be between -180 and 180.");
            if (MathF.Abs(latitude) > 90f)
                throw new ArgumentOutOfRangeException(nameof(latitude), "Must be between -90 and 90.");

            x = longitude / 180f;
            y = latitude / 90f;
        }

        public override void ImageToCoord(float x, float y, out float longitude, out float latitude)
        {
            if (MathF.Abs(x) > 1f)
                throw new ArgumentOutOfRangeException(nameof(x), "Must be between -1 and 1.");
            if (MathF.Abs(y) > 1f)
                throw new ArgumentOutOfRangeException(nameof(y), "Must be between -1 and 1.");

            longitude = x * 180f;
            latitude = y * 90f;
        }
    }
}