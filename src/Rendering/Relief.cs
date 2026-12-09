using System;
using System.Numerics;

namespace PlateCarree.Rendering
{
    /// <summary>
    /// The heights of a world's surface in plate carrée, for shading the relief between a mesh's vertices: each
    /// pixel of the view is shaded by the slope of the ground under it, as on a shaded relief map.
    /// </summary>
    /// <remarks>
    /// The mesh's vertices must sit on (or at a height above) the ellipsoid <see cref="Radii"/>, at the point
    /// (A cos β cos λ, B cos β sin λ, C sin β) for longitude λ and latitude β, as World places them. That's how each
    /// pixel finds its latitude and longitude, so relief needs no texture coordinates and works on any mesh.
    /// </remarks>
    public sealed class Relief
    {
        /// <param name="heights">
        /// Heights scaled from 0 (<paramref name="minimum"/>) to 65535 (<paramref name="maximum"/>), row by row from
        /// the north, <paramref name="width"/> per row, at most <see cref="Mesh.MaxTextureSize"/> on either side.
        /// Kept, not copied: don't change it afterwards.
        /// </param>
        /// <param name="minimum">The height of 0, in the mesh's units (km for a world).</param>
        /// <param name="maximum">The height of 65535; more than <paramref name="minimum"/>.</param>
        /// <param name="radii">The ellipsoid's radii along x, y and z, in the mesh's units.</param>
        public Relief(ushort[] heights, int width, int height, float minimum, float maximum, Vector3 radii)
        {
            ArgumentNullException.ThrowIfNull(heights);
            if (width < 1 || height < 1 || heights.Length != (long)width * height)
                throw new ArgumentException("Expected width × height heights.", nameof(heights));
            if (width > Mesh.MaxTextureSize || height > Mesh.MaxTextureSize)
                throw new ArgumentException($"The relief can be at most {Mesh.MaxTextureSize} heights on either side.", nameof(heights));
            if (!(maximum > minimum))
                throw new ArgumentOutOfRangeException(nameof(maximum), maximum, "The maximum must be above the minimum.");
            if (!(radii.X > 0 && radii.Y > 0 && radii.Z > 0))
                throw new ArgumentOutOfRangeException(nameof(radii), radii, "The radii must be positive.");

            Heights = heights;
            Width = width;
            Height = height;
            Minimum = minimum;
            Maximum = maximum;
            Radii = radii;
        }

        public ushort[] Heights { get; }
        public int Width { get; }
        public int Height { get; }
        public float Minimum { get; }
        public float Maximum { get; }
        public Vector3 Radii { get; }
    }
}
