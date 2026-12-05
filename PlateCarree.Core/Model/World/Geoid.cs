namespace PlateCarree.Model.World
{
    public struct Geoid
    {
        public static Geoid FromAxes(float A, float B, float C)
        {
            return new Geoid()
            {
                A = A,
                B = B,
                C = C
            };
        }

        public float A { get; set; }
        public float B { get; set; }
        public float C { get; set; }
    }
}