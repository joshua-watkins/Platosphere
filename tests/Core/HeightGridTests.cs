using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class HeightGridTests
    {
        [TestMethod]
        [DataRow(1024, 16384, 1024, 512)]
        [DataRow(21600, 16384, 16384, 8192)] // NASA's largest Blue Marble width, shrunk to the texture limit.
        [DataRow(1, 16384, 2, 1)]
        public void SizeFor_IsTheMapsWidthAndHalfAsTall(int mapWidth, int maxSize, int width, int height)
        {
            Assert.AreEqual((width, height), HeightGrid.SizeFor(mapWidth, maxSize));
        }

        [TestMethod]
        public void Sample_ReadsEachCellsCentre_NorthFirst()
        {
            // Four cells: longitudes −90 and 90, latitudes 45 and −45.
            float[] seen = new float[8];
            ushort[] heights = HeightGrid.Sample((longitude, latitude) =>
            {
                int cell = (latitude > 0 ? 0 : 2) + (longitude > 0 ? 1 : 0);
                lock (seen)
                    (seen[2 * cell], seen[2 * cell + 1]) = (longitude, latitude);
                return cell;
            }, 2, 2, 0, 3);

            CollectionAssert.AreEqual(new float[] { -90, 45, 90, 45, -90, -45, 90, -45 }, seen);
            CollectionAssert.AreEqual(new ushort[] { 0, 21845, 43690, 65535 }, heights);
        }

        [TestMethod]
        public void Sample_ClampsHeightsOutsideTheRange()
        {
            ushort[] heights = HeightGrid.Sample((longitude, latitude) => longitude < 0 ? -20 : 20, 2, 1, -8, 8.848f);
            CollectionAssert.AreEqual(new ushort[] { 0, 65535 }, heights);
        }

        [TestMethod]
        public void Sample_RefusesAnEmptyRange()
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HeightGrid.Sample((x, y) => 0, 2, 1, 1, 1));
        }
    }
}
