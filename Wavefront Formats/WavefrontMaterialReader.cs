using System.Text;
using System.Threading.Tasks;

namespace System.IO
{
    public class WavefrontMaterialReader : StreamReader
    {
        public WavefrontMaterialReader(Stream stream) : this(stream, false)
        {
        }

        public WavefrontMaterialReader(Stream stream, bool leaveOpen) : base(stream, Encoding.ASCII, false, 1024, leaveOpen)
        {
        }
    }
}
