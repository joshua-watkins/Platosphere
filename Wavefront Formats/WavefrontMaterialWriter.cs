using System.Text;
using System.Threading.Tasks;

namespace System.IO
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
