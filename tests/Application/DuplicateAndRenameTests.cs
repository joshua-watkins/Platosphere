using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Procedural;
using Platosphere.Core.Model.World;
using Platosphere.Rendering;
using Platosphere.State;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    /// <summary>World > Duplicate and World > Rename, and the shared package folder a duplicate needs.</summary>
    [TestClass]
    public class DuplicateAndRenameTests : FileTests
    {
        private static WorldTab NewProcedural()
            => new WorldTab(Geometry.Cube, new ProceduralSettings { Seed = 12, ErosionPasses = 2 }) { Resolution = 3, Tilt = 10 };

        private static WorldTab FromMaps()
        {
            WorldTab tab = new WorldTab(Geometry.Octahedron) { Resolution = 2 };
            tab.TopographyPicker.UseMap(new MapImage(4, 2, new byte[4 * 2 * 4], Core.Model.Projection.Projections.PlateCarree), null);
            return tab;
        }

        [TestMethod]
        public void Duplicate_HasTheSameSettings_AsANewUnsavedWorld()
        {
            WorldTab tab = NewProcedural();
            tab.Name = "Pangaea";
            tab.PlateCount = 9;
            tab.ExportSettings.Format = ExportFormat.Svg;

            WorldTab copy = tab.Duplicate();

            Assert.AreEqual(tab.Procedural, copy.Procedural);
            Assert.AreEqual((tab.Geometry, tab.Resolution, tab.Tilt), (copy.Geometry, copy.Resolution, copy.Tilt));
            Assert.AreEqual("Pangaea copy", copy.Name);
            Assert.AreEqual("Pangaea copy", copy.Title);
            Assert.IsNull(copy.SaveFilePath, "never saved");
            Assert.IsFalse(copy.IsDirty, "nothing to lose: the original has it all");
            Assert.IsFalse(copy.CanUndo, "its history starts here");
            Assert.AreEqual(ExportFormat.Svg, copy.ExportSettings.Format);

            copy.Seed = 13;
            Assert.IsTrue(copy.IsDirty);
            Assert.AreEqual(12, tab.Seed, "the two are separate");
            copy.Undo.Execute();
            Assert.AreEqual(12, copy.Seed);
            Assert.IsFalse(copy.IsDirty);
        }

        [TestMethod]
        public void Duplicate_WithoutAName_IsNamedAfterTheTab()
        {
            WorldTab tab = FromMaps();
            WorldTab copy = tab.Duplicate();
            Assert.AreEqual(tab.Title + " copy", copy.Title);
            Assert.AreSame(tab.TopographyPicker.Map, copy.TopographyPicker.Map, "the same decoded map, not read again");
            Assert.IsTrue(copy.GenerateWorld.CanExecute(null));
        }

        [TestMethod]
        public async Task Duplicate_OfAGeneratedWorld_GeneratesWhenShown_WithTheSameView()
        {
            WorldTab tab = NewProcedural();
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            tab.Camera = renderer.Camera;
            tab.Renderer = renderer;
            await tab.GenerateWorld.ExecuteAsync(renderer);
            renderer.Camera.Latitude = 30;
            renderer.Camera.Longitude = -60;
            renderer.Camera.Radius = renderer.Camera.MinRadius + 500;

            WorldTab copy = tab.Duplicate();
            Assert.IsNull(copy.GeneratedWorld, "not until it's shown");
            using MeshRenderer shown = new MeshRenderer(useSoftwareDevice: true);
            copy.Camera = shown.Camera;
            copy.Renderer = shown;
            await copy.GeneratingOnOpen;

            CollectionAssert.AreEqual(tab.GeneratedWorld.GetElevations(), copy.GeneratedWorld.GetElevations());
            Assert.AreEqual((30f, -60f), (shown.Camera.Latitude, shown.Camera.Longitude));
            Assert.AreEqual(renderer.Camera.Radius, shown.Camera.Radius, 0.01f);
        }

        [TestMethod]
        public void Duplicate_OfAWorldNeverGenerated_WaitsForGenerate()
        {
            WorldTab copy = NewProcedural().Duplicate();
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            copy.Renderer = renderer;
            Assert.IsFalse(copy.IsGenerating);
        }

        [TestMethod]
        public void Main_DuplicateTab_OpensTheCopyBesideIt_AndShowsIt()
        {
            Main main = new Main();
            WorldTab first = NewProcedural(), second = FromMaps();
            main.OpenTabs.Add(first);
            main.OpenTabs.Add(second);
            main.ActiveTab = second;

            main.DuplicateTab.Execute(first); // A tab's own menu.

            Assert.HasCount(3, main.OpenTabs);
            Assert.AreSame(first, main.OpenTabs[0]);
            Assert.AreEqual(first.Title + " copy", main.OpenTabs[1].Title);
            Assert.AreSame(main.OpenTabs[1], main.ActiveTab);

            main.DuplicateTab.Execute(null); // World > Duplicate: the active tab.
            Assert.HasCount(4, main.OpenTabs);
            Assert.AreEqual(first.Title + " copy copy", main.OpenTabs[2].Title);
        }

        [TestMethod]
        public void Main_DuplicateAndRename_OnlyForWorlds()
        {
            Main main = new Main();
            Assert.IsFalse(main.DuplicateTab.CanExecute(null), "no tab");
            Assert.IsFalse(main.RenameTab.CanExecute(null));
            main.NewTab.Execute();
            Assert.IsFalse(main.DuplicateTab.CanExecute(null), "a New tab");

            int changes = 0;
            main.DuplicateTab.CanExecuteChanged += (sender, e) => changes++;
            WorldTab tab = FromMaps();
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            Assert.IsTrue(main.DuplicateTab.CanExecute(null));
            Assert.IsTrue(main.RenameTab.CanExecute(null));
            Assert.IsGreaterThanOrEqualTo(1, changes);
        }

        [TestMethod]
        public void Main_RenameTab_ShowsTheTab_AndAsksItsViewForTheName()
        {
            Main main = new Main();
            WorldTab first = FromMaps(), second = FromMaps();
            main.OpenTabs.Add(first);
            main.OpenTabs.Add(second);
            main.ActiveTab = second;
            int asked = 0;
            first.RenameRequested += (sender, e) =>
            {
                Assert.AreSame(first, main.ActiveTab, "shown first, so its Name box is on screen");
                asked++;
            };

            main.RenameTab.Execute(first);

            Assert.AreEqual(1, asked);
        }

        [TestMethod]
        public async Task Duplicate_OfAPackagedWorld_KeepsItsMapsUntilBothClose()
        {
            File.WriteAllBytes(PathOf("topo.png"), new byte[] { 1, 2, 3 }); // Never decoded: it fails to load, which is fine here.
            using (FileStream output = File.Create(PathOf("world.ppw")))
                WorldPackage.Save(output, new WorldSetup() { Geometry = Geometry.Cube, TopographyPath = PathOf("topo.png") });
            string root = Platosphere.App.PackageWorkspace.Root;
            string[] before = Directory.Exists(root) ? Directory.GetDirectories(root) : [];
            (WorldTab tab, _) = await WorldTab.OpenAsync(PathOf("world.ppw"));
            string extracted = Directory.GetDirectories(root).Except(before).Single();
            Main main = new Main();
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            main.DuplicateTab.Execute(null);
            WorldTab copy = (WorldTab)main.ActiveTab;

            await main.CloseTab.ExecuteAsync(tab);
            Assert.IsTrue(File.Exists(Path.Combine(extracted, "topography.png")), "the copy still uses them");

            await main.CloseTab.ExecuteAsync(copy);
            Assert.IsFalse(Directory.Exists(extracted));
        }

        [TestMethod]
        public void Share_KeepsAFolderUntilEachUserReleasesIt()
        {
            string root = PathOf("workspace");
            using PackageWorkspace workspace = new PackageWorkspace(root);
            string folder = workspace.CreateFolder();

            Assert.AreEqual(folder, workspace.Share(folder));
            Assert.IsNull(workspace.Share(null));
            Assert.IsNull(workspace.Share(Path.Combine(root, "not-one-of-ours")));

            workspace.Release(folder);
            Assert.IsTrue(Directory.Exists(folder), "one user left");
            workspace.Release(folder);
            Assert.IsFalse(Directory.Exists(folder));
        }
    }
}
