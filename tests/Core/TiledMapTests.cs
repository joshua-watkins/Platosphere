using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class TiledMapTests
    {
        private const int Columns = 4, Rows = 2, TileSize = 3;
        private const int Width = Columns * TileSize, Height = Rows * TileSize;

        /// <summary>A grey level that differs at every pixel of the whole map.</summary>
        private static byte Level(int x, int y) => (byte)(y * Width + x * 3);

        private static MapImage Whole()
        {
            byte[] pixels = new byte[Width * Height];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    pixels[y * Width + x] = Level(x, y);
            return new MapImage(Width, Height, pixels, MapPixelFormat.Gray8, Projections.PlateCarree);
        }

        private static TiledMap Tiled()
        {
            MapImage[] tiles = new MapImage[Columns * Rows];
            for (int row = 0; row < Rows; row++)
                for (int column = 0; column < Columns; column++)
                {
                    byte[] pixels = new byte[TileSize * TileSize];
                    for (int y = 0; y < TileSize; y++)
                        for (int x = 0; x < TileSize; x++)
                            pixels[y * TileSize + x] = Level(column * TileSize + x, row * TileSize + y);
                    tiles[row * Columns + column] = new MapImage(TileSize, TileSize, pixels, MapPixelFormat.Gray8, Projections.PlateCarree);
                }
            return new TiledMap(Columns, Rows, tiles);
        }

        [TestMethod]
        public void Tiles_SampleExactlyAsTheWholeMapWould_AcrossTheirEdgesAndTheDateLine()
        {
            Map whole = Whole(), tiled = Tiled();

            Assert.AreEqual((Width, Height), (tiled.Width, tiled.Height));
            for (float latitude = -90; latitude <= 90; latitude += 7.5f)
                for (float longitude = -180; longitude <= 180; longitude += 5)
                    Assert.AreEqual(whole.GetBrightness(longitude, latitude), tiled.GetBrightness(longitude, latitude), $"{longitude}, {latitude}");

            // On the tiles' seams: 90° E between C and D, the equator between rows, and the date line.
            Assert.AreNotEqual(Level(8, 2) / 255f, tiled.GetBrightness(90, 0), "a blend of four tiles, not one pixel");
            Assert.AreEqual(whole.GetBrightness(180, 0), tiled.GetBrightness(-180, 0));
        }

        [TestMethod]
        public void TheTexture_IsTheWholeMapsTexture()
        {
            CollectionAssert.AreEqual(Whole().ToPlateCarreeTexture(4).Pixels, Tiled().ToPlateCarreeTexture(4).Pixels);
        }

        [TestMethod]
        public void AShrunkTexture_AveragesEveryPixelItCovers()
        {
            // Stripes one pixel wide average out to grey, where sampling would pick black or white.
            byte[] stripes = Enumerable.Range(0, 8 * 4).Select(i => (byte)(i % 2 == 0 ? 0 : 255)).ToArray();
            MapImage map = new MapImage(8, 4, stripes, MapPixelFormat.Gray8, Projections.PlateCarree);

            (byte[] texture, int width, int height) = map.ToPlateCarreeTexture(4);

            Assert.AreEqual((4, 2), (width, height));
            for (int i = 0; i < texture.Length; i += 4)
                CollectionAssert.AreEqual(new byte[] { 128, 128, 128, 255 }, texture[i..(i + 4)], $"pixel {i / 4}");
        }

        [TestMethod]
        public void TilesMustAllBeThere_AndTheSameSize()
        {
            MapImage small = new MapImage(1, 1, new byte[1], MapPixelFormat.Gray8, Projections.PlateCarree);
            MapImage large = new MapImage(2, 2, new byte[4], MapPixelFormat.Gray8, Projections.PlateCarree);

            Assert.ThrowsExactly<ArgumentException>(() => new TiledMap(2, 1, new[] { small }));
            Assert.ThrowsExactly<ArgumentException>(() => new TiledMap(2, 1, new[] { small, null }));
            Assert.ThrowsExactly<ArgumentException>(() => new TiledMap(2, 1, new[] { small, large }));
        }

        [TestMethod]
        public void Tiles_AreOnlyPlateCarree()
        {
            TiledMap map = Tiled();

            Assert.AreSame(map, map.WithProjection(Projections.PlateCarree));
            Assert.ThrowsExactly<NotSupportedException>(() => map.WithProjection(Projections.Mollweide));
        }

        [TestMethod]
        public void SiblingPath_SwapsTheLastTileName_KeepingItsCase()
        {
            string folder = Path.Combine("C:", "maps");

            Assert.AreEqual(Path.Combine(folder, "world.topo.200412.3x21600x21600.D2.png"),
                MapTiles.SiblingPath(Path.Combine(folder, "world.topo.200412.3x21600x21600.A1.png"), "D2"));
            Assert.AreEqual(Path.Combine(folder, "gebco_08_rev_elev_c1_grey_geo.tif"),
                MapTiles.SiblingPath(Path.Combine(folder, "gebco_08_rev_elev_a1_grey_geo.tif"), "C1"));
            Assert.AreEqual("b2 tile B1.png", MapTiles.SiblingPath("b2 tile A2.png", "b1"), "the last one");
        }

        [TestMethod]
        public void SiblingPath_IsNull_WithoutATileName()
        {
            Assert.IsNull(MapTiles.SiblingPath("world.topo.png", "A1"));
            Assert.IsNull(MapTiles.SiblingPath("data2A1x.png", "B1"), "only on its own");
            Assert.IsNull(MapTiles.SiblingPath("E1.png", "B1"), "E isn't a column");
            Assert.ThrowsExactly<ArgumentException>(() => MapTiles.SiblingPath("A1.png", "E1"));
        }

        [TestMethod]
        public void GreyMaps_GiveTheirGreyForEveryChannel_AndKeep16Bits()
        {
            MapImage gray8 = new MapImage(1, 1, new byte[] { 51 }, MapPixelFormat.Gray8, Projections.PlateCarree);
            MapImage gray16 = new MapImage(1, 1, new byte[] { 0x01, 0x80 }, MapPixelFormat.Gray16, Projections.PlateCarree);

            Assert.AreEqual(0.2f, gray8.GetBrightness(0, 0), 1e-6f);
            Assert.AreEqual(0.2f, gray8.GetChannel(0, 0, Map.Green), 1e-6f);
            Assert.AreEqual(0x8001 / 65535f, gray16.GetBrightness(10, 10), 1e-9f);
            Assert.AreEqual(2L, gray16.ByteCount);
            Assert.ThrowsExactly<ArgumentException>(() => new MapImage(2, 1, new byte[2], MapPixelFormat.Gray16, Projections.PlateCarree));
        }
    }
}
