using System.IO;
using System.Text;

namespace Wavefront
{
    public class WavefrontMaterialWriter : StreamWriter
    {
        public WavefrontMaterialWriter(Stream stream) : this(stream, false)
        {
        }

        public WavefrontMaterialWriter(Stream stream, bool leaveOpen) : base(stream, Encoding.ASCII, 1024, leaveOpen)
        {
        }
    }
}
