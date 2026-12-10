using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class MapImageTests
    {
        /// <summary>A greyscale BGRA image from row-major grey levels, top row first.</summary>
        private static MapImage Grey(int width, int height, byte[] levels, Projection projection = null)
        {
            byte[] pixels = new byte[width * height * 4];
            for (int i = 0; i < levels.Length; i++)
                pixels[4 * i] = pixels[4 * i + 1] = pixels[4 * i + 2] = levels[i];
            return new MapImage(width, height, pixels, projection ?? Projections.PlateCarree);
        }

        // A 4 × 2 plate carrée image: each pixel covers 90° of longitude and 90° of latitude.
        // Pixel centres are at longitudes −135, −45, 45, 135 and latitudes 45 (top row), −45.
        private static readonly MapImage FourByTwo = Grey(4, 2, new byte[]
        {
            0, 51, 102, 153,
            255, 204, 153, 102,
        });

        [TestMethod]
        public void PixelCentres_ReturnExactPixelValues()
        {
            Assert.AreEqual(0f, FourByTwo.GetBrightness(-135, 45), 1e-6f);
            Assert.AreEqual(51 / 255f, FourByTwo.GetBrightness(-45, 45), 1e-6f);
            Assert.AreEqual(153 / 255f, FourByTwo.GetBrightness(135, 45), 1e-6f);
            Assert.AreEqual(255 / 255f, FourByTwo.GetBrightness(-135, -45), 1e-6f);
        }

        [TestMethod]
        public void BetweenCentres_InterpolatesLinearly()
        {
            // Halfway between −135 and −45 on the top row.
            Assert.AreEqual(25.5f / 255f, FourByTwo.GetBrightness(-90, 45), 1e-6f);
            // A quarter of the way.
            Assert.AreEqual(12.75f / 255f, FourByTwo.GetBrightness(-112.5f, 45), 1e-6f);
            // Halfway down between rows, at the first column: (0 + 255) / 2.
            Assert.AreEqual(127.5f / 255f, FourByTwo.GetBrightness(-135, 0), 1e-6f);
            // Centre of four pixels: (0 + 51 + 255 + 204) / 4.
            Assert.AreEqual(127.5f / 255f, FourByTwo.GetBrightness(-90, 0), 1e-6f);
        }

        /// <summary>
        /// A map drawn in a curved projection: grey 200 inside its outline, black background outside. Every sample
        /// on the globe must come out 200: the background is never blended in, even along the outline.
        /// </summary>
        [TestMethod]
        [DataRow("Sinusoidal")]
        [DataRow("Hammer")]
        [DataRow("Mollweide")]
        public void CurvedProjections_NeverBlendInTheBackground(string name)
        {
            Projection projection = name switch { "Sinusoidal" => Projections.Sinusoidal, "Hammer" => Projections.Hammer, _ => Projections.Mollweide };
            const int width = 64, height = 32;
            byte[] levels = new byte[width * height];
            int background = 0;
            for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                {
                    bool inside = projection.Contains((column + 0.5f) / width * 2 - 1, 1 - (row + 0.5f) / height * 2);
                    levels[row * width + column] = inside ? (byte)200 : (byte)0;
                    background += inside ? 0 : 1;
                }
            Assert.IsGreaterThan(0, background, "the map has background around its outline");
            MapImage map = Grey(width, height, levels, projection);

            int nearTheOutline = 0;
            for (float latitude = -90; latitude <= 90; latitude += 1.5f)
                for (float longitude = -180; longitude <= 180; longitude += 1.5f)
                {
                    Assert.AreEqual(200 / 255f, map.GetBrightness(longitude, latitude), 1e-5f, $"{longitude}, {latitude}");
                    Assert.AreEqual(200 / 255f, map.GetChannel(longitude, latitude, MapImage.Green), 1e-5f, $"{longitude}, {latitude}");
                    projection.CoordToImage(longitude, latitude, out float x, out float y);
                    if (MathF.Abs(x) > 0.9f || MathF.Abs(y) > 0.9f)
                        nearTheOutline++;
                }
            Assert.IsGreaterThan(100, nearTheOutline, "plenty of samples were near the outline, where the background is");
        }

        [TestMethod]
        public void EqualPixels_GiveExactlyTheirValue()
        {
            // A one-colour map must sample as exactly that colour (1, not 0.99999994): the app relies on it, and a
            // weighted sum of four equal values doesn't always give it in floating point.
            MapImage full = Grey(4, 2, new byte[] { 255, 255, 255, 255, 255, 255, 255, 255 });
            for (float latitude = -90; latitude <= 90; latitude += 7.5f)
                for (float longitude = -180; longitude <= 180; longitude += 7.5f)
                    Assert.AreEqual(1f, full.GetChannel(longitude, latitude, MapImage.Red), $"{longitude}, {latitude}");
        }

        [TestMethod]
        public void CurvedProjections_StillInterpolateBetweenMapPixels()
        {
            // A Mollweide map's middle row pair: the four pixels around the centre are all inside, so the blend is
            // the usual bilinear one: (0 + 100 + 200 + 100) / 4 at the meeting point of their centres.
            const int width = 4, height = 2;
            MapImage map = Grey(width, height, new byte[] { 0, 0, 100, 0, 0, 100, 200, 0 }, Projections.Mollweide);
            Projections.Mollweide.ImageToCoord(0, 0, out float longitude, out float latitude);

            Assert.AreEqual(100 / 255f, map.GetBrightness(longitude, latitude), 1e-5f);
        }

        [TestMethod]
        public void Texture_OfAPlateCarreeMapThatFits_IsTheMapItself()
        {
            byte[] pixels = new byte[8 * 4 * 4];
            MapImage map = new MapImage(8, 4, pixels, Projections.PlateCarree);

            (byte[] texture, int width, int height) = map.ToPlateCarreeTexture(8);

            Assert.AreSame(pixels, texture, "no copy of what may be a very large map");
            Assert.AreEqual((8, 4), (width, height));
        }

        [TestMethod]
        public void Texture_OfALargerMap_IsShrunkToFitKeepingItsShape()
        {
            // Left half black, right half white, 64 × 32: shrunk to 16 × 8, it's still left black, right white.
            const int width = 64, height = 32;
            byte[] levels = new byte[width * height];
            for (int i = 0; i < levels.Length; i++)
                levels[i] = i % width < width / 2 ? (byte)0 : (byte)255;
            MapImage map = Grey(width, height, levels);

            (byte[] texture, int w, int h) = map.ToPlateCarreeTexture(16);

            Assert.AreEqual((16, 8), (w, h));
            for (int row = 0; row < h; row++)
                for (int column = 0; column < w; column++)
                {
                    int i = (row * w + column) * 4;
                    byte expected = column < w / 2 ? (byte)0 : (byte)255;
                    Assert.AreEqual(expected, texture[i], $"{column}, {row}");
                    Assert.AreEqual(expected, texture[i + 2]);
                    Assert.AreEqual((byte)255, texture[i + 3], "opaque");
                }
        }

        [TestMethod]
        public void Texture_OfACurvedProjection_IsRedrawnInPlateCarree_WithoutTheBackground()
        {
            const int width = 64, height = 32;
            byte[] levels = new byte[width * height];
            for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                    levels[row * width + column] = Projections.Mollweide.Contains((column + 0.5f) / width * 2 - 1, 1 - (row + 0.5f) / height * 2) ? (byte)200 : (byte)0;
            MapImage map = Grey(width, height, levels, Projections.Mollweide);

            (byte[] texture, int w, int h) = map.ToPlateCarreeTexture(1024);

            Assert.AreEqual((width, height), (w, h), "redrawn at its own size");
            for (int i = 0; i < texture.Length; i += 4)
                Assert.AreEqual((byte)200, texture[i], $"pixel {i / 4}: every point on the globe is inside the map");
        }

        [TestMethod]
        public void PlateCarree_WrapsAcrossTheDateLine()
        {
            // At ±180 the sample is halfway between the last column (153) and the first (0) on the top row.
            Assert.AreEqual(76.5f / 255f, FourByTwo.GetBrightness(180, 45), 1e-6f);
            Assert.AreEqual(76.5f / 255f, FourByTwo.GetBrightness(-180, 45), 1e-6f);
        }

        [TestMethod]
        public void Poles_ClampToTheEdgeRow()
        {
            Assert.AreEqual(0f, FourByTwo.GetBrightness(-135, 90), 1e-6f);
            Assert.AreEqual(1f, FourByTwo.GetBrightness(-135, -90), 1e-6f);
        }

        [TestMethod]
        public void NonWrappingProjection_ClampsAtTheEdges()
        {
            MapImage image = Grey(4, 2, new byte[] { 0, 51, 102, 153, 255, 204, 153, 102 }, Projections.Sinusoidal);

            // On the equator, sinusoidal x = longitude / 180 as for plate carrée, so 180° is the right edge.
            // The equator is halfway between the rows. Without wrapping, only the last column (153 and 102)
            // contributes; with wrapping, the first column (0 and 255) would be blended in.
            Assert.AreEqual((153 + 102) / 2f / 255f, image.GetBrightness(180, 0), 1e-6f);
        }

        [TestMethod]
        public void Channels_AreReadInBgrOrder()
        {
            byte[] pixels = { 10, 20, 30, 255 };
            MapImage image = new MapImage(1, 1, pixels, Projections.PlateCarree);

            Assert.AreEqual(10 / 255f, image.GetChannel(0, 0, MapImage.Blue), 1e-6f);
            Assert.AreEqual(20 / 255f, image.GetChannel(0, 0, MapImage.Green), 1e-6f);
            Assert.AreEqual(30 / 255f, image.GetChannel(0, 0, MapImage.Red), 1e-6f);
            Assert.AreEqual(20 / 255f, image.GetBrightness(0, 0), 1e-6f, "alpha is ignored");
        }

        [TestMethod]
        public void WithProjection_ReadsTheSamePixelsAsDrawnInAnother()
        {
            byte[] levels = { 0, 51, 102, 153, 255, 204, 153, 102 };
            MapImage mollweide = Grey(4, 2, levels, Projections.Mollweide);

            MapImage reread = Grey(4, 2, levels).WithProjection(Projections.Mollweide);

            Assert.AreSame(Projections.Mollweide, reread.Projection);
            Assert.AreEqual(4, reread.Width);
            foreach ((float lon, float lat) in new[] { (135f, 45f), (-100f, -30f), (0f, 80f), (179f, 0f) })
                Assert.AreEqual(mollweide.GetBrightness(lon, lat), reread.GetBrightness(lon, lat), $"at {lon}, {lat}");
            Assert.AreNotEqual(FourByTwo.GetBrightness(135, 45), reread.GetBrightness(135, 45), "a different projection reads other pixels");
            Assert.AreSame(FourByTwo, FourByTwo.WithProjection(Projections.PlateCarree), "no copy for the same projection");
        }

        [TestMethod]
        public void Constructor_ValidatesArguments()
        {
            Assert.ThrowsExactly<ArgumentException>(() => new MapImage(2, 2, new byte[12], Projections.PlateCarree));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MapImage(0, 2, Array.Empty<byte>(), Projections.PlateCarree));
            Assert.ThrowsExactly<ArgumentNullException>(() => new MapImage(1, 1, new byte[4], null));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FourByTwo.GetChannel(0, 0, 3));
        }
    }
}
