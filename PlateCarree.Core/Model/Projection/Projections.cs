namespace PlateCarree.Model.Projection
{
    public static class Projections
    {
        public static Projection PlateCarree { get; private set; } = new PlateCarree();
        public static Projection Mollweide { get; private set; } = new Mollweide();
        public static Projection Hammer { get; private set; } = new Hammer();
        public static Projection Sinusoidal { get; private set; } = new Sinusoidal();
    }
}