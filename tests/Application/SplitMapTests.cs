using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;
using Platosphere.Core.Model.World;
using Platosphere.ViewModel;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class SplitMapTests : FileTests
    {
        private static MapImage Tile(byte grey, int size = 2)
            => new MapImage(size, size, Enumerable.Repeat(grey, size * size).ToArray(), MapPixelFormat.Gray8, Projections.PlateCarree);

        [TestMethod]
        public void TheMapIsCompleteOnlyOnceEveryTileIsIn()
        {
            ProjectionPicker picker = new ProjectionPicker(isGreyscale: true) { IsSplit = true };
            Assert.AreEqual("Pick any tile; the others are found by name.", picker.MissingTilesMessage);

            for (int i = 0; i < 7; i++)
                picker.UseTile(MapTiles.Names[i], Tile((byte)(i * 30)), PathOf(MapTiles.Names[i] + ".png"));

            Assert.IsFalse(picker.IsComplete);
            Assert.AreEqual("Missing tiles: D2", picker.MissingTilesMessage);

            picker.UseTile("d2", Tile(255), PathOf("D2.png"));

            Assert.IsTrue(picker.IsComplete);
            Assert.IsFalse(picker.HasMissingTilesMessage);
            Assert.IsInstanceOfType<TiledMap>(picker.Map);
            Assert.AreEqual((8, 4), (picker.Map.Width, picker.Map.Height));
            Assert.AreEqual(1f, picker.Map.GetBrightness(135, -45), 1e-6f, "D2 is the south-east");
            Assert.AreEqual(PathOf("D2.png"), picker.TilePaths[7]);
        }

        [TestMethod]
        public void TurningSplitOff_UsesTheSingleImage_AndKeepsTheTiles()
        {
            ProjectionPicker picker = new ProjectionPicker(isGreyscale: true);
            MapImage single = Tile(9);
            picker.UseMap(single, PathOf("single.png"));
            picker.IsSplit = true;
            picker.UseTile("A1", Tile(1), PathOf("A1.png"));

            Assert.IsNull(picker.Map, "split, and seven tiles are missing");
            Assert.IsNull(new ProjectionPicker().MissingTilesMessage, "only shown when split");

            picker.IsSplit = false;

            Assert.AreSame(single, picker.Map);
            picker.IsSplit = true;
            Assert.AreEqual(PathOf("A1.png"), picker.TilePaths[0]);
        }

        [TestMethod]
        public void ATileOfAnotherSize_IsRefused()
        {
            ProjectionPicker picker = new ProjectionPicker(isGreyscale: true) { IsSplit = true };
            picker.UseTile("A1", Tile(0, size: 2), PathOf("A1.png"));

            InvalidDataException e = Assert.ThrowsExactly<InvalidDataException>(() => picker.UseTile("B2", Tile(0, size: 4), PathOf("B2.png")));

            StringAssert.Contains(e.Message, "B2");
            StringAssert.Contains(e.Message, "A1");
            Assert.IsNull(picker.TilePaths[5]);
        }

        [TestMethod]
        public void ASplitMap_IsSavedAndReopened_TileByTile()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            tab.TopographyPicker.IsSplit = true;
            tab.TopographyPicker.UseTile("B1", Tile(0), PathOf("missing.B1.png"));

            WorldSetup setup = tab.ToSetup();

            Assert.IsTrue(setup.IsTopographySplit);
            Assert.IsFalse(setup.IsBathymetrySplit);
            Assert.AreEqual(PathOf("missing.B1.png"), setup.TopographyTiles[1]);
            Assert.IsNull(setup.TopographyTiles[0]);
        }

        [TestMethod]
        public async Task ASplitMapWithAMissingTile_OpensWithAProblem_AndStaysSplit()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            tab.VegetationPicker.IsSplit = true;
            tab.VegetationPicker.UseTile("C1", Tile(0), PathOf("gone.C1.png"));
            await tab.SaveAsync(PathOf("split.xtw"));

            (WorldTab opened, var problems) = await WorldTab.OpenAsync(PathOf("split.xtw"));

            Assert.HasCount(1, problems);
            StringAssert.Contains(problems[0], "gone.C1.png");
            Assert.IsTrue(opened.VegetationPicker.IsSplit);
            Assert.IsFalse(opened.IsDirty);
        }

        /// <summary>Writes a PNG of <paramref name="pixels"/> in <paramref name="format"/>.</summary>
        private async Task<string> Png(string name, BitmapPixelFormat format, uint width, byte[] pixels, uint height = 1)
        {
            StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(Folder);
            StorageFile file = await folder.CreateFileAsync(name);
            using (IRandomAccessStream stream = await file.OpenAsync(FileAccessMode.ReadWrite))
            {
                BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                encoder.SetPixelData(format, BitmapAlphaMode.Ignore, width, height, 96, 96, pixels);
                await encoder.FlushAsync();
            }
            return file.Path;
        }

        [TestMethod]
        public async Task A16BitHeightMap_KeepsItsPrecision()
        {
            // Grey 0, 1 and 65535, as 16-bit RGBA, little-endian: 1 would be lost at 8 bits.
            string path = await Png("deep.png", BitmapPixelFormat.Rgba16, 3,
                new byte[] { 0, 0, 0, 0, 0, 0, 255, 255, 1, 0, 1, 0, 1, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255 });

            MapImage map = await ProjectionPicker.DecodeAsync(path, greyscale: true, Projections.PlateCarree);

            Assert.AreEqual(MapPixelFormat.Gray16, map.Format);
            Assert.AreEqual(6, map.ByteCount);
            Assert.AreEqual(1 / 65535f, map.GetBrightness(0, 0), 1e-9f, "the middle pixel's centre");
        }

        [TestMethod]
        public async Task AHeightMapTallerThanAStrip_IsDecodedWhole()
        {
            // 64 MB of BGRA a strip: 8,192 pixels wide is 2,048 rows, so 2,100 rows take two strips.
            const int width = 8192, height = 2100;
            byte[] pixels = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
                pixels.AsSpan(y * width * 4, width * 4).Fill((byte)(y % 251));
            string path = await Png("tall.png", BitmapPixelFormat.Bgra8, width, pixels, height);

            MapImage map = await ProjectionPicker.DecodeAsync(path, greyscale: true, Projections.PlateCarree);

            Assert.AreEqual((width, height, (long)width * height), (map.Width, map.Height, map.ByteCount));
            foreach (int y in new[] { 0, 2047, 2048, 2099 })
            {
                float latitude = 90f - (y + 0.5f) * 180f / height;
                Assert.AreEqual(y % 251 / 255f, map.GetBrightness(0, latitude), 1e-3f, $"row {y}");
            }
        }

        [TestMethod]
        public async Task An8BitHeightMap_IsStoredAsOneByteAPixel()
        {
            string path = await Png("topo.png", BitmapPixelFormat.Bgra8, 2, new byte[] { 51, 51, 51, 255, 204, 204, 204, 255 });

            MapImage grey = await ProjectionPicker.DecodeAsync(path, greyscale: true, Projections.PlateCarree);
            MapImage colour = await ProjectionPicker.DecodeAsync(path, greyscale: false, Projections.PlateCarree);

            Assert.AreEqual((MapPixelFormat.Gray8, 2L), (grey.Format, grey.ByteCount));
            Assert.AreEqual((MapPixelFormat.Bgra8, 8L), (colour.Format, colour.ByteCount));
            Assert.AreEqual(0.2f, grey.GetBrightness(-90, 0), 1e-6f);
            Assert.AreEqual(0.8f, colour.GetChannel(90, 0, Map.Red), 1e-6f);
        }
    }
}
