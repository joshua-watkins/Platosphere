using System;

namespace PlateCarree.Model
{
    public struct Vertex
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }

        public static Vertex operator +(Vertex a, Vertex b)
        {
            return new Vertex()
            {
                X = a.X + b.X,
                Y = a.Y + b.Y,
                Z = a.Z + b.Z
            };
        }

        public static Vertex operator *(Vertex v, float f)
        {
            return new Vertex()
            {
                X = v.X * f,
                Y = v.Y * f,
                Z = v.Z * f
            };
        }

        public static Vertex operator /(Vertex v, float f)
        {
            return new Vertex()
            {
                X = v.X / f,
                Y = v.Y / f,
                Z = v.Z / f
            };
        }

        public Vertex Normalize()
        {
            float m = MathF.Sqrt(MathF.Pow(X, 2) + MathF.Pow(Y, 2) + MathF.Pow(Z, 2));
            return new Vertex()
            {
                X = X / m,
                Y = Y / m,
                Z = Z / m
            };
        }
    }
}
