namespace Platosphere.Core.Model.World
{
    internal static class Geoids
    {
        public static Geoid UnitSphere { get; private set; } = new Geoid()
        {
            A = 1,
            B = 1,
            C = 1
        };

        public static Geoid WGS84 { get; private set; } = new Geoid()
        {
            A = 6378.137f,
            B = 6378.137f,
            C = 6356.752f
        };
    }
}