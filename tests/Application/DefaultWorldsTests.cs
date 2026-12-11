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
    /// <summary>The worlds the app comes with: they start the recent list, and can be saved elsewhere but not over.</summary>
    [TestClass]
    public class DefaultWorldsTests : FileTests
    {
        [ClassCleanup]
        public static void ReleasePackageFolders() => Platosphere.App.PackageWorkspace.Dispose();

        private string DefaultsFolder => PathOf("Worlds");
        private string RecentFile => PathOf("recent.txt");

        /// <summary>A default worlds folder holding cube worlds by the given file names.</summary>
        private async Task<DefaultWorlds> MakeDefaults(params string[] fileNames)
        {
            Directory.CreateDirectory(DefaultsFolder);
            foreach (string name in fileNames)
                await new WorldTab(Geometry.Cube).SaveAsync(Path.Combine(DefaultsFolder, name));
            return new DefaultWorlds(DefaultsFolder);
        }

        private string Default(string name) => Path.Combine(DefaultsFolder, name);

        [TestMethod]
        public async Task Paths_AreTheOnesThere_InOrder()
        {
            DefaultWorlds defaults = await MakeDefaults("Southern.pxw", "Earth.ppw", "Beauty.pxw", "Other.pxw");

            CollectionAssert.AreEqual(new[] { Default("Earth.ppw"), Default("Beauty.pxw"), Default("Southern.pxw") }, defaults.Paths.ToArray(),
                "only the app's own worlds, in its order, and only those that are there");
        }

        [TestMethod]
        public void WithNoFolder_ThereAreNone()
            => Assert.IsEmpty(new DefaultWorlds(PathOf("missing")).Paths);

        [TestMethod]
        public void Contains_AnythingInTheFolder_WhateverItsCase()
        {
            DefaultWorlds defaults = new DefaultWorlds(DefaultsFolder);

            Assert.IsTrue(defaults.Contains(Default("Earth.ppw")));
            Assert.IsTrue(defaults.Contains(Default("New name.pxw").ToUpperInvariant()), "saving a new file there is refused too");
            Assert.IsFalse(defaults.Contains(PathOf("Earth.ppw")));
            Assert.IsFalse(defaults.Contains(Path.Combine(DefaultsFolder, "Sub", "Earth.ppw")));
            Assert.IsFalse(defaults.Contains(null));
        }

        [TestMethod]
        public void TheFirstRun_StartsTheRecentListWithThem()
        {
            string[] defaults = { Default("Earth.ppw"), Default("Beauty.pxw") };

            CollectionAssert.AreEqual(defaults, new RecentWorlds(RecentFile, defaults).Paths.ToArray());
            CollectionAssert.AreEqual(defaults, File.ReadAllLines(RecentFile), "kept, so later runs don't start it again");
        }

        [TestMethod]
        public void WorldsOpenedLater_PushThemOffTheEnd()
        {
            string[] defaults = { Default("Earth.ppw"), Default("Beauty.pxw") };
            RecentWorlds recent = new RecentWorlds(RecentFile, defaults);

            for (int i = 0; i < RecentWorlds.MaxCount - 1; i++)
                recent.Add(PathOf(i + ".pxw"));

            Assert.AreEqual(Default("Earth.ppw"), recent.Paths[^1], "the last default left");
            Assert.DoesNotContain(Default("Beauty.pxw"), recent.Paths.ToList());
        }

        [TestMethod]
        public void OnceRemoved_TheyStayRemoved()
        {
            string[] defaults = { Default("Earth.ppw"), Default("Beauty.pxw") };
            new RecentWorlds(RecentFile, defaults).Remove(Default("Earth.ppw"));
            new RecentWorlds(RecentFile, defaults).Clear();

            Assert.IsEmpty(new RecentWorlds(RecentFile, defaults).Paths);
        }

        [TestMethod]
        public void WithNoDefaults_TheListStaysUnwritten_SoAnInstallCanStartItLater()
        {
            Assert.IsEmpty(new RecentWorlds(RecentFile, Array.Empty<string>()).Paths);
            Assert.IsFalse(File.Exists(RecentFile));
        }

        [TestMethod]
        public async Task SavingADefault_AsksWhereToSaveIt()
        {
            DefaultWorlds defaults = await MakeDefaults("Beauty.pxw");
            Main main = new Main { Recent = new RecentWorlds(RecentFile, defaults.Paths), Defaults = defaults };
            await main.OpenFileAsync(Default("Beauty.pxw"));
            byte[] original = File.ReadAllBytes(Default("Beauty.pxw"));
            ((WorldTab)main.ActiveTab).Resolution++;
            string copy = PathOf("My world.pxw");
            int asked = 0;
            main.PickSavePath = tab => { asked++; return Task.FromResult(copy); };

            await main.SaveTab.ExecuteAsync();

            Assert.AreEqual(1, asked, "Save works as Save As");
            Assert.IsTrue(File.Exists(copy));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(Default("Beauty.pxw")), "the default is unchanged");
            Assert.AreEqual(copy, ((WorldTab)main.ActiveTab).SaveFilePath, "the tab is now the copy");
        }

        [TestMethod]
        public async Task SavingIntoTheDefaultsFolder_IsRefused()
        {
            DefaultWorlds defaults = await MakeDefaults("Beauty.pxw");
            Main main = new Main { Recent = new RecentWorlds(RecentFile), Defaults = defaults };
            await main.OpenFileAsync(Default("Beauty.pxw"));
            byte[] original = File.ReadAllBytes(Default("Beauty.pxw"));
            ((WorldTab)main.ActiveTab).Resolution++;
            main.PickSavePath = tab => Task.FromResult(Default("Beauty.pxw"));

            await main.SaveTabAs.ExecuteAsync(); // The command reports the refusal in a dialog.

            CollectionAssert.AreEqual(original, File.ReadAllBytes(Default("Beauty.pxw")));
            Assert.IsTrue(main.ActiveTab.IsDirty, "still unsaved");
            Assert.AreEqual(Default("Beauty.pxw"), ((WorldTab)main.ActiveTab).SaveFilePath);
        }

        [TestMethod]
        public async Task OpeningADefault_LeavesItsPlaceOnTheList()
        {
            DefaultWorlds defaults = await MakeDefaults("Earth.ppw", "Beauty.pxw");
            Main main = new Main { Recent = new RecentWorlds(RecentFile, defaults.Paths), Defaults = defaults };

            await main.OpenFileAsync(Default("Beauty.pxw"));

            CollectionAssert.AreEqual(new[] { Default("Earth.ppw"), Default("Beauty.pxw") }, main.Recent.Paths.ToArray());
        }

        [TestMethod]
        public async Task ADefaultOffTheList_GoesBackOnTopWhenOpened()
        {
            DefaultWorlds defaults = await MakeDefaults("Earth.ppw", "Beauty.pxw");
            Main main = new Main { Recent = new RecentWorlds(RecentFile, defaults.Paths), Defaults = defaults };
            main.Recent.Remove(Default("Beauty.pxw"));

            await main.OpenFileAsync(Default("Beauty.pxw"));

            CollectionAssert.AreEqual(new[] { Default("Beauty.pxw"), Default("Earth.ppw") }, main.Recent.Paths.ToArray());
        }

        /// <summary>
        /// The files the installer installs: exactly the default worlds, each readable, and any maps a world names are
        /// in it. (Decoding the maps needs the app's UI thread, so it's not tried here.)
        /// </summary>
        [TestMethod]
        public void TheInstallersWorlds_AreTheDefaults_AndRead()
        {
            string folder = FindInstallerWorlds();
            CollectionAssert.AreEquivalent(DefaultWorlds.FileNames.ToArray(), Directory.GetFiles(folder).Select(Path.GetFileName).ToArray(),
                "pub\\Worlds holds exactly the default worlds");
            CollectionAssert.AreEquivalent(DefaultWorlds.FileNames.Select(name => Path.ChangeExtension(name, ".png")).ToArray(),
                Directory.GetFiles(Path.Combine(folder, "Previews")).Select(Path.GetFileName).ToArray(),
                "pub\\Worlds\\Previews holds a picture of each (tools\\Make-WorldPreviews.ps1)");

            foreach (string path in new DefaultWorlds(folder).Paths)
            {
                string name = Path.GetFileName(path);
                string extracted = PathOf(Path.GetFileNameWithoutExtension(path));
                using FileStream stream = File.OpenRead(path);
                WorldSetup setup = WorldTab.IsPackage(path) ? WorldPackage.Load(stream, extracted) : WorldSetup.Load(stream, folder);
                if (WorldTab.IsPackage(path))
                    Assert.IsTrue(setup.TopographyPath != null && setup.BathymetryPath != null && setup.VegetationPath != null, name + " brings all three maps");
                foreach (string map in new[] { setup.TopographyPath, setup.BathymetryPath, setup.VegetationPath }.Where(m => m != null))
                    Assert.IsTrue(File.Exists(map), $"{name}: {Path.GetFileName(map)}");
            }
        }

        /// <summary>pub\Worlds, found by walking up from the test's folder to the repository.</summary>
        private static string FindInstallerWorlds()
        {
            for (DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "pub", "Worlds");
                if (File.Exists(Path.Combine(dir.FullName, "pub", "Setup.wixproj")) && Directory.Exists(candidate))
                    return candidate;
            }
            throw new AssertFailedException("pub\\Worlds not found");
        }
    }
}
