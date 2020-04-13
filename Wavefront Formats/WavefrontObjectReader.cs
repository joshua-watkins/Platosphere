using System.Text;
using System.Threading.Tasks;

namespace System.IO
{
    public class WavefrontObjectReader : StreamReader
    {
        public WavefrontObjectReader(Stream stream) : this(stream, false)
        {
        }

        public WavefrontObjectReader(Stream stream, bool leaveOpen) : base(stream, Encoding.ASCII, false, 1024, leaveOpen)
        {
        }
    }
}
