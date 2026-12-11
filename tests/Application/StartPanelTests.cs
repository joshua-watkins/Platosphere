using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.World;
using Platosphere.State;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    /// <summary>The start panel, shown with no tabs open and in New tabs, and its recent worlds.</summary>
    [TestClass]
    public class StartPanelTests : FileTests
    {
        private Main NewMain() => new Main { Recent = new RecentWorlds(PathOf("recent.txt")) };

        [TestMethod]
        public void FromTheStartPanel_ANewWorldBecomesTheFirstTab()
        {
            Main main = NewMain();
            Assert.IsTrue(main.HasNoTabs);

            main.Home.NewFromMaps.Execute();

            WorldTab tab = (WorldTab)main.OpenTabs.Single();
            Assert.AreSame(tab, main.ActiveTab);
            Assert.AreEqual(Geometry.Octahedron, tab.Geometry);
            Assert.IsFalse(main.Home.IsClosed, "the start panel is kept for when the tabs are closed");
        }

        [TestMethod]
        public void FromANewTab_ANewWorldTakesItsPlace()
        {
            Main main = NewMain();
            main.Home.NewFromMaps.Execute();
            main.NewTab.Execute();
            NewTab newTab = (NewTab)main.OpenTabs[1];

            newTab.NewFromMaps.Execute();

            Assert.HasCount(2, main.OpenTabs);
            Assert.IsInstanceOfType<WorldTab>(main.OpenTabs[1]);
            Assert.AreSame(main.OpenTabs[1], main.ActiveTab);
            Assert.IsTrue(newTab.IsClosed);
        }

        private async Task<string> SavedWorld(string name)
        {
            string path = PathOf(name + ".xwd");
            await new WorldTab(Geometry.Cube).SaveAsync(path);
            return path;
        }

        [TestMethod]
        public async Task OpeningAndSaving_PutWorldsOnTheRecentList_NewestFirst()
        {
            Main main = NewMain();
            string a = await SavedWorld("a"), b = await SavedWorld("b");

            await main.OpenFileAsync(a);
            main.PickSavePath = tab => Task.FromResult(b);
            await main.SaveTabAs.ExecuteAsync();

            CollectionAssert.AreEqual(new[] { b, a }, main.RecentWorlds.Select(w => w.Path).ToArray());
            Assert.AreEqual("b", main.RecentWorlds[0].Name);
            Assert.AreEqual(Folder, main.RecentWorlds[0].Folder);
            Assert.IsFalse(main.Home.HasNoRecentWorlds);
        }

        [TestMethod]
        public async Task ARecentWorld_OpensInTheNewTabsPlace()
        {
            Main main = NewMain();
            string a = await SavedWorld("a");
            main.Recent.Add(a);
            main.NewTab.Execute();
            NewTab newTab = (NewTab)main.ActiveTab;

            await newTab.OpenRecent.ExecuteAsync(newTab.RecentWorlds.Single());

            Assert.AreEqual("a", main.OpenTabs.Single().Title);
            Assert.IsTrue(newTab.IsClosed);
        }

        [TestMethod]
        public async Task ARecentWorldThatsGone_IsTakenOffTheList()
        {
            Main main = NewMain();
            string a = await SavedWorld("a");
            main.Recent.Add(a);
            File.Delete(a);

            await main.Home.OpenRecent.ExecuteAsync(main.Home.RecentWorlds.Single());

            Assert.IsTrue(main.HasNoTabs);
            Assert.IsEmpty(main.RecentWorlds);
            Assert.IsTrue(main.Home.HasNoRecentWorlds);
        }

        [TestMethod]
        public async Task RemovingARecentWorld_KeepsItsFile()
        {
            Main main = NewMain();
            string a = await SavedWorld("a");
            main.Recent.Add(a);

            main.Home.RemoveRecent.Execute(main.Home.RecentWorlds.Single());

            Assert.IsEmpty(main.RecentWorlds);
            Assert.IsTrue(File.Exists(a));
        }

        [TestMethod]
        public void TheAppsOwnList_IsInItsDataFolder()
            => StringAssert.StartsWith(Platosphere.App.DataFolder, TestData.Folder, "the tests never touch the user's own list");
    }
}
