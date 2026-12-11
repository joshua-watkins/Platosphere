using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.World;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class WorldTabTests : FileTests
    {
        [ClassCleanup]
        public static void ReleasePackageFolders() => Platosphere.App.PackageWorkspace.Dispose();

        /// <summary>The settings' notifications; the undo history's aren't what these tests are about.</summary>
        private static List<string> RecordChanges(WorldTab tab)
        {
            List<string> changed = new List<string>();
            tab.PropertyChanged += (sender, e) => { if (e.PropertyName is not (nameof(WorldTab.CanUndo) or nameof(WorldTab.CanRedo))) changed.Add(e.PropertyName); };
            return changed;
        }

        [TestMethod]
        public void Title_IsTheNameIfSetOtherwiseWorldN()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            StringAssert.StartsWith(tab.Title, "World");
            string defaultTitle = tab.Title;
            Assert.AreEqual(tab.Title, tab.ToString(), "the accessible name is the title");

            tab.Name = "Pangaea";
            Assert.AreEqual("Pangaea", tab.Title);

            tab.Name = "  ";
            Assert.AreEqual(defaultTitle, tab.Title);
        }

        [TestMethod]
        public void NewTabsGetDifferentTitles()
        {
            Assert.AreNotEqual(new WorldTab(Geometry.Cube).Title, new WorldTab(Geometry.Cube).Title);
        }

        [TestMethod]
        public void ResolutionWarning_DependsOnLevelAndGeometry()
        {
            WorldTab tab = new WorldTab(Geometry.Icosahedron) { Resolution = 6 };
            Assert.IsNull(tab.ResolutionWarning);
            Assert.IsFalse(tab.HasResolutionWarning);

            tab.Resolution = 3;
            StringAssert.Contains(tab.ResolutionWarning, "coarse");

            tab.Resolution = 12;
            StringAssert.Contains(tab.ResolutionWarning, "Above the usual 5–11");

            tab.Resolution = 13; // Too many triangles for an icosahedron.
            StringAssert.Contains(tab.ResolutionWarning, "at most");
            StringAssert.Contains(tab.ResolutionWarning, "Lower the resolution");

            tab.Geometry = Geometry.Tetrahedron; // 13 fits a tetrahedron, but is still above the usual range.
            StringAssert.Contains(tab.ResolutionWarning, "Above the usual");
        }

        [TestMethod]
        public void ResolutionWarning_IsReportedWhenResolutionOrGeometryChanges()
        {
            WorldTab tab = new WorldTab(Geometry.Icosahedron);
            List<string> changed = RecordChanges(tab);

            tab.Resolution = 12;
            tab.Resolution = 12; // No change, no notification.
            tab.Geometry = Geometry.Dodecahedron;

            CollectionAssert.AreEqual(new[]
            {
                "IsDirty", "Resolution", "ResolutionWarning", "HasResolutionWarning", // The first change is unsaved.
                "Geometry", "GeometryName", "PreviewMesh", "ResolutionWarning", "HasResolutionWarning",
            }, changed);
        }

        [TestMethod]
        public void PreviewMesh_IsTheChosenSolid()
        {
            WorldTab tab = new WorldTab(Geometry.Tetrahedron);
            Assert.AreEqual(4, tab.PreviewMesh.VertexCount);
            Assert.AreEqual(4 * 3, tab.PreviewMesh.IndexCount);

            tab.GeometryName = "Cube"; // 8 corners and 6 face centres; 24 triangles.
            Assert.AreEqual(14, tab.PreviewMesh.VertexCount);
            Assert.AreEqual(24 * 3, tab.PreviewMesh.IndexCount);

            tab.GeometryName = "Icosahedron";
            Assert.AreEqual(12, tab.PreviewMesh.VertexCount);
        }

        [TestMethod]
        public void SliderRangeIsWorldsValidRange()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            Assert.AreEqual(World.MinResolution, tab.MinResolution);
            Assert.AreEqual(World.MaxResolution, tab.MaxResolution);
        }

        [TestMethod]
        public void Generate_IsDisabledUntilATopographyMapIsLoaded()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            Assert.IsFalse(tab.IsTopographyLoaded);
            Assert.IsFalse(tab.GenerateWorld.CanExecute(null));
            Assert.IsFalse(tab.IsGenerating);
        }

        [TestMethod]
        public void GeometryName_SelectsTheBase()
        {
            WorldTab tab = new WorldTab(Geometry.Tetrahedron);
            CollectionAssert.AreEqual(new[] { "Tetrahedron", "Stacked tetrahedron", "Cube", "Octahedron", "Dodecahedron", "Icosahedron", "Latitude-longitude grid" }, tab.BaseGeometries);

            tab.GeometryName = "Cube";
            Assert.AreEqual(Geometry.Cube, tab.Geometry);
            Assert.AreEqual("Cube", tab.GeometryName);

            tab.GeometryName = "Stacked tetrahedron";
            Assert.AreEqual(Geometry.StackedTetrahedron, tab.Geometry);
            Assert.AreEqual(5, tab.PreviewMesh.VertexCount, "two poles and three on the equator");
            Assert.AreEqual(6 * 3, tab.PreviewMesh.IndexCount);

            tab.GeometryName = "Torus"; // Not a geometry: ignored.
            Assert.AreEqual(Geometry.StackedTetrahedron, tab.Geometry);
            tab.GeometryName = "Projection"; // Not a shown name: ignored.
            Assert.AreEqual(Geometry.StackedTetrahedron, tab.Geometry);

            tab.GeometryName = "Latitude-longitude grid"; // A world from maps can use the grid.
            Assert.AreEqual(Geometry.Projection, tab.Geometry);
            Assert.AreEqual("Latitude-longitude grid", tab.GeometryName);
        }

        [TestMethod]
        public void TiltAndBathymetryNotifyOnlyOnChange()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            List<string> changed = RecordChanges(tab);

            tab.Tilt = 23;
            tab.Tilt = 23;
            tab.IsBathymetryBrightDeep = true;
            tab.IsBathymetryBrightDeep = true;

            CollectionAssert.AreEqual(new[] { "IsDirty", "Tilt", "IsBathymetryBrightDeep" }, changed);
        }

        [TestMethod]
        public void AutoResolutionAndSplitMapsHaveOpposites()
        {
            WorldTab tab = new WorldTab(Geometry.Cube) { IsAutoResolution = true };
            tab.BathymetryPicker.IsSplit = true;
            Assert.IsFalse(tab.IsManualResolution);
            Assert.IsFalse(tab.BathymetryPicker.IsSingle);
            Assert.IsTrue(tab.TopographyPicker.IsSingle, "split is per map");
        }

        [TestMethod]
        public void ToSetup_HasEverySetting()
        {
            WorldTab tab = new WorldTab(Geometry.Octahedron)
            {
                Name = "Setup test",
                Resolution = 9,
                IsAutoResolution = true,
                Tilt = -7.5f,
                IsTopographyBrightHigh = false,
                IsBathymetryBrightDeep = true,
                EllipsoidName = "Moon",
                Highest = 12,
            };

            WorldSetup setup = tab.ToSetup();

            Assert.AreEqual("Setup test", setup.Name);
            Assert.AreEqual(Geometry.Octahedron, setup.Geometry);
            Assert.AreEqual(9, setup.Resolution);
            Assert.IsTrue(setup.IsAutoResolution);
            Assert.AreEqual(-7.5f, setup.Tilt);
            Assert.IsFalse(setup.IsTopographyBrightHigh);
            Assert.IsTrue(setup.IsBathymetryBrightDeep);
            Assert.AreEqual("Moon", setup.Ellipsoid);
            Assert.AreEqual(1737.4f, setup.Axes.A);
            Assert.AreEqual(12f, setup.Highest);
            Assert.AreEqual(9.178f, setup.Deepest, "the Moon's own");
            Assert.IsNull(setup.TopographyPath, "no maps loaded");
        }

        [TestMethod]
        [DataRow("world.pwd", true)]
        [DataRow("WORLD.PWD", true)]
        [DataRow("world.ptw", true)]
        [DataRow("WORLD.PTW", true)]
        [DataRow("world.xwd", false)]
        [DataRow("world.xtw", false)]
        [DataRow("world", false)]
        public void IsPackage(string path, bool expected)
        {
            Assert.AreEqual(expected, WorldTab.IsPackage(path));
        }

        [TestMethod]
        public async Task SaveAndOpen_Setup()
        {
            WorldTab tab = new WorldTab(Geometry.Dodecahedron) { Resolution = 7, Tilt = 12 };
            string path = PathOf("My world.xwd");

            await tab.SaveAsync(path);

            Assert.AreEqual(path, tab.SaveFilePath);
            Assert.AreEqual("My world", tab.Title, "an unnamed world takes its file's name");
            Assert.IsFalse(File.Exists(path + ".tmp"));

            (WorldTab opened, List<string> problems) = await WorldTab.OpenAsync(path);
            Assert.IsEmpty(problems);
            Assert.AreEqual(Geometry.Dodecahedron, opened.Geometry);
            Assert.AreEqual(7, opened.Resolution);
            Assert.AreEqual(12f, opened.Tilt);
            Assert.AreEqual(path, opened.SaveFilePath);
            Assert.AreEqual("My world", opened.Title);
        }

        [TestMethod]
        public async Task SaveAndOpen_Package()
        {
            WorldTab tab = new WorldTab(Geometry.Cube) { Name = "Shared", Resolution = 8 };
            string path = PathOf("shared.pwd");

            await tab.SaveAsync(path);

            using (ZipArchive archive = ZipFile.OpenRead(path))
                Assert.IsNotNull(archive.GetEntry("world.xwd"));
            Assert.AreEqual("Shared", tab.Title, "a named world keeps its name as the title");

            (WorldTab opened, List<string> problems) = await WorldTab.OpenAsync(path);
            Assert.IsEmpty(problems);
            Assert.AreEqual("Shared", opened.Name);
            Assert.AreEqual(Geometry.Cube, opened.Geometry);
            Assert.AreEqual(8, opened.Resolution);
        }

        [TestMethod]
        public async Task Open_KeepsLevelsOutsideTheExpectedRange()
        {
            File.WriteAllText(PathOf("big.xwd"), "<World version=\"1\"><Geometry>Icosahedron</Geometry><Resolution>14</Resolution></World>");

            (WorldTab tab, _) = await WorldTab.OpenAsync(PathOf("big.xwd"));

            Assert.AreEqual(14, tab.Resolution, "not clamped: the warning explains it instead");
            Assert.IsTrue(tab.HasResolutionWarning);
        }

        [TestMethod]
        public async Task Open_ListsMapsThatCantBeLoaded()
        {
            File.WriteAllText(PathOf("missing.xwd"),
                "<World version=\"1\"><Name>Lost</Name><Maps><Topography path=\"nowhere.png\"/><Vegetation path=\"gone.png\"/></Maps></World>");

            (WorldTab tab, List<string> problems) = await WorldTab.OpenAsync(PathOf("missing.xwd"));

            Assert.AreEqual("Lost", tab.Title, "the tab still opens");
            Assert.HasCount(2, problems);
            StringAssert.Contains(problems[0], "topography");
            StringAssert.Contains(problems[0], "nowhere.png");
            StringAssert.Contains(problems[1], "vegetation");
            Assert.IsFalse(tab.IsTopographyLoaded);
        }

        [TestMethod]
        public async Task Open_RejectsFilesThatArentWorlds()
        {
            File.WriteAllText(PathOf("bad.xwd"), "not a world");
            File.WriteAllText(PathOf("bad.pwd"), "not a zip");

            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => WorldTab.OpenAsync(PathOf("bad.xwd")));
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => WorldTab.OpenAsync(PathOf("bad.pwd")));
        }

        [TestMethod]
        public async Task SavingAPackagedWorldAsASetupCopiesItsMapsBesideIt()
        {
            // A map that came out of a package lives in the app's temporary workspace.
            string extracted = Path.Combine(Platosphere.App.PackageWorkspace.CreateFolder(), "topography.png");
            File.WriteAllText(extracted, "map");
            WorldTab tab = new WorldTab(Geometry.Cube);
            tab.TopographyPicker.Relocate(extracted);

            File.WriteAllText(PathOf("Earth topography.png"), "someone else's file");
            await tab.SaveAsync(PathOf("Earth.xwd"));

            string copy = PathOf("Earth topography (2).png");
            Assert.AreEqual(copy, tab.TopographyPicker.FilePath, "the tab now uses the copy");
            Assert.AreEqual("map", File.ReadAllText(copy));
            Assert.AreEqual("someone else's file", File.ReadAllText(PathOf("Earth topography.png")));
            using FileStream setup = File.OpenRead(PathOf("Earth.xwd"));
            Assert.AreEqual(copy, WorldSetup.Load(setup, Folder).TopographyPath);
        }

        [TestMethod]
        public async Task SavingASetupLeavesOtherMapsWhereTheyAre()
        {
            File.WriteAllText(PathOf("mine.png"), "map");
            WorldTab tab = new WorldTab(Geometry.Cube);
            tab.TopographyPicker.Relocate(PathOf("mine.png"));

            await tab.SaveAsync(PathOf("world.xwd"));

            Assert.AreEqual(PathOf("mine.png"), tab.TopographyPicker.FilePath);
            Assert.HasCount(2, Directory.GetFiles(Folder));
        }

        [TestMethod]
        public async Task AFailedSaveLeavesThePreviousFileIntact()
        {
            string path = PathOf("world.xwd");
            File.WriteAllText(path, "previous");
            WorldTab tab = new WorldTab(Geometry.Cube);

            // Locked, so it can't be replaced. Windows reports that as access denied rather than an IOException.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Exception e = await Assert.ThrowsAsync<Exception>(() => tab.SaveAsync(path));
                Assert.IsTrue(e is IOException or UnauthorizedAccessException, e.GetType().Name);
            }

            Assert.AreEqual("previous", File.ReadAllText(path));
            Assert.IsFalse(File.Exists(path + ".tmp"), "the temporary file is cleaned up");
            Assert.IsNull(tab.SaveFilePath, "a failed save doesn't change the tab's file");
        }

        [TestMethod]
        public async Task ExportNeedsAGeneratedWorld()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            Assert.IsNull(tab.GeneratedWorld);
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => tab.ExportObjAsync(PathOf("world.obj")));
        }
    }
}
