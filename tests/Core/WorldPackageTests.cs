using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class WorldPackageTests
    {
        private string folder;

        [TestInitialize]
        public void CreateFolder()
        {
            folder = Path.Combine(Path.GetTempPath(), "Platosphere.Core.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TestCleanup]
        public void DeleteFolder() => Directory.Delete(folder, recursive: true);

        private string PathOf(string name) => Path.Combine(folder, name);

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
            IsTopographyBrightHigh = false,
            IsBathymetryBrightDeep = true,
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
            Assert.AreEqual(original.IsTopographyBrightHigh, copy.IsTopographyBrightHigh);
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
        public void Tiles_ArePackedAndExtractedUnderFixedNames()
        {
            WorldSetup setup = new WorldSetup { IsBathymetrySplit = true };
            setup.BathymetryTiles[0] = WriteFile(Path.Combine("gebco", "gebco_A1.png"), Bytes(4));
            setup.BathymetryTiles[7] = WriteFile(Path.Combine("gebco", "gebco_D2.tif"), Bytes(5));

            byte[] package = Package(setup);
            WorldSetup copy = Unpack(package);

            using (ZipArchive archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
                CollectionAssert.AreEqual(new[] { "world.xwd", "maps/bathymetry-A1.png", "maps/bathymetry-D2.tif" },
                    archive.Entries.Select(e => e.FullName).ToArray());
            Assert.IsTrue(copy.IsBathymetrySplit);
            Assert.AreEqual(Path.Combine(folder, "extracted", "bathymetry-D2.tif"), copy.BathymetryTiles[7]);
            CollectionAssert.AreEqual(Bytes(4), File.ReadAllBytes(copy.BathymetryTiles[0]));
            Assert.IsNull(copy.BathymetryTiles[1]);
        }

        [TestMethod]
        public void Save_LayoutIsSetupThenUncompressedMaps()
        {
            using ZipArchive archive = new ZipArchive(new MemoryStream(Package(FullSetup())), ZipArchiveMode.Read);

            CollectionAssert.AreEqual(
                new[] { "world.xwd", "maps/topography.png", "maps/bathymetry.jpg", "maps/vegetation.tif" },
                archive.Entries.Select(e => e.FullName).ToArray());
            foreach (ZipArchiveEntry map in archive.Entries.Skip(1))
                Assert.AreEqual(map.Length, map.CompressedLength, $"{map.FullName} should be stored, not deflated");

            using StreamReader reader = new StreamReader(archive.GetEntry("world.xwd").Open());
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
        public void Load_ReadsAPackageSavedBeforeTheExtensionsChanged()
        {
            // Packages saved as .ptw hold their setup as world.xtw.
            byte[] package = Zip(
                ("world.xtw", "<World version=\"1\"><Tilt>12</Tilt><Maps><Topography path=\"maps/topography.png\"/></Maps></World>"),
                ("maps/topography.png", "x"));

            WorldSetup setup = Unpack(package);

            Assert.AreEqual(12f, setup.Tilt);
            Assert.AreEqual(Path.Combine(folder, "extracted", "topography.png"), setup.TopographyPath);
        }

        [TestMethod]
        public void Load_RejectsAnInvalidSetup()
        {
            Assert.ThrowsExactly<InvalidDataException>(() => Unpack(Zip(("world.xwd", "<World version=\"1\"><Resolution>99</Resolution></World>"))));
        }

        [TestMethod]
        public void Load_RejectsAMissingMap()
        {
            byte[] package = Zip(("world.xwd", "<World version=\"1\"><Maps><Topography path=\"maps/topography.png\"/></Maps></World>"));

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
                ("world.xwd", $"<World version=\"1\"><Maps><Topography path=\"{mapPath}\"/></Maps></World>"),
                (mapPath, "x"));

            Assert.ThrowsExactly<InvalidDataException>(() => Unpack(package));
            Assert.IsFalse(File.Exists(Path.Combine(folder, "outside.png")));
        }

        [TestMethod]
        public void Load_WritesUnusualExtensionsUnderASafeName()
        {
            byte[] package = Zip(
                ("world.xwd", "<World version=\"1\"><Maps><Topography path=\"maps/map.p ng\"/></Maps></World>"),
                ("maps/map.p ng", "x"));

            WorldSetup setup = Unpack(package);

            Assert.AreEqual(Path.Combine(folder, "extracted", "topography"), setup.TopographyPath);
        }

        /// <summary>Exactly what Load counts against the limit: the setup entry plus every map.</summary>
        private static long ExtractedSize(byte[] package)
        {
            using ZipArchive archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
            return archive.Entries.Sum(e => e.Length);
        }

        [TestMethod]
        public void Save_RefusesPackagesOverTheLimitBeforeWritingAnything()
        {
            WorldSetup setup = FullSetup(); // Three 5000-byte maps.
            using MemoryStream output = new MemoryStream();

            InvalidOperationException e = Assert.ThrowsExactly<InvalidOperationException>(
                () => WorldPackage.Save(output, setup, maxExtractedSize: 10_000));

            Assert.AreEqual(0, output.Length);
            StringAssert.Contains(e.Message, ".xwd", "the message suggests the alternative");
        }

        [TestMethod]
        public void SaveAndLoadAgreeExactlyOnTheLimit()
        {
            // Whatever Save accepts, Load must too, or the app could write a package it then refuses to open.
            WorldSetup setup = FullSetup();
            long size = ExtractedSize(Package(setup));

            using MemoryStream atLimit = new MemoryStream();
            WorldPackage.Save(atLimit, setup, size);
            atLimit.Position = 0;
            Assert.IsNotNull(WorldPackage.Load(atLimit, PathOf("at limit"), size));

            using MemoryStream overLimit = new MemoryStream();
            Assert.ThrowsExactly<InvalidOperationException>(() => WorldPackage.Save(overLimit, setup, size - 1));
            atLimit.Position = 0;
            Assert.ThrowsExactly<InvalidDataException>(() => WorldPackage.Load(atLimit, PathOf("over limit"), size - 1));
        }

        [TestMethod]
        public void Load_StopsAtTheLimitAndRemovesThePartialMap()
        {
            byte[] package = Package(FullSetup());
            long setupSize = ExtractedSize(package) - 3 * 5000;
            string into = PathOf("limited");

            // Room for the setup, the topography map and part of the bathymetry map.
            InvalidDataException e = Assert.ThrowsExactly<InvalidDataException>(
                () => WorldPackage.Load(new MemoryStream(package), into, setupSize + 5000 + 100));

            StringAssert.Contains(e.Message, "GB");
            Assert.IsTrue(File.Exists(Path.Combine(into, "topography.png")));
            Assert.IsFalse(File.Exists(Path.Combine(into, "bathymetry.jpg")), "no partial map is left behind");
            Assert.IsFalse(File.Exists(Path.Combine(into, "vegetation.tif")));
        }

        [TestMethod]
        public void Load_CountsTheSetupTowardsTheLimit()
        {
            // A setup entry that expands enormously is refused too, before it's parsed.
            string padding = new string(' ', 50_000);
            byte[] package = Zip(("world.xwd", "<World version=\"1\">" + padding + "</World>"));

            Assert.ThrowsExactly<InvalidDataException>(() => WorldPackage.Load(new MemoryStream(package), PathOf("x"), 10_000));
            Assert.IsNotNull(WorldPackage.Load(new MemoryStream(package), PathOf("y"), 100_000));
        }

        [TestMethod]
        public void Save_RefusesMapsOverOneGB()
        {
            // The real limit, with a 1.5 GB map. SetLength makes the file without writing its contents, and Save
            // refuses on the size alone, before reading any of it.
            string huge = PathOf("huge.png");
            using (FileStream file = File.Create(huge))
                file.SetLength(3L << 29);
            WorldSetup setup = new WorldSetup() { TopographyPath = huge };
            using MemoryStream output = new MemoryStream();

            InvalidOperationException e = Assert.ThrowsExactly<InvalidOperationException>(() => WorldPackage.Save(output, setup));

            // A GB here is 2^30 bytes, as Windows Explorer counts it, so the limit reads "1 GB", not "1.07 GB".
            StringAssert.Contains(e.Message, "total 1.5 GB");
            StringAssert.Contains(e.Message, "at most 1 GB");
            Assert.AreEqual(0, output.Length);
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
