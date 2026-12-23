using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Export;
using Platosphere.Core.Model.Import;
using Platosphere.Core.Model.Projection;
using Platosphere.ViewModel;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Platosphere.Application.Tests
{
    /// <summary>
    /// The app reads PNG maps with Core's reader, as a program using Core does, and other formats with Windows'
    /// codecs. See <see cref="ProjectionPicker.DecodeAsync"/>.
    /// </summary>
    [TestClass]
    public class MapDecodingTests : FileTests
    {
        private const int Width = 13, Height = 7;

        private static byte[] Colours()
        {
            byte[] bgra = new byte[Width * Height * 4];
            new Random(1).NextBytes(bgra);
            for (int i = 3; i < bgra.Length; i += 4)
                bgra[i] = 255;
            return bgra;
        }

        private async Task<string> WindowsImage(string name, Guid encoderId, byte[] bgra, bool interlaced = false)
        {
            StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(Folder);
            StorageFile file = await folder.CreateFileAsync(name);
            using (IRandomAccessStream stream = await file.OpenAsync(FileAccessMode.ReadWrite))
            {
                BitmapEncoder encoder = interlaced
                    ? await BitmapEncoder.CreateAsync(encoderId, stream, new BitmapPropertySet { ["InterlaceOption"] = new BitmapTypedValue(true, PropertyType.Boolean) })
                    : await BitmapEncoder.CreateAsync(encoderId, stream);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, Width, Height, 96, 96, bgra);
                await encoder.FlushAsync();
            }
            return file.Path;
        }

        private static void AssertColours(byte[] bgra, MapImage map)
        {
            Assert.AreEqual(MapPixelFormat.Bgra8, map.Format);
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    float longitude = -180 + (x + 0.5f) * 360f / Width, latitude = 90 - (y + 0.5f) * 180f / Height;
                    int i = 4 * (y * Width + x);
                    Assert.AreEqual(bgra[i + 2] / 255f, map.GetChannel(longitude, latitude, Map.Red), 1e-6f, $"pixel {x}, {y}");
                    Assert.AreEqual(bgra[i] / 255f, map.GetChannel(longitude, latitude, Map.Blue), 1e-6f, $"pixel {x}, {y}");
                }
        }

        [TestMethod]
        public async Task A16BitGreyPng_KeepsEveryValue()
        {
            // Every 16-bit value once. Windows' decoder rounded about a quarter of them by one level.
            string path = PathOf("every.png");
            using (FileStream file = File.Create(path))
                PngWriter.WriteGrey16(file, Enumerable.Range(0, 65536).Select(i => (ushort)i).ToArray(), 256, 256);

            MapImage map = await ProjectionPicker.DecodeAsync(path, greyscale: true, Projections.PlateCarree);

            Assert.AreEqual(MapPixelFormat.Gray16, map.Format);
            for (int i = 0; i < 65536; i++)
            {
                float longitude = -180 + (i % 256 + 0.5f) * 360f / 256, latitude = 90 - (i / 256 + 0.5f) * 180f / 256;
                Assert.AreEqual(i, (int)Math.Round(map.GetBrightness(longitude, latitude) * 65535), $"value {i}");
            }
        }

        [TestMethod]
        public async Task APng_IsReadAsCoreReadsIt()
        {
            string path = await WindowsImage("windows.png", BitmapEncoder.PngEncoderId, Colours());
            foreach (bool greyscale in new[] { true, false })
            {
                MapImage app = await ProjectionPicker.DecodeAsync(path, greyscale, Projections.Hammer), core = PngReader.Read(path, greyscale, Projections.Hammer);
                Assert.AreEqual(core.Format, app.Format);
                Assert.AreSame(Projections.Hammer, app.Projection);
                Assert.AreEqual(core.GetBrightness(10, 20), app.GetBrightness(10, 20));
            }
        }

        [TestMethod]
        public async Task AnInterlacedPng_IsReadByCore()
        {
            byte[] bgra = Colours();
            string path = await WindowsImage("interlaced.png", BitmapEncoder.PngEncoderId, bgra, interlaced: true);
            Assert.AreEqual(1, File.ReadAllBytes(path)[28], "Windows' encoder wrote an Adam7 image.");

            AssertColours(bgra, PngReader.Read(path, greyscale: false));
            AssertColours(bgra, await ProjectionPicker.DecodeAsync(path, greyscale: false, Projections.PlateCarree));
        }

        [TestMethod]
        public async Task OtherFormats_AreReadByWindows()
        {
            byte[] bgra = Colours();
            string path = await WindowsImage("map.bmp", BitmapEncoder.BmpEncoderId, bgra);
            Assert.IsFalse(PngReader.IsPng(path));

            AssertColours(bgra, await ProjectionPicker.DecodeAsync(path, greyscale: false, Projections.PlateCarree));
        }
    }
}
