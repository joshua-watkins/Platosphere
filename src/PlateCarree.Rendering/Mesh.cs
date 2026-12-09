using System;

namespace PlateCarree.Rendering
{
    /// <summary>
    /// GPU-ready mesh data: interleaved vertices plus a triangle index list.
    /// </summary>
    public sealed class Mesh
    {
        /// <summary>
        /// Builds a mesh with a per-vertex colour. Vertex layout: position (3 floats), colour (3 floats). With
        /// <paramref name="relief"/>, it's shaded by the ground's slope between the vertices.
        /// </summary>
        public static Mesh FromColors(float[] vertices, float[] colors, int[] indices, Relief relief = null)
        {
            if (colors.Length != vertices.Length)
                throw new ArgumentException("There must be one colour per vertex.", nameof(colors));

            Mesh mesh = new Mesh()
            {
                Type = MeshType.Colored,
                VertexCount = vertices.Length / 3,
                IndexCount = indices.Length
            };

            mesh.VertexData = new float[vertices.Length + colors.Length];
            for (int i = 0, v = 0, c = 0; i < mesh.VertexData.Length; i += 6, v += 3, c += 3)
            {
                mesh.VertexData[i + 0] = vertices[v + 0];
                mesh.VertexData[i + 1] = vertices[v + 1];
                mesh.VertexData[i + 2] = vertices[v + 2];
                mesh.VertexData[i + 3] = colors[c + 0];
                mesh.VertexData[i + 4] = colors[c + 1];
                mesh.VertexData[i + 5] = colors[c + 2];
            }

            mesh.IndexData = (int[])indices.Clone();
            mesh.BoundingRadius = MaxLength(vertices);
            mesh.Relief = relief;

            return mesh;
        }

        /// <summary>
        /// The largest texture, in pixels on either side, that every Direct3D 11 device can hold (feature level 11).
        /// </summary>
        public const int MaxTextureSize = 16384;

        /// <summary>
        /// Builds a textured mesh. Vertex layout: position (3 floats), texture coordinates (2 floats).
        /// The texture is 32-bit BGRA pixel data, row-major, <paramref name="textureWidth"/> pixels per row, at most
        /// <see cref="MaxTextureSize"/> on either side. The mesh keeps the pixel array rather than copying it, as it
        /// can be hundreds of megabytes; don't change it afterwards. With <paramref name="relief"/>, it's shaded by the
        /// ground's slope.
        /// </summary>
        public static Mesh FromCoordinates(float[] vertices, float[] coordinates, int[] indices, byte[] texturePixels, int textureWidth, int textureHeight, Relief relief = null)
        {
            if (vertices.Length % 3 != 0 || coordinates.Length % 2 != 0 || coordinates.Length / 2 != vertices.Length / 3)
                throw new ArgumentException("There must be one coordinate pair per vertex.", nameof(coordinates));
            if (textureWidth < 1 || textureHeight < 1 || texturePixels.Length != (long)textureWidth * textureHeight * 4)
                throw new ArgumentException("Expected textureWidth × textureHeight BGRA pixels.", nameof(texturePixels));
            if (textureWidth > MaxTextureSize || textureHeight > MaxTextureSize)
                throw new ArgumentException($"The texture can be at most {MaxTextureSize} pixels on either side.", nameof(texturePixels));

            Mesh mesh = new Mesh()
            {
                Type = MeshType.Textured,
                VertexCount = vertices.Length / 3,
                IndexCount = indices.Length
            };

            mesh.VertexData = new float[vertices.Length + coordinates.Length];
            for (int i = 0, v = 0, c = 0; i < mesh.VertexData.Length; i += 5, v += 3, c += 2)
            {
                mesh.VertexData[i + 0] = vertices[v + 0];
                mesh.VertexData[i + 1] = vertices[v + 1];
                mesh.VertexData[i + 2] = vertices[v + 2];
                mesh.VertexData[i + 3] = coordinates[c + 0];
                mesh.VertexData[i + 4] = coordinates[c + 1];
            }

            mesh.IndexData = (int[])indices.Clone();
            mesh.BoundingRadius = MaxLength(vertices);

            mesh.TexturePixels = texturePixels;
            mesh.TextureWidth = textureWidth;
            mesh.TextureHeight = textureHeight;
            mesh.Relief = relief;

            return mesh;
        }

        private Mesh()
        {
        }

        /// <summary>The distance from the origin to the furthest vertex, for (x, y, z) triples.</summary>
        private static float MaxLength(float[] vertices)
        {
            float max = 0;
            for (int i = 0; i + 2 < vertices.Length; i += 3)
                max = MathF.Max(max, vertices[i] * vertices[i] + vertices[i + 1] * vertices[i + 1] + vertices[i + 2] * vertices[i + 2]);
            return MathF.Sqrt(max);
        }

        /// <summary>
        /// The radius of the smallest sphere around the origin that holds every vertex: for a world, the centre to
        /// its highest point. The renderer keeps the camera outside it.
        /// </summary>
        public float BoundingRadius { get; private set; }

        public MeshType Type { get; private set; } = MeshType.Unknown;

        /// <summary>The heights to shade the surface by, or null to draw its colours as they are.</summary>
        public Relief Relief { get; private set; }
        public int VertexCount { get; private set; }
        public int IndexCount { get; private set; }

        internal float[] VertexData { get; private set; }
        internal int[] IndexData { get; private set; }
        internal byte[] TexturePixels { get; private set; }
        internal int TextureWidth { get; private set; }
        internal int TextureHeight { get; private set; }
    }
}
