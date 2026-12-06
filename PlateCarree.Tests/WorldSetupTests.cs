using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model;
using PlateCarree.Model.World;

namespace PlateCarree.Tests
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
                IsBathymetryBrightDeep = false,
                TopographyPath = Path.Combine(Base, "topo.png"),
                BathymetryPath = Path.Combine(Base, "maps", "bath.png"),
                VegetationPath = null,
            };

            WorldSetup copy = RoundTrip(setup, Base, Base);

            Assert.AreEqual(setup.Name, copy.Name);
            Assert.AreEqual(setup.Geometry, copy.Geometry);
            Assert.AreEqual(setup.Resolution, copy.Resolution);
            Assert.AreEqual(setup.IsAutoResolution, copy.IsAutoResolution);
            Assert.AreEqual(setup.Tilt, copy.Tilt);
            Assert.AreEqual(setup.IsTopographyBrightHigh, copy.IsTopographyBrightHigh);
            Assert.AreEqual(setup.IsBathymetryBrightDeep, copy.IsBathymetryBrightDeep);
            Assert.AreEqual(setup.TopographyPath, copy.TopographyPath);
            Assert.AreEqual(setup.BathymetryPath, copy.BathymetryPath);
            Assert.IsNull(copy.VegetationPath);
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
            Assert.IsTrue(setup.IsBathymetryBrightDeep);
            Assert.IsNull(setup.TopographyPath);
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
        public void Load_RejectsInvalidFiles(string xml)
        {
            Assert.ThrowsExactly<InvalidDataException>(() => Load(xml));
        }
    }
}
