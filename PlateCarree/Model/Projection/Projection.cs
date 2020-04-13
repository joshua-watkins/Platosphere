namespace PlateCarree.Model.Projection
{
    public abstract class Projection
    {
        public abstract void CoordToImage(float longitude, float latitude, out float x, out float y);
        public abstract void ImageToCoord(float x, float y, out float longitude, out float latitude);
    }
}