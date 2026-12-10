using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model.Projection;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class ProjectionTests
    {
        public static IEnumerable<object[]> AllProjections => new[]
        {
            new object[] { nameof(Projections.PlateCarree) },
            new object[] { nameof(Projections.Sinusoidal) },
            new object[] { nameof(Projections.Hammer) },
            new object[] { nameof(Projections.Mollweide) },
        };

        private static Projection Get(string name) => name switch
        {
            nameof(Projections.PlateCarree) => Projections.PlateCarree,
            nameof(Projections.Sinusoidal) => Projections.Sinusoidal,
            nameof(Projections.Hammer) => Projections.Hammer,
            nameof(Projections.Mollweide) => Projections.Mollweide,
            _ => throw new ArgumentException(name)
        };

        [TestMethod]
        [DynamicData(nameof(AllProjections))]
        public void EachIsFoundByTheNameFilesSaveItBy(string name)
        {
            Projection projection = Get(name);

            Assert.AreEqual(name, projection.Name, "saved files depend on these names");
            Assert.AreSame(projection, Projections.Find(name));
            CollectionAssert.Contains((System.Collections.ICollection)Projections.All, projection);
        }

        [TestMethod]
        public void Find_UnknownOrMiscasedNames_AreNull()
        {
            Assert.IsNull(Projections.Find("Robinson"));
            Assert.IsNull(Projections.Find("mollweide"));
            Assert.IsNull(Projections.Find(null));
            Assert.AreEqual("Plate carrée", Projections.PlateCarree.DisplayName);
        }

        [TestMethod]
        [DynamicData(nameof(AllProjections))]
        public void CoordToImage_OriginMapsToCentre(string name)
        {
            Get(name).CoordToImage(0, 0, out float x, out float y);

            Assert.AreEqual(0f, x, 1e-6f);
            Assert.AreEqual(0f, y, 1e-6f);
        }

        [TestMethod]
        [DynamicData(nameof(AllProjections))]
        public void CoordToImage_ExtremesMapToEdges(string name)
        {
            Projection projection = Get(name);

            projection.CoordToImage(180, 0, out float x, out float y);
            Assert.AreEqual(1f, x, 1e-5f, "east edge");
            Assert.AreEqual(0f, y, 1e-5f);

            projection.CoordToImage(-180, 0, out x, out _);
            Assert.AreEqual(-1f, x, 1e-5f, "west edge");

            projection.CoordToImage(0, 90, out x, out y);
            Assert.AreEqual(0f, x, 1e-5f);
            Assert.AreEqual(1f, y, 1e-5f, "north pole");

            projection.CoordToImage(0, -90, out _, out y);
            Assert.AreEqual(-1f, y, 1e-5f, "south pole");
        }

        [TestMethod]
        [DynamicData(nameof(AllProjections))]
        public void ImageToCoord_InvertsCoordToImage(string name)
        {
            Projection projection = Get(name);

            // Stay a little away from the poles, where longitude is undefined.
            for (float latitude = -85; latitude <= 85; latitude += 17)
                for (float longitude = -180; longitude <= 180; longitude += 30)
                {
                    projection.CoordToImage(longitude, latitude, out float x, out float y);
                    Assert.IsTrue(projection.Contains(x, y), $"({longitude}, {latitude}) should be on the map");

                    projection.ImageToCoord(x, y, out float lon, out float lat);
                    Assert.AreEqual(longitude, lon, 1e-2f, $"longitude at ({longitude}, {latitude})");
                    Assert.AreEqual(latitude, lat, 1e-2f, $"latitude at ({longitude}, {latitude})");
                }
        }

        [TestMethod]
        [DynamicData(nameof(AllProjections))]
        public void ImageToCoord_PolesReturnZeroLongitude(string name)
        {
            Get(name).ImageToCoord(0, 1, out float longitude, out float latitude);

            Assert.AreEqual(0f, longitude, 1e-4f);
            Assert.AreEqual(90f, latitude, 1e-3f);
        }

        [TestMethod]
        [DynamicData(nameof(AllProjections))]
        public void OutOfRangeInputsThrow(string name)
        {
            Projection projection = Get(name);

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => projection.CoordToImage(181, 0, out _, out _));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => projection.CoordToImage(0, -91, out _, out _));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => projection.CoordToImage(float.NaN, 0, out _, out _));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => projection.ImageToCoord(1.1f, 0, out _, out _));
        }

        [TestMethod]
        [DataRow(nameof(Projections.Sinusoidal))]
        [DataRow(nameof(Projections.Hammer))]
        [DataRow(nameof(Projections.Mollweide))]
        public void CornersAreOutsideCurvedMaps(string name)
        {
            Projection projection = Get(name);

            Assert.IsFalse(projection.Contains(0.95f, 0.95f));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => projection.ImageToCoord(0.95f, 0.95f, out _, out _));
        }

        [TestMethod]
        public void Mollweide_AuxiliaryAngleSatisfiesEquation()
        {
            for (double phi = -Math.PI / 2; phi <= Math.PI / 2; phi += 0.05)
            {
                double theta = Mollweide.AuxiliaryAngle(phi);
                Assert.AreEqual(Math.PI * Math.Sin(phi), 2 * theta + Math.Sin(2 * theta), 1e-9);
            }
        }

        [TestMethod]
        [DataRow(nameof(Projections.Sinusoidal))]
        [DataRow(nameof(Projections.Hammer))]
        [DataRow(nameof(Projections.Mollweide))]
        public void EqualAreaProjections_PreserveRelativeArea(string name)
        {
            // Two 10°×10° cells at different latitudes have sphere areas in the ratio of
            // (sin φ2 − sin φ1); an equal-area projection must keep that ratio.
            Projection projection = Get(name);
            double equator = CellArea(projection, 0, 0);
            double high = CellArea(projection, 0, 60);

            double expected = (Math.Sin(70 * Math.PI / 180) - Math.Sin(60 * Math.PI / 180)) / Math.Sin(10 * Math.PI / 180);
            Assert.AreEqual(expected, high / equator, 1e-3);
        }

        private static double CellArea(Projection projection, float longitude, float latitude)
        {
            // Shoelace area of the projected cell, sampled finely along its edges.
            var points = new List<(double X, double Y)>();
            const int n = 50;
            for (int i = 0; i <= n; i++) points.Add(Project(projection, longitude + 10f * i / n, latitude));
            for (int i = 0; i <= n; i++) points.Add(Project(projection, longitude + 10, latitude + 10f * i / n));
            for (int i = n; i >= 0; i--) points.Add(Project(projection, longitude + 10f * i / n, latitude + 10));
            for (int i = n; i >= 0; i--) points.Add(Project(projection, longitude, latitude + 10f * i / n));

            double area = 0;
            for (int i = 0; i < points.Count; i++)
            {
                var (x1, y1) = points[i];
                var (x2, y2) = points[(i + 1) % points.Count];
                area += x1 * y2 - x2 * y1;
            }
            return Math.Abs(area) / 2;
        }

        private static (double, double) Project(Projection projection, float longitude, float latitude)
        {
            projection.CoordToImage(longitude, latitude, out float x, out float y);
            return (x, y);
        }
    }
}
