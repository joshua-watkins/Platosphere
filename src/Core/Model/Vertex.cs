using System;

namespace Platosphere.Core.Model
{
    internal struct Vertex : IEquatable<Vertex>
    {
        // Explicit equality: the default for a struct of floats compares fields by reflection, which made
        // every dictionary lookup during mesh building slow. float.Equals treats 0 and −0 as equal, and
        // float.GetHashCode hashes them the same, so both agree.
        public readonly bool Equals(Vertex other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override readonly bool Equals(object obj) => obj is Vertex other && Equals(other);
        public override readonly int GetHashCode() => HashCode.Combine(X, Y, Z);
        public static bool operator ==(Vertex a, Vertex b) => a.Equals(b);
        public static bool operator !=(Vertex a, Vertex b) => !a.Equals(b);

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
