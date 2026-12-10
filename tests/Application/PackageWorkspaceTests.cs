using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.State;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class PackageWorkspaceTests
    {
        private string root;

        [TestInitialize]
        public void CreateRoot() => root = Path.Combine(Path.GetTempPath(), "Platosphere.Core.Tests", Guid.NewGuid().ToString("N"));

        [TestCleanup]
        public void DeleteRoot()
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }

        [TestMethod]
        public void CreateFolder_MakesANewEmptyFolderEachTime()
        {
            using PackageWorkspace workspace = new PackageWorkspace(root);

            string first = workspace.CreateFolder(), second = workspace.CreateFolder();

            Assert.AreNotEqual(first, second);
            Assert.IsTrue(Directory.Exists(first));
            Assert.AreEqual(root, Path.GetDirectoryName(first));
        }

        [TestMethod]
        public void Contains_OnlyPathsInsideTheWorkspace()
        {
            using PackageWorkspace workspace = new PackageWorkspace(root);
            string folder = workspace.CreateFolder();

            Assert.IsTrue(workspace.Contains(Path.Combine(folder, "topography.png")));
            Assert.IsFalse(workspace.Contains(root));
            Assert.IsFalse(workspace.Contains(Path.Combine(root + "-other", "map.png")), "a sibling folder with the same prefix");
            Assert.IsFalse(workspace.Contains(Path.Combine(Path.GetTempPath(), "map.png")));
            Assert.IsFalse(workspace.Contains(null));
            Assert.IsFalse(workspace.Contains(""));
        }

        [TestMethod]
        public void Release_DeletesOneFolderAndKeepsTheOthers()
        {
            using PackageWorkspace workspace = new PackageWorkspace(root);
            string closed = workspace.CreateFolder(), open = workspace.CreateFolder();
            File.WriteAllText(Path.Combine(closed, "map.png"), "x");

            workspace.Release(closed);

            Assert.IsFalse(Directory.Exists(closed));
            Assert.IsTrue(Directory.Exists(open));
            Assert.ThrowsExactly<IOException>(() => new FileStream(Path.Combine(open, ".in-use"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete).Dispose(),
                "the other folder is still locked");

            workspace.Release(closed); // Already released: nothing happens.
            workspace.Release(Path.Combine(root, "not-one-of-ours"));
            workspace.Release(null);
            Assert.IsTrue(Directory.Exists(open));
        }

        [TestMethod]
        public void Dispose_DeletesItsFolders()
        {
            PackageWorkspace workspace = new PackageWorkspace(root);
            string folder = workspace.CreateFolder();
            File.WriteAllText(Path.Combine(folder, "map.png"), "x");

            workspace.Dispose();

            Assert.IsFalse(Directory.Exists(folder));
        }

        [TestMethod]
        public void RemoveUnused_DeletesAbandonedFoldersButNotOnesInUse()
        {
            // "Another copy of the app": its folder stays locked until it's disposed.
            using PackageWorkspace other = new PackageWorkspace(root);
            string inUse = other.CreateFolder();
            File.WriteAllText(Path.Combine(inUse, "map.png"), "x");

            // A crashed copy's folder: no lock held (as after the process exits).
            string abandoned = Path.Combine(root, "abandoned");
            Directory.CreateDirectory(abandoned);
            File.WriteAllText(Path.Combine(abandoned, "map.png"), "x");
            File.WriteAllText(Path.Combine(abandoned, ".in-use"), "");

            using PackageWorkspace workspace = new PackageWorkspace(root);
            string own = workspace.CreateFolder();
            workspace.RemoveUnused();

            Assert.IsFalse(Directory.Exists(abandoned));
            Assert.IsTrue(File.Exists(Path.Combine(inUse, "map.png")), "a folder in use keeps all its files");
            Assert.IsTrue(Directory.Exists(own));
        }

        [TestMethod]
        public void RemoveUnused_WithoutARootDoesNothing()
        {
            using PackageWorkspace workspace = new PackageWorkspace(root);
            workspace.RemoveUnused();
            Assert.IsFalse(Directory.Exists(root));
        }

        [TestMethod]
        public void CopyBeside_NeverOverwrites()
        {
            Directory.CreateDirectory(root);
            string source = Path.Combine(root, "source.png");
            File.WriteAllText(source, "new");
            string existing = Path.Combine(root, "World topography.png");
            File.WriteAllText(existing, "keep me");

            string first = PackageWorkspace.CopyBeside(source, root, "World topography");
            string second = PackageWorkspace.CopyBeside(source, root, "World topography");

            Assert.AreEqual(Path.Combine(root, "World topography (2).png"), first);
            Assert.AreEqual(Path.Combine(root, "World topography (3).png"), second);
            Assert.AreEqual("keep me", File.ReadAllText(existing));
            Assert.AreEqual("new", File.ReadAllText(first));
        }
    }
}
