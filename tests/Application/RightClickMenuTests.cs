using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;
using Platosphere.Core.Model.World;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    /// <summary>The commands behind the right-click menus: a tab's, and a map's.</summary>
    [TestClass]
    public class RightClickMenuTests : FileTests
    {
        private static MapImage Map(int width = 4) => new MapImage(width, width / 2, new byte[width * (width / 2) * 4], Projections.PlateCarree);

        private static WorldTab Changed()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            tab.Tilt = 5; // Something to save.
            return tab;
        }

        [TestMethod]
        public async Task CloseOthers_ClosesEveryOtherTab_AndShowsThisOne()
        {
            Main main = new Main();
            WorldTab first = new WorldTab(Geometry.Cube), kept = new WorldTab(Geometry.Cube), last = new WorldTab(Geometry.Cube);
            foreach (Tab tab in new Tab[] { first, kept, last })
                main.OpenTabs.Add(tab);
            main.ActiveTab = last;

            await main.CloseOtherTabs.ExecuteAsync(kept);

            CollectionAssert.AreEqual(new[] { kept }, main.OpenTabs);
            Assert.AreSame(kept, main.ActiveTab);
            Assert.IsTrue(first.IsClosed && last.IsClosed);
            Assert.IsFalse(main.CloseOtherTabs.CanExecute(kept), "no others left");
        }

        [TestMethod]
        public async Task CloseOthers_AsksToSaveEach_AndStopsAtCancel()
        {
            List<string> asked = new List<string>();
            Main main = new Main();
            WorldTab kept = new WorldTab(Geometry.Cube), unsaved = Changed(), after = new WorldTab(Geometry.Cube);
            foreach (Tab tab in new Tab[] { unsaved, kept, after })
                main.OpenTabs.Add(tab);
            main.ActiveTab = kept;
            main.AskToSave = tab => { asked.Add(tab.Title); return Task.FromResult(SaveChoice.Cancel); };

            await main.CloseOtherTabs.ExecuteAsync(kept);

            CollectionAssert.AreEqual(new[] { unsaved.Title }, asked);
            CollectionAssert.AreEqual(new Tab[] { unsaved, kept, after }, main.OpenTabs, "the rest stay too");
            Assert.AreSame(unsaved, main.ActiveTab, "the one it asked about stays shown");
        }

        [TestMethod]
        public async Task CopyPathAndOpenContainingFolder_OnlyForASavedWorld()
        {
            List<string> copied = new List<string>(), shown = new List<string>();
            Main main = new Main { CopyText = copied.Add, ShowFileInFolder = shown.Add };
            WorldTab tab = new WorldTab(Geometry.Cube);
            main.OpenTabs.Add(tab);
            Assert.IsFalse(main.CopyPath.CanExecute(tab), "never saved");
            Assert.IsFalse(main.ShowInFolder.CanExecute(tab));
            Assert.IsFalse(main.CopyPath.CanExecute(new NewTab(main)));

            await tab.SaveAsync(PathOf("world.pxw"));
            Assert.IsTrue(main.CopyPath.CanExecute(tab));
            main.CopyPath.Execute(tab);
            main.ShowInFolder.Execute(tab);

            CollectionAssert.AreEqual(new[] { PathOf("world.pxw") }, copied);
            CollectionAssert.AreEqual(new[] { PathOf("world.pxw") }, shown);
        }

        [TestMethod]
        public void RemoveMap_TakesTheMapAway_AndUndoBringsItBack()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            ProjectionPicker picker = tab.TopographyPicker;
            Assert.IsFalse(picker.RemoveMap.CanExecute(), "nothing to remove");
            MapImage map = Map();
            int changes = 0;
            picker.RemoveMap.CanExecuteChanged += (sender, e) => changes++;
            picker.UseMap(map, PathOf("topography.png"));
            Assert.IsTrue(picker.RemoveMap.CanExecute());
            Assert.IsGreaterThanOrEqualTo(1, changes);
            Assert.IsTrue(tab.GenerateWorld.CanExecute(null));
            tab.Now = () => System.DateTime.UtcNow.AddMinutes(1); // A step of its own.

            picker.RemoveMap.Execute();

            Assert.IsNull(picker.Map);
            Assert.IsNull(picker.FilePath);
            Assert.IsFalse(picker.RemoveMap.CanExecute());
            Assert.IsFalse(tab.GenerateWorld.CanExecute(null), "no topography to generate from");
            Assert.IsTrue(tab.IsDirty || tab.CanUndo);

            tab.Undo.Execute();
            Assert.AreSame(map, picker.Map);
            Assert.AreEqual(PathOf("topography.png"), picker.FilePath);
        }

        [TestMethod]
        public void RemoveMap_WhenSplit_TakesEveryTileAway()
        {
            ProjectionPicker picker = new ProjectionPicker(isGreyscale: true) { IsSplit = true };
            picker.UseTile("A1", Map(), PathOf("a1.png"));
            picker.UseTile("B2", Map(), PathOf("b2.png"));
            Assert.IsTrue(picker.RemoveMap.CanExecute());

            picker.RemoveMap.Execute();

            CollectionAssert.AreEqual(new string[8], (System.Collections.ICollection)picker.TilePaths);
            Assert.AreEqual("Pick any tile; the others are found by name.", picker.MissingTilesMessage);
            Assert.IsFalse(picker.RemoveMap.CanExecute());
        }

        [TestMethod]
        public void OpenContainingFolder_ShowsTheMapsFile()
        {
            List<string> shown = new List<string>();
            ProjectionPicker picker = new ProjectionPicker { ShowFileInFolder = shown.Add };
            Assert.IsFalse(picker.ShowMapInFolder.CanExecute());
            picker.UseMap(Map(), PathOf("vegetation.png"));
            picker.ShowMapInFolder.Execute();

            picker.IsSplit = true; // Now the tiles are shown: none yet.
            Assert.IsFalse(picker.ShowMapInFolder.CanExecute());
            picker.UseTile("C1", Map(), PathOf("c1.png"));
            picker.ShowMapInFolder.Execute();

            CollectionAssert.AreEqual(new[] { PathOf("vegetation.png"), PathOf("c1.png") }, shown);
        }
    }
}
