using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Platosphere.Core.Model.Export
{
    /// <summary>
    /// Writes Wavefront OBJ statements, one per line. Numbers are always written with the invariant culture
    /// (a '.' decimal separator), as the format requires. Element indices are 1-based, as in the file;
    /// negative indices count back from the most recent vertex.
    /// </summary>
    internal class WavefrontObjectWriter : StreamWriter
    {
        public WavefrontObjectWriter(Stream stream) : this(stream, false)
        {
        }

        public WavefrontObjectWriter(Stream stream, bool leaveOpen) : base(stream, new UTF8Encoding(false), 64 * 1024, leaveOpen)
        {
            NewLine = "\n";
        }

        public override IFormatProvider FormatProvider => CultureInfo.InvariantCulture;

        public void WriteComment(string comment)
        {
            foreach (string line in comment.Split('\n'))
            {
                Write("# ");
                WriteLine(line.TrimEnd('\r'));
            }
        }

        public void WriteGeometricVertex(float x, float y, float z) => WriteStatement("v", x, y, z);

        public void WriteGeometricVertex(float x, float y, float z, float w) => WriteStatement("v", x, y, z, w);

        /// <summary>A vertex with a colour (each 0 to 1). A widely supported extension (Blender, MeshLab), not part of the specification.</summary>
        public void WriteColoredVertex(float x, float y, float z, float r, float g, float b) => WriteStatement("v", x, y, z, r, g, b);

        /// <summary>A point on a curve.</summary>
        public void WriteParameterSpaceVertex(float u) => WriteStatement("vp", u);

        /// <summary>A point on a surface, or a control point of a non-rational trimming curve.</summary>
        public void WriteParameterSpaceVertex(float u, float v) => WriteStatement("vp", u, v);

        /// <summary>A control point of a rational trimming curve.</summary>
        public void WriteParameterSpaceVertex(float u, float v, float w) => WriteStatement("vp", u, v, w);

        public void WriteTextureCoordinates(float u) => WriteStatement("vt", u);

        public void WriteTextureCoordinates(float u, float v) => WriteStatement("vt", u, v);

        public void WriteTextureCoordinates(float u, float v, float w) => WriteStatement("vt", u, v, w);

        public void WriteVertexNormal(float x, float y, float z) => WriteStatement("vn", x, y, z);

        /// <summary>A face by vertex indices only. Viewers treat counter-clockwise order (seen from the front) as front-facing.</summary>
        public void WriteFaceElement(int v1, int v2, int v3)
        {
            Write("f ");
            Write(v1);
            Write(' ');
            Write(v2);
            Write(' ');
            Write(v3);
            WriteLine();
        }

        /// <summary>A face with texture coordinates ("v/vt") or normals ("v//vn") for each vertex.</summary>
        public void WriteFaceElement(int v1, int v2, int v3, int vtn1, int vtn2, int vtn3, bool isTextureNotNormal = true)
        {
            string separator = isTextureNotNormal ? "/" : "//";
            WriteLine(string.Create(CultureInfo.InvariantCulture, $"f {v1}{separator}{vtn1} {v2}{separator}{vtn2} {v3}{separator}{vtn3}"));
        }

        /// <summary>A face with texture coordinates and normals for each vertex ("v/vt/vn").</summary>
        public void WriteFaceElement(int v1, int v2, int v3, int vt1, int vt2, int vt3, int vn1, int vn2, int vn3)
        {
            WriteLine(string.Create(CultureInfo.InvariantCulture, $"f {v1}/{vt1}/{vn1} {v2}/{vt2}/{vn2} {v3}/{vt3}/{vn3}"));
        }

        public void WriteLineElement(params int[] vertices)
        {
            if (vertices.Length < 2)
                throw new ArgumentException("A line needs at least two vertices.", nameof(vertices));

            Write('l');
            foreach (int v in vertices)
            {
                Write(' ');
                Write(v);
            }
            WriteLine();
        }

        private void WriteStatement(string keyword, params float[] values)
        {
            Write(keyword);
            foreach (float value in values)
            {
                Write(' ');
                // Shortest round-trippable form, with a '.' decimal separator.
                Write(value.ToString(CultureInfo.InvariantCulture));
            }
            WriteLine();
        }
    }
}
