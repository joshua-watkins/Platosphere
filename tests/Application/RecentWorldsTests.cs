using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.State;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class RecentWorldsTests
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

        private string ListFile => Path.Combine(folder, "settings", "recent.txt");
        private string World(string name) => Path.Combine(folder, name + ".xwd");

        [TestMethod]
        public void WithNoFile_TheListIsEmpty()
            => Assert.IsEmpty(new RecentWorlds(ListFile).Paths);

        [TestMethod]
        public void Added_NewestFirst_AndKeptBetweenRuns()
        {
            RecentWorlds recent = new RecentWorlds(ListFile);
            recent.Add(World("a"));
            recent.Add(World("b"));

            CollectionAssert.AreEqual(new[] { World("b"), World("a") }, recent.Paths.ToArray());
            CollectionAssert.AreEqual(new[] { World("b"), World("a") }, new RecentWorlds(ListFile).Paths.ToArray(), "read back from the file");
        }

        [TestMethod]
        public void AddingAgain_MovesItToTheTop_WhateverItsCase()
        {
            RecentWorlds recent = new RecentWorlds(ListFile);
            recent.Add(World("a"));
            recent.Add(World("b"));

            recent.Add(World("A").ToUpperInvariant());

            Assert.HasCount(2, recent.Paths);
            Assert.AreEqual(World("A").ToUpperInvariant(), recent.Paths[0]);
        }

        [TestMethod]
        public void TheListKeepsOnlyTheNewest()
        {
            RecentWorlds recent = new RecentWorlds(ListFile);
            for (int i = 0; i < RecentWorlds.MaxCount + 3; i++)
                recent.Add(World(i.ToString(System.Globalization.CultureInfo.InvariantCulture)));

            Assert.HasCount(RecentWorlds.MaxCount, recent.Paths);
            Assert.AreEqual(World((RecentWorlds.MaxCount + 2).ToString(System.Globalization.CultureInfo.InvariantCulture)), recent.Paths[0]);
        }

        [TestMethod]
        public void Remove_TakesItOff_AndReportsTheChange()
        {
            RecentWorlds recent = new RecentWorlds(ListFile);
            recent.Add(World("a"));
            recent.Add(World("b"));
            int changes = 0;
            recent.Changed += (sender, e) => changes++;

            recent.Remove(World("a"));
            recent.Remove(World("not there")); // Nothing to do, nothing reported.

            CollectionAssert.AreEqual(new[] { World("b") }, recent.Paths.ToArray());
            Assert.AreEqual(1, changes);
        }

        [TestMethod]
        public void TwoCopiesOfTheApp_AddToOneList()
        {
            RecentWorlds first = new RecentWorlds(ListFile), second = new RecentWorlds(ListFile);
            first.Add(World("a"));
            second.Add(World("b"));

            CollectionAssert.AreEqual(new[] { World("b"), World("a") }, second.Paths.ToArray());
        }

        [TestMethod]
        public void ADamagedFile_GivesWhatCanBeRead()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ListFile));
            File.WriteAllLines(ListFile, new[] { World("a"), "", "relative\\path.xwd", "  " + World("b") + "  ", World("a"), "bad|path" });

            CollectionAssert.AreEqual(new[] { World("a"), World("b") }, new RecentWorlds(ListFile).Paths.ToArray());
        }
    }
}
