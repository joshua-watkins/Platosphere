namespace Platosphere.Core.Model.Projection
{
    /// <summary>
    /// Equirectangular projection: longitude and latitude map linearly to x and y.
    /// </summary>
    internal class PlateCarree : Projection
    {
        public override string Name => "PlateCarree";
        public override string DisplayName => "Plate carrée";

        public override void CoordToImage(float longitude, float latitude, out float x, out float y)
        {
            ValidateCoord(longitude, latitude);

            x = longitude / 180f;
            y = latitude / 90f;
        }

        public override void ImageToCoord(float x, float y, out float longitude, out float latitude)
        {
            ValidateImage(x, y);

            longitude = x * 180f;
            latitude = y * 90f;
        }

        public override bool Contains(float x, float y) => System.MathF.Abs(x) <= 1f && System.MathF.Abs(y) <= 1f;

        public override bool WrapsHorizontally => true;
    }
}
