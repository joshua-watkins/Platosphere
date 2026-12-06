using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model;
using PlateCarree.Model.World;

namespace PlateCarree.Tests
{
    [TestClass]
    public class WorldPackageTests
    {
        private string folder;

        [TestInitialize]
        public void CreateFolder()
        {
            folder = Path.Combine(Path.GetTempPath(), "PlateCarree.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TestCleanup]
        public void DeleteFolder() => Directory.Delete(folder, recursive: true);

        private string WriteFile(string name, byte[] content)
        {
            string path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, content);
            return path;
        }

        private static byte[] Bytes(int seed, int length = 5000)
        {
            Random random = new Random(seed);
            byte[] bytes = new byte[length];
            random.NextBytes(bytes);
            return bytes;
        }

        private WorldSetup FullSetup() => new WorldSetup()
        {
            Name = "Packed <world> & co",
            Geometry = Geometry.Dodecahedron,
            Resolution = 9,
            IsAutoResolution = true,
            Tilt = -12.5f,
            IsBathymetryBrightDeep = false,
            TopographyPath = WriteFile(Path.Combine("source", "Elevation.PNG"), Bytes(1)),
            BathymetryPath = WriteFile(Path.Combine("source", "deep", "sea.jpg"), Bytes(2)),
            VegetationPath = WriteFile(Path.Combine("other", "plants.tif"), Bytes(3)),
        };

        private static byte[] Package(WorldSetup setup)
        {
            using MemoryStream stream = new MemoryStream();
            WorldPackage.Save(stream, setup);
            return stream.ToArray();
        }

        private WorldSetup Unpack(byte[] package, string into = "extracted")
        {
            using MemoryStream stream = new MemoryStream(package);
            return WorldPackage.Load(stream, Path.Combine(folder, into));
        }

        /// <summary>A zip with the given entries, for testing what Load does with packages it didn't write.</summary>
        private static byte[] Zip(params (string Name, string Content)[] entries)
        {
            using MemoryStream stream = new MemoryStream();
            using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
                foreach ((string name, string content) in entries)
                    using (Stream entry = archive.CreateEntry(name).Open())
                        entry.Write(Encoding.UTF8.GetBytes(content));
            return stream.ToArray();
        }

        [TestMethod]
        public void RoundTrip_KeepsSettingsAndMapContents()
        {
            WorldSetup original = FullSetup();

            WorldSetup copy = Unpack(Package(original));

            Assert.AreEqual(original.Name, copy.Name);
            Assert.AreEqual(original.Geometry, copy.Geometry);
            Assert.AreEqual(original.Resolution, copy.Resolution);
            Assert.AreEqual(original.IsAutoResolution, copy.IsAutoResolution);
            Assert.AreEqual(original.Tilt, copy.Tilt);
            Assert.AreEqual(original.IsBathymetryBrightDeep, copy.IsBathymetryBrightDeep);
            CollectionAssert.AreEqual(File.ReadAllBytes(original.TopographyPath), File.ReadAllBytes(copy.TopographyPath));
            CollectionAssert.AreEqual(File.ReadAllBytes(original.BathymetryPath), File.ReadAllBytes(copy.BathymetryPath));
            CollectionAssert.AreEqual(File.ReadAllBytes(original.VegetationPath), File.ReadAllBytes(copy.VegetationPath));
        }

        [TestMethod]
        public void Load_ExtractsMapsIntoTheFolderUnderFixedNames()
        {
            WorldSetup copy = Unpack(Package(FullSetup()), into: "new folder");

            string extracted = Path.Combine(folder, "new folder");
            Assert.AreEqual(Path.Combine(extracted, "topography.png"), copy.TopographyPath);
            Assert.AreEqual(Path.Combine(extracted, "bathymetry.jpg"), copy.BathymetryPath);
            Assert.AreEqual(Path.Combine(extracted, "vegetation.tif"), copy.VegetationPath);
            Assert.AreEqual(3, Directory.GetFiles(extracted).Length);
        }

        [TestMethod]
        public void Save_LayoutIsSetupThenUncompressedMaps()
        {
            using ZipArchive archive = new ZipArchive(new MemoryStream(Package(FullSetup())), ZipArchiveMode.Read);

            CollectionAssert.AreEqual(
                new[] { "world.xtw", "maps/topography.png", "maps/bathymetry.jpg", "maps/vegetation.tif" },
                archive.Entries.Select(e => e.FullName).ToArray());
            foreach (ZipArchiveEntry map in archive.Entries.Skip(1))
                Assert.AreEqual(map.Length, map.CompressedLength, $"{map.FullName} should be stored, not deflated");

            using StreamReader reader = new StreamReader(archive.GetEntry("world.xtw").Open());
            string xml = reader.ReadToEnd();
            StringAssert.Contains(xml, "path=\"maps/topography.png\"");
            Assert.DoesNotContain(folder, xml, "No path from the saving machine should leak into the package.");
        }

        [TestMethod]
        public void Save_DoesNotChangeTheSetup()
        {
            WorldSetup setup = FullSetup();
            string topography = setup.TopographyPath;

            Package(setup);

            Assert.AreEqual(topography, setup.TopographyPath);
        }

        [TestMethod]
        public void MapsAreOptional()
        {
            WorldSetup setup = FullSetup();
            setup.BathymetryPath = null;
            setup.VegetationPath = null;

            WorldSetup copy = Unpack(Package(setup));

            Assert.IsNotNull(copy.TopographyPath);
            Assert.IsNull(copy.BathymetryPath);
            Assert.IsNull(copy.VegetationPath);
        }

        [TestMethod]
        public void Save_FailsIfAMapIsMissing()
        {
            WorldSetup setup = FullSetup();
            setup.VegetationPath = Path.Combine(folder, "gone.png");

            Assert.ThrowsExactly<FileNotFoundException>(() => Package(setup));
        }

        [TestMethod]
        public void Load_RejectsDataThatIsntAZip()
        {
            Assert.ThrowsExactly<InvalidDataException>(() => Unpack(Encoding.UTF8.GetBytes("<World version=\"1\"/>")));
        }

        [TestMethod]
        public void Load_RejectsAZipWithoutASetup()
        {
            Assert.ThrowsExactly<InvalidDataException>(() => Unpack(Zip(("maps/topography.png", "x"))));
        }

        [TestMethod]
        public void Load_RejectsAnInvalidSetup()
        {
            Assert.ThrowsExactly<InvalidDataException>(() => Unpack(Zip(("world.xtw", "<World version=\"1\"><Resolution>99</Resolution></World>"))));
        }

        [TestMethod]
        public void Load_RejectsAMissingMap()
        {
            byte[] package = Zip(("world.xtw", "<World version=\"1\"><Maps><Topography path=\"maps/topography.png\"/></Maps></World>"));

            Assert.ThrowsExactly<InvalidDataException>(() => Unpack(package));
        }

        [TestMethod]
        [DataRow("../outside.png")]
        [DataRow("maps/../../outside.png")]
        [DataRow("C:/outside.png")]
        [DataRow("maps\\..\\outside.png")]
        [DataRow("elsewhere/topography.png")]
        public void Load_RejectsMapsOutsideTheMapsFolder(string mapPath)
        {
            // A package is untrusted input: a crafted path must not reach outside the extraction folder.
            byte[] package = Zip(
                ("world.xtw", $"<World version=\"1\"><Maps><Topography path=\"{mapPath}\"/></Maps></World>"),
                (mapPath, "x"));

            Assert.ThrowsExactly<InvalidDataException>(() => Unpack(package));
            Assert.IsFalse(File.Exists(Path.Combine(folder, "outside.png")));
        }

        [TestMethod]
        public void Load_WritesUnusualExtensionsUnderASafeName()
        {
            byte[] package = Zip(
                ("world.xtw", "<World version=\"1\"><Maps><Topography path=\"maps/map.p ng\"/></Maps></World>"),
                ("maps/map.p ng", "x"));

            WorldSetup setup = Unpack(package);

            Assert.AreEqual(Path.Combine(folder, "extracted", "topography"), setup.TopographyPath);
        }

        [TestMethod]
        public void Clone_IsIndependent()
        {
            WorldSetup setup = FullSetup();
            WorldSetup clone = setup.Clone();
            clone.Name = "Other";
            clone.TopographyPath = null;

            Assert.AreEqual("Packed <world> & co", setup.Name);
            Assert.IsNotNull(setup.TopographyPath);
        }
    }
}
