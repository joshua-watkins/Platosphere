using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.World;
using Platosphere.Rendering;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class CloseTabTests : FileTests
    {
        [ClassCleanup]
        public static void ReleasePackageFolders() => Platosphere.App.PackageWorkspace.Dispose();

        private static (Main Main, WorldTab[] Tabs) ThreeTabs(int active)
        {
            Main main = new Main();
            WorldTab[] tabs = { new WorldTab(Geometry.Cube), new WorldTab(Geometry.Cube), new WorldTab(Geometry.Cube) };
            foreach (WorldTab tab in tabs)
                main.OpenTabs.Add(tab);
            main.ActiveTab = tabs[active];
            return (main, tabs);
        }

        [TestMethod]
        public async Task ClosingTheActiveTab_ActivatesTheOneThatTakesItsPlace()
        {
            (Main main, WorldTab[] tabs) = ThreeTabs(active: 1);

            await main.CloseTab.ExecuteAsync(tabs[1]);

            CollectionAssert.AreEqual(new[] { tabs[0], tabs[2] }, main.OpenTabs);
            Assert.AreSame(tabs[2], main.ActiveTab);
            Assert.IsTrue(tabs[2].IsActive);
        }

        [TestMethod]
        public async Task ClosingTheLastTabInTheRow_ActivatesTheOneBefore()
        {
            (Main main, WorldTab[] tabs) = ThreeTabs(active: 2);

            await main.CloseActiveTab.ExecuteAsync();

            Assert.AreSame(tabs[1], main.ActiveTab);
        }

        [TestMethod]
        public async Task ClosingAnotherTab_LeavesTheActiveOne()
        {
            (Main main, WorldTab[] tabs) = ThreeTabs(active: 0);

            await main.CloseTab.ExecuteAsync(tabs[2]);

            Assert.AreSame(tabs[0], main.ActiveTab);
            Assert.HasCount(2, main.OpenTabs);
        }

        [TestMethod]
        public async Task ATab_IsToldItsClosedOnce_AfterItStopsBeingActive()
        {
            (Main main, WorldTab[] tabs) = ThreeTabs(active: 1);
            List<bool> activeWhenClosed = new List<bool>();
            tabs[1].Closed += (sender, e) => activeWhenClosed.Add(tabs[1].IsActive);

            await main.CloseTab.ExecuteAsync(tabs[1]);
            await main.CloseTab.ExecuteAsync(tabs[1]); // No longer open: ignored.

            CollectionAssert.AreEqual(new[] { false }, activeWhenClosed, "the view stops drawing before it releases its renderer");
            Assert.IsTrue(tabs[1].IsClosed);
            Assert.IsFalse(tabs[0].IsClosed);
        }

        [TestMethod]
        public async Task ClosingTheLastTab_ShowsTheStartPanel()
        {
            Main main = new Main();
            WorldTab tab = new WorldTab(Geometry.Cube);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            Assert.IsTrue(main.HasTabs);
            List<string> changed = new List<string>();
            main.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);
            Assert.IsTrue(main.CloseActiveTab.CanExecute(null));

            await main.CloseActiveTab.ExecuteAsync();

            Assert.IsFalse(main.HasTabs);
            Assert.IsTrue(main.HasNoTabs);
            CollectionAssert.IsSubsetOf(new[] { nameof(Main.HasTabs), nameof(Main.HasNoTabs) }, changed);
            Assert.IsNull(main.ActiveTab);
            Assert.IsFalse(main.CloseActiveTab.CanExecute(null), "nothing left to close");
            Assert.IsFalse(main.SaveTab.CanExecute(null));
            await main.CloseActiveTab.ExecuteAsync(); // With nothing active: does nothing.
        }

        [TestMethod]
        public async Task ClosingAWorldTab_DropsItsGeneratedWorld()
        {
            Main main = new Main { AskToSave = t => Task.FromResult(SaveChoice.DontSave) }; // The resolution is a change.
            WorldTab tab = new WorldTab(Geometry.Octahedron) { Resolution = 2 };
            tab.TopographyPicker.UseMap(new MapImage(2, 1, new byte[8], Core.Model.Projection.Projections.PlateCarree), null);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            using (MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true))
                await tab.GenerateWorld.ExecuteAsync(renderer);
            Assert.IsNotNull(tab.GeneratedWorld);

            await main.CloseTab.ExecuteAsync(tab);

            Assert.IsNull(tab.GeneratedWorld);
        }

        [TestMethod]
        public async Task ClosingAPackagedWorldsTab_DeletesItsExtractedMaps()
        {
            File.WriteAllBytes(PathOf("topo.png"), new byte[] { 1, 2, 3 }); // Never decoded: it fails to load, which is fine here.
            using (FileStream output = File.Create(PathOf("world.ptw")))
                WorldPackage.Save(output, new WorldSetup() { Geometry = Geometry.Cube, TopographyPath = PathOf("topo.png") });
            string root = Platosphere.App.PackageWorkspace.Root;
            string[] before = Directory.Exists(root) ? Directory.GetDirectories(root) : [];
            (WorldTab tab, _) = await WorldTab.OpenAsync(PathOf("world.ptw"));
            Main main = new Main();
            main.OpenTabs.Add(tab);
            string extracted = System.Linq.Enumerable.Single(System.Linq.Enumerable.Except(Directory.GetDirectories(root), before));
            Assert.IsTrue(File.Exists(Path.Combine(extracted, "topography.png")));

            await main.CloseTab.ExecuteAsync(tab);

            Assert.IsFalse(Directory.Exists(extracted));
        }
    }
}
