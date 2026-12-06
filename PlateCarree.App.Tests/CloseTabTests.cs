using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model;
using PlateCarree.Model.World;
using PlateCarree.Rendering;
using PlateCarree.ViewModel;

namespace PlateCarree.ViewModelTests
{
    [TestClass]
    public class CloseTabTests : FileTests
    {
        [ClassCleanup]
        public static void ReleasePackageFolders() => PlateCarree.App.PackageWorkspace.Dispose();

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
        public void ClosingTheActiveTab_ActivatesTheOneThatTakesItsPlace()
        {
            (Main main, WorldTab[] tabs) = ThreeTabs(active: 1);

            main.CloseTab.Execute(tabs[1]);

            CollectionAssert.AreEqual(new[] { tabs[0], tabs[2] }, main.OpenTabs);
            Assert.AreSame(tabs[2], main.ActiveTab);
            Assert.IsTrue(tabs[2].IsActive);
        }

        [TestMethod]
        public void ClosingTheLastTabInTheRow_ActivatesTheOneBefore()
        {
            (Main main, WorldTab[] tabs) = ThreeTabs(active: 2);

            main.CloseActiveTab.Execute();

            Assert.AreSame(tabs[1], main.ActiveTab);
        }

        [TestMethod]
        public void ClosingAnotherTab_LeavesTheActiveOne()
        {
            (Main main, WorldTab[] tabs) = ThreeTabs(active: 0);

            main.CloseTab.Execute(tabs[2]);

            Assert.AreSame(tabs[0], main.ActiveTab);
            Assert.HasCount(2, main.OpenTabs);
        }

        [TestMethod]
        public void ATab_IsToldItsClosedOnce_AfterItStopsBeingActive()
        {
            (Main main, WorldTab[] tabs) = ThreeTabs(active: 1);
            List<bool> activeWhenClosed = new List<bool>();
            tabs[1].Closed += (sender, e) => activeWhenClosed.Add(tabs[1].IsActive);

            main.CloseTab.Execute(tabs[1]);
            main.CloseTab.Execute(tabs[1]); // No longer open: ignored.

            CollectionAssert.AreEqual(new[] { false }, activeWhenClosed, "the view stops drawing before it releases its renderer");
            Assert.IsTrue(tabs[1].IsClosed);
            Assert.IsFalse(tabs[0].IsClosed);
        }

        [TestMethod]
        public void ClosingTheLastTab_RaisesAllTabsClosed()
        {
            Main main = new Main();
            WorldTab tab = new WorldTab(Geometry.Cube);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            int raised = 0;
            main.AllTabsClosed += (sender, e) => raised++;
            Assert.IsTrue(main.CloseActiveTab.CanExecute());

            main.CloseActiveTab.Execute();

            Assert.AreEqual(1, raised);
            Assert.IsNull(main.ActiveTab);
            Assert.IsFalse(main.CloseActiveTab.CanExecute(), "nothing left to close");
            Assert.IsFalse(main.SaveTab.CanExecute(null));
            main.CloseActiveTab.Execute(); // With nothing active: does nothing.
            Assert.AreEqual(1, raised);
        }

        [TestMethod]
        public async Task ClosingAWorldTab_DropsItsGeneratedWorld()
        {
            Main main = new Main();
            WorldTab tab = new WorldTab(Geometry.Octahedron) { Resolution = 2 };
            tab.TopographyPicker.UseMap(new MapImage(2, 1, new byte[8], Model.Projection.Projections.PlateCarree), null);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            using (MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true))
                await tab.GenerateWorld.ExecuteAsync(renderer);
            Assert.IsNotNull(tab.GeneratedWorld);

            main.CloseTab.Execute(tab);

            Assert.IsNull(tab.GeneratedWorld);
        }

        [TestMethod]
        public async Task ClosingAPackagedWorldsTab_DeletesItsExtractedMaps()
        {
            File.WriteAllBytes(PathOf("topo.png"), new byte[] { 1, 2, 3 }); // Never decoded: it fails to load, which is fine here.
            using (FileStream output = File.Create(PathOf("world.ptw")))
                WorldPackage.Save(output, new WorldSetup() { Geometry = Geometry.Cube, TopographyPath = PathOf("topo.png") });
            string root = PlateCarree.App.PackageWorkspace.Root;
            string[] before = Directory.Exists(root) ? Directory.GetDirectories(root) : [];
            (WorldTab tab, _) = await WorldTab.OpenAsync(PathOf("world.ptw"));
            Main main = new Main();
            main.OpenTabs.Add(tab);
            string extracted = System.Linq.Enumerable.Single(System.Linq.Enumerable.Except(Directory.GetDirectories(root), before));
            Assert.IsTrue(File.Exists(Path.Combine(extracted, "topography.png")));

            main.CloseTab.Execute(tab);

            Assert.IsFalse(Directory.Exists(extracted));
        }
    }
}
