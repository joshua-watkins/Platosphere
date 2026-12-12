using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;
using Platosphere.Core.Model.World;
using Platosphere.Rendering;
using Platosphere.State;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    /// <summary>The menu bar's commands that act on the window's tabs rather than one tab's controls.</summary>
    [TestClass]
    public class MenuTests : FileTests
    {
        private Main NewMain(params Tab[] tabs)
        {
            Main main = new Main { Recent = new RecentWorlds(PathOf("recent.txt")) };
            foreach (Tab tab in tabs)
                main.OpenTabs.Add(tab);
            if (tabs.Length > 0)
                main.ActiveTab = tabs[0];
            return main;
        }

        [TestMethod]
        public async Task SaveAll_SavesEveryChangedWorld_AndAsksWhereForANewOne()
        {
            WorldTab saved = new WorldTab(Geometry.Cube), unchanged = new WorldTab(Geometry.Cube), fresh = new WorldTab(Geometry.Cube) { Tilt = 3 };
            await saved.SaveAsync(PathOf("saved.pxw"));
            await unchanged.SaveAsync(PathOf("unchanged.pxw"));
            saved.Tilt = 7;
            List<WorldTab> asked = new List<WorldTab>();
            Main main = NewMain(saved, unchanged, fresh);
            main.PickSavePath = tab => { asked.Add(tab); return Task.FromResult(PathOf("fresh.pxw")); };
            File.Delete(PathOf("unchanged.pxw"));

            await main.SaveAll.ExecuteAsync();

            Assert.IsFalse(saved.IsDirty || fresh.IsDirty);
            CollectionAssert.AreEqual(new[] { fresh }, asked);
            StringAssert.Contains(File.ReadAllText(PathOf("saved.pxw")), "<Tilt>7</Tilt>");
            Assert.IsFalse(File.Exists(PathOf("unchanged.pxw")), "nothing to save");
            CollectionAssert.AreEqual(new[] { PathOf("fresh.pxw"), PathOf("saved.pxw") }, (System.Collections.ICollection)main.Recent.Paths);
        }

        [TestMethod]
        public async Task SaveAll_StopsWhenASaveAsIsCancelled()
        {
            WorldTab first = new WorldTab(Geometry.Cube) { Tilt = 1 }, second = new WorldTab(Geometry.Cube) { Tilt = 2 };
            int asked = 0;
            Main main = NewMain(first, second);
            main.PickSavePath = tab => { asked++; return Task.FromResult<string>(null); };

            await main.SaveAll.ExecuteAsync();

            Assert.AreEqual(1, asked);
            Assert.AreSame(first, main.ActiveTab, "shown while its Save As dialog was open");
        }

        [TestMethod]
        public void SaveAll_NeedsAWorld()
        {
            Main main = NewMain();
            Assert.IsFalse(main.SaveAll.CanExecute(null));
            main.OpenTabs.Add(new WorldTab(Geometry.Cube));
            Assert.IsTrue(main.SaveAll.CanExecute(null));
        }

        [TestMethod]
        public void ClearRecent_EmptiesTheList()
        {
            Main main = NewMain();
            Assert.IsFalse(main.ClearRecent.CanExecute(), "nothing to clear");
            main.Recent.Add(PathOf("a.pxw"));
            Assert.IsTrue(main.ClearRecent.CanExecute());

            main.ClearRecent.Execute();

            Assert.IsEmpty(main.RecentWorlds);
            Assert.IsEmpty(new RecentWorlds(PathOf("recent.txt")).Paths, "kept for the next run");
        }

        [TestMethod]
        public async Task OpenRecent_TakesTheActiveNewTabsPlace()
        {
            await new WorldTab(Geometry.Cube) { Name = "Old" }.SaveAsync(PathOf("old.pxw"));
            Main main = NewMain();
            main.NewTab.Execute();

            await main.OpenRecent.ExecuteAsync(PathOf("old.pxw"));

            Assert.HasCount(1, main.OpenTabs);
            Assert.AreEqual("Old", main.ActiveWorld.Name);
        }

        [TestMethod]
        public async Task Generate_FollowsTheActiveWorld()
        {
            WorldTab ready = new WorldTab(Geometry.Icosahedron) { Resolution = 2 }, empty = new WorldTab(Geometry.Cube);
            ready.TopographyPicker.UseMap(new MapImage(2, 1, new byte[8], Projections.PlateCarree), null);
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            ready.Renderer = renderer;
            empty.Renderer = renderer;
            Main main = NewMain(empty, ready);
            int changes = 0;
            main.Generate.CanExecuteChanged += (sender, e) => changes++;

            Assert.IsFalse(main.Generate.CanExecute(null), "no topography map");
            main.ActiveTab = ready;
            Assert.IsTrue(main.Generate.CanExecute(null));
            Assert.IsGreaterThanOrEqualTo(1, changes);

            await main.Generate.ExecuteAsync();

            Assert.IsNotNull(ready.GeneratedWorld);
            Assert.IsNull(empty.GeneratedWorld);
        }

        [TestMethod]
        public async Task CancelGenerating_IsOfferedWhileTheActiveWorldGenerates_AndCancelsIt()
        {
            WorldTab tab = new WorldTab(Geometry.Octahedron, new Core.Model.Procedural.ProceduralSettings { Seed = 4, ErosionPasses = 3 }) { Resolution = 3 };
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            tab.Renderer = renderer;
            Main main = NewMain(tab);
            int changes = 0;
            main.CancelGenerating.CanExecuteChanged += (sender, e) => changes++;
            Assert.IsFalse(main.CancelGenerating.CanExecute(), "nothing to cancel");

            Task generating = main.Generate.ExecuteAsync();
            Assert.IsTrue(main.CancelGenerating.CanExecute());
            Assert.IsGreaterThanOrEqualTo(1, changes, "the menu item is told");
            main.CancelGenerating.Execute();
            await generating;

            Assert.IsNull(tab.GeneratedWorld);
            Assert.IsFalse(main.CancelGenerating.CanExecute());
        }

        [TestMethod]
        public void TheViewCommands_TurnAndZoomTheActiveWorldsCamera()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            renderer.Mesh = tab.PreviewMesh;
            tab.Camera = renderer.Camera;
            tab.Renderer = renderer;
            Main main = NewMain(tab);
            float farthest = renderer.Camera.MaxRadius;
            renderer.Camera.Radius = farthest;

            main.ZoomIn.Execute();
            Assert.IsLessThan(farthest, renderer.Camera.Radius);
            main.LookAtSouthPole.Execute();
            Assert.AreEqual(-90f, renderer.Camera.Latitude);
            main.ResetView.Execute();
            Assert.AreEqual((0f, 0f, farthest), (renderer.Camera.Latitude, renderer.Camera.Longitude, renderer.Camera.Radius));
            Assert.IsFalse(tab.IsDirty, "looking around isn't a change");

            main.ActiveTab = null;
            Assert.IsFalse(main.ResetView.CanExecute());
        }
    }
}
