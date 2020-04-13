using System.Text;
using System.Threading.Tasks;

namespace System.IO
{
    public class WavefrontObjectWriter : StreamWriter
    {
        public WavefrontObjectWriter(Stream stream) : this(stream, false)
        {
        }

        public WavefrontObjectWriter(Stream stream, bool leaveOpen) : base(stream, Encoding.ASCII, 1024, leaveOpen)
        {
        }

        public void WriteComment(string comment)
        {
            WriteLine("# {0}", comment);
        }

        public async Task WriteCommentAsync(string comment)
        {
            await WriteLineAsync(string.Format("# {0}", comment));
        }

        public void WriteGeometricVertex(float x, float y, float z)
        {
            WriteLine("v {0} {1} {2}", x, y, z);
        }

        public async Task WriteGeometricVertexAsync(float x, float y, float z)
        {
            await WriteLineAsync(string.Format("v {0} {1} {2}", x, y, z));
        }

        public void WriteGeometricVertex(float x, float y, float z, float w = 1.0f)
        {
            WriteLine("v {0} {1} {2} {3}", x, y, z, w);
        }

        public async Task WriteGeometricVertexAsync(float x, float y, float z, float w = 1.0f)
        {
            await WriteLineAsync(string.Format("v {0} {1} {2} {3}", x, y, z, w));
        }

        // Nonstandard extension supported by some applications.
        public void WriteGeometricVertex(float x, float y, float z, float r, float g, float b)
        {
            WriteLine("v {0} {1} {2} {3} {4} {5}", x, y, z, r, g, b);
        }

        // Nonstandard extension supported by some applications.
        public async Task WriteGeometricVertexAsync(float x, float y, float z, float r, float g, float b)
        {
            await WriteLineAsync(string.Format("v {0} {1} {2} {3} {4} {5}", x, y, z, r, g, b));
        }

        // curve points
        public void WriteParamterSpaceVertex(float u)
        {
            WriteLine("vp {0}", u);
        }

        // curve points
        public async Task WriteParamterSpaceVertexAsync(float u)
        {
            await WriteLineAsync(string.Format("vp {0}", u));
        }

        // surface points and control points of non-rational trimming curves
        public void WriteParamterSpaceVertex(float u, float v)
        {
            WriteLine("vp {0} {1}", u, v);
        }

        // surface points and control points of non-rational trimming curves
        public async Task WriteParamterSpaceVertexAsync(float u, float v)
        {
            await WriteLineAsync(string.Format("vp {0} {1}", u, v));
        }

        // control points of rational trimming curves
        public void WriteParamterSpaceVertex(float u, float v, float w)
        {
            WriteLine("vp {0} {1} {2}", u, v, w);
        }

        // control points of rational trimming curves
        public async Task WriteParamterSpaceVertexAsync(float u, float v, float w)
        {
            await WriteLineAsync(string.Format("vp {0} {1} {2}", u, v, w));
        }

        public void WriteTextureCoordinates(float u)
        {
            WriteLine("vt {0}", u);
        }

        public async Task WriteTextureCoordinatesAsync(float u)
        {
            await WriteLineAsync(string.Format("vt {0}", u));
        }

        public void WriteTextureCoordinates(float u, float v = 0.0f)
        {
            WriteLine("vt {0} {1}", u, v);
        }

        public async Task WriteTextureCoordinatesAsync(float u, float v = 0.0f)
        {
            await WriteLineAsync(string.Format("vt {0} {1}", u, v));
        }

        public void WriteTextureCoordinates(float u, float v = 0.0f, float w = 0.0f)
        {
            WriteLine("vt {0} {1} {2}", u, v, w);
        }

        public async Task WriteTextureCoordinatesAsync(float u, float v = 0.0f, float w = 0.0f)
        {
            await WriteLineAsync(string.Format("vt {0} {1} {2}", u, v, w));
        }

        public void WriteVertexNormal(float x, float y, float z)
        {
            WriteLine("vn {0} {1} {2}", x, y, z);
        }

        public async Task WriteVertexNormalAsync(float x, float y, float z)
        {
            await WriteLineAsync(string.Format("vn {0} {1} {2}", x, y, z));
        }

        public void WriteFaceElement(float v1, float v2, float v3)
        {
            WriteLine("f {0} {1} {2}", v1, v2, v3);
        }

        public async Task WriteFaceElementAsync(float v1, float v2, float v3)
        {
            await WriteLineAsync(string.Format("f {0} {1} {2}", v1, v2, v3));
        }

        public void WriteFaceElement(float v1, float v2, float v3, float vtn1, float vtn2, float vtn3, bool isTextureNotNormal = true)
        {
            WriteLine("f {0}{6}{3} {1}{6}{4} {2}{6}{5}", v1, v2, v3, vtn1, vtn2, vtn3, isTextureNotNormal ? "/" : "//");
        }

        public async Task WriteFaceElementAsync(float v1, float v2, float v3, float vtn1, float vtn2, float vtn3, bool isTextureNotNormal = true)
        {
            await WriteLineAsync(string.Format("f {0}{6}{3} {1}{6}{4} {2}{6}{5}", v1, v2, v3, vtn1, vtn2, vtn3, isTextureNotNormal ? "/" : "//"));
        }

        public void WriteFaceElement(float v1, float v2, float v3, float vt1, float vt2, float vt3, float vn1, float vn2, float vn3)
        {
            WriteLine("f {0}/{3}/{6} {1}/{4}/{7} {2}/{5}/{8}", v1, v2, v3, vt1, vt2, vt3, vn1, vn2, vn3);
        }

        public async Task WriteFaceElementAsync(float v1, float v2, float v3, float vt1, float vt2, float vt3, float vn1, float vn2, float vn3)
        {
            await WriteLineAsync(string.Format("f {0}/{3}/{6} {1}/{4}/{7} {2}/{5}/{8}", v1, v2, v3, vt1, vt2, vt3, vn1, vn2, vn3));
        }

        public void WriteLineElement(params float[] vertices)
        {
            Write("l");
            foreach(float v in vertices)
                Write(" {0}", v);
            WriteLine();
        }

        public async Task WriteLineElementAsync(params float[] vertices)
        {
            await WriteAsync("l");
            foreach (float v in vertices)
                await WriteAsync(string.Format(" {0}", v));
            await WriteLineAsync();
        }
    }
}
