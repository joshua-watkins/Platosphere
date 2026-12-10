using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class WorldSetupTests
    {
        private static readonly string Base = Path.Combine(Path.GetTempPath(), "worlds");

        private static WorldSetup RoundTrip(WorldSetup setup, string saveDirectory, string loadDirectory)
        {
            using MemoryStream stream = new MemoryStream();
            setup.Save(stream, saveDirectory);
            stream.Position = 0;
            return WorldSetup.Load(stream, loadDirectory);
        }

        private static WorldSetup Load(string xml) => WorldSetup.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), Base);

        [TestMethod]
        public void RoundTrip_PreservesEverySetting()
        {
            WorldSetup setup = new WorldSetup()
            {
                Name = "Terra <&> \"Nova\"",
                Geometry = Geometry.Icosahedron,
                Resolution = 9,
                IsAutoResolution = true,
                Tilt = 23.44f,
                IsTopographyBrightHigh = false,
                IsBathymetryBrightDeep = true,
                Ellipsoid = "Custom",
                Axes = Geoid.FromAxes(100.5f, 90.25f, 80f),
                Highest = 1.5f,
                Deepest = 0f,
                TopographyPath = Path.Combine(Base, "topo.png"),
                BathymetryPath = Path.Combine(Base, "maps", "bath.png"),
                VegetationPath = null,
                TopographyProjection = "Mollweide",
                BathymetryProjection = "Hammer",
                VegetationProjection = "Sinusoidal",
                IsBathymetrySplit = true,
                BathymetryTiles = new[] { null, Path.Combine(Base, "gebco_B1.png"), null, null, null, null, null, Path.Combine(Base, "tiles", "gebco_D2.png") },
                IsTextured = true,
                IsReliefShaded = false,
                ReliefExaggeration = 33.5f,
                ViewLatitude = -12.5f,
                ViewLongitude = 170f,
                ViewDistance = 15000f,
            };

            WorldSetup copy = RoundTrip(setup, Base, Base);

            Assert.AreEqual(setup.Name, copy.Name);
            Assert.AreEqual(setup.Geometry, copy.Geometry);
            Assert.AreEqual(setup.Resolution, copy.Resolution);
            Assert.AreEqual(setup.IsAutoResolution, copy.IsAutoResolution);
            Assert.AreEqual(setup.Tilt, copy.Tilt);
            Assert.AreEqual(setup.IsTopographyBrightHigh, copy.IsTopographyBrightHigh);
            Assert.AreEqual(setup.IsBathymetryBrightDeep, copy.IsBathymetryBrightDeep);
            Assert.AreEqual(setup.Ellipsoid, copy.Ellipsoid);
            Assert.AreEqual(setup.Axes, copy.Axes);
            Assert.AreEqual(setup.Highest, copy.Highest);
            Assert.AreEqual(setup.Deepest, copy.Deepest);
            Assert.AreEqual(setup.TopographyPath, copy.TopographyPath);
            Assert.AreEqual(setup.BathymetryPath, copy.BathymetryPath);
            Assert.IsNull(copy.VegetationPath);
            Assert.AreEqual("Mollweide", copy.TopographyProjection);
            Assert.AreEqual("Hammer", copy.BathymetryProjection);
            Assert.AreEqual("Sinusoidal", copy.VegetationProjection, "kept even with no map");
            Assert.IsFalse(copy.IsTopographySplit);
            Assert.IsTrue(copy.IsBathymetrySplit);
            CollectionAssert.AreEqual(setup.BathymetryTiles, copy.BathymetryTiles);
            Assert.IsTrue(copy.VegetationTiles.All(tile => tile == null));
            Assert.IsTrue(copy.IsTextured);
            Assert.IsFalse(copy.IsReliefShaded);
            Assert.AreEqual(33.5f, copy.ReliefExaggeration);
            Assert.AreEqual((-12.5f, 170f), (copy.ViewLatitude, copy.ViewLongitude));
            Assert.AreEqual(15000f, copy.ViewDistance);
            Assert.IsNull(RoundTrip(new WorldSetup(), Base, Base).ViewDistance, "none until a world is generated");
        }

        [TestMethod]
        public void MapPaths_AreStoredRelativeToTheFile_SoTheFolderCanMove()
        {
            WorldSetup setup = new WorldSetup() { TopographyPath = Path.Combine(Base, "maps", "topo.png") };
            string moved = Path.Combine(Path.GetTempPath(), "elsewhere", "worlds");

            using MemoryStream stream = new MemoryStream();
            setup.Save(stream, Base);
            StringAssert.Contains(Encoding.UTF8.GetString(stream.ToArray()), "path=\"maps" + Path.DirectorySeparatorChar + "topo.png\"");

            Assert.AreEqual(Path.Combine(moved, "maps", "topo.png"), RoundTrip(setup, Base, moved).TopographyPath);
        }

        [TestMethod]
        public void Save_UsesInvariantCulture()
        {
            System.Globalization.CultureInfo previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                using MemoryStream stream = new MemoryStream();
                new WorldSetup() { Tilt = 1.5f }.Save(stream, Base);

                StringAssert.Contains(Encoding.UTF8.GetString(stream.ToArray()), "<Tilt>1.5</Tilt>");
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = previous;
            }
        }

        [TestMethod]
        public void Load_MissingElementsTakeDefaults()
        {
            WorldSetup setup = Load("<World version=\"1\"/>");

            Assert.AreEqual(Geometry.Tetrahedron, setup.Geometry);
            Assert.AreEqual(6, setup.Resolution);
            Assert.IsTrue(setup.IsTopographyBrightHigh);
            Assert.IsFalse(setup.IsBathymetryBrightDeep);
            Assert.AreEqual("WGS84", setup.Ellipsoid, "files from before the ellipsoid was saved are of Earth");
            Assert.AreEqual(Geoids.WGS84, setup.Axes);
            Assert.AreEqual(8.848f, setup.Highest);
            Assert.AreEqual(8f, setup.Deepest);
            Assert.IsNull(setup.TopographyPath);
            Assert.AreEqual("PlateCarree", setup.TopographyProjection, "files from before projections were saved had only plate carrée maps");
            Assert.AreEqual("PlateCarree", setup.VegetationProjection);
            Assert.IsFalse(setup.IsTopographySplit || setup.IsBathymetrySplit || setup.IsVegetationSplit);
            Assert.HasCount(8, setup.TopographyTiles);
            Assert.IsFalse(setup.IsTextured);
            Assert.IsTrue(setup.IsReliefShaded, "the app's defaults for files from before views were saved");
            Assert.AreEqual(10f, setup.ReliefExaggeration);
            Assert.AreEqual((0f, 0f), (setup.ViewLatitude, setup.ViewLongitude));
            Assert.IsNull(setup.ViewDistance);
        }

        [TestMethod]
        public void Load_AnUnknownTile_IsRefused()
        {
            Assert.ThrowsExactly<InvalidDataException>(
                () => Load("<World version=\"1\"><Maps><Topography split=\"true\"><Tile name=\"E1\" path=\"x.png\"/></Topography></Maps></World>"));
        }

        [TestMethod]
        public void Clone_CopiesTheTiles_NotTheArrays()
        {
            WorldSetup setup = new WorldSetup();
            setup.TopographyTiles[0] = "a.png";

            WorldSetup copy = setup.Clone();
            copy.TopographyTiles[0] = "b.png";

            Assert.AreEqual("a.png", setup.TopographyTiles[0]);
        }

        [TestMethod]
        public void Load_APresetTakesItsOwnAxes()
        {
            WorldSetup setup = Load("<World version=\"1\"><Ellipsoid name=\"Mars\" a=\"1\" b=\"1\" c=\"1\"/></World>");

            Assert.AreEqual("Mars", setup.Ellipsoid);
            Assert.AreEqual(Geoid.FromAxes(3396.19f, 3396.19f, 3376.2f), setup.Axes);
        }

        [TestMethod]
        public void Load_AnUnknownPresetIsCustom_WithItsSavedAxes()
        {
            WorldSetup setup = Load("<World version=\"1\"><Ellipsoid name=\"Venus\" a=\"6051.8\" b=\"6051.8\" c=\"6051.8\"/></World>");

            Assert.AreEqual(ReferenceEllipsoids.Custom, setup.Ellipsoid);
            Assert.AreEqual(6051.8f, setup.Axes.C);
        }

        [TestMethod]
        [DataRow("<Ellipsoid name=\"Custom\" a=\"0\" b=\"1\" c=\"1\"/>")]
        [DataRow("<Ellipsoid name=\"Custom\" a=\"x\" b=\"1\" c=\"1\"/>")]
        [DataRow("<Ellipsoid name=\"Custom\" b=\"1\" c=\"1\"/>")]
        [DataRow("<Heights highest=\"0\" deepest=\"8\"/>")]
        [DataRow("<Heights highest=\"8\" deepest=\"-1\"/>")]
        [DataRow("<Heights highest=\"NaN\" deepest=\"8\"/>")]
        [DataRow("<View exaggeration=\"0.5\"/>")]
        [DataRow("<View exaggeration=\"51\"/>")]
        [DataRow("<View latitude=\"91\"/>")]
        [DataRow("<View longitude=\"-181\"/>")]
        [DataRow("<View distance=\"0\"/>")]
        [DataRow("<View distance=\"Infinity\"/>")]
        [DataRow("<View textured=\"maybe\"/>")]
        public void Load_RejectsInvalidShapes(string element)
        {
            Assert.ThrowsExactly<InvalidDataException>(() => Load("<World version=\"1\">" + element + "</World>"));
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(4)]
        [DataRow(12)]
        [DataRow(15)]
        public void Load_AcceptsTheWholeValidResolutionRange(int level)
        {
            // Outside the expected 5–11 the app warns, but the file still opens. 15 is too large to build for any
            // geometry; Generate explains that, so the user can lower it.
            Assert.AreEqual(level, Load($"<World version=\"1\"><Resolution>{level}</Resolution></World>").Resolution);
        }

        [TestMethod]
        [DataRow("not xml at all")]
        [DataRow("<Other version=\"1\"/>")]
        [DataRow("<World/>")]
        [DataRow("<World version=\"2\"/>")]
        [DataRow("<World version=\"1\"><Geometry>Torus</Geometry></World>")]
        [DataRow("<World version=\"1\"><Geometry>Unknown</Geometry></World>")]
        [DataRow("<World version=\"1\"><Geometry>42</Geometry></World>")]
        [DataRow("<World version=\"1\"><Resolution>99</Resolution></World>")]
        [DataRow("<World version=\"1\"><Resolution>0</Resolution></World>")]
        [DataRow("<World version=\"1\"><Resolution>16</Resolution></World>")]
        [DataRow("<World version=\"1\"><Resolution>six</Resolution></World>")]
        [DataRow("<World version=\"1\"><Resolution auto=\"maybe\">6</Resolution></World>")]
        [DataRow("<World version=\"1\"><Tilt>NaN</Tilt></World>")]
        [DataRow("<World version=\"1\"><Maps><Vegetation projection=\"Robinson\"/></Maps></World>")]
        [DataRow("<World version=\"1\"><Maps><Topography projection=\"plate carrée\"/></Maps></World>")]
        public void Load_RejectsInvalidFiles(string xml)
        {
            Assert.ThrowsExactly<InvalidDataException>(() => Load(xml));
        }
    }
}
