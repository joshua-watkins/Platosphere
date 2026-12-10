using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Platosphere.Application.Tests
{
    /// <summary>A temporary folder per test, deleted afterwards.</summary>
    public abstract class FileTests
    {
        protected string Folder { get; private set; }

        [TestInitialize]
        public void CreateFolder()
        {
            Folder = Path.Combine(Path.GetTempPath(), "Platosphere.Application.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Folder);
        }

        [TestCleanup]
        public void DeleteFolder() => Directory.Delete(Folder, recursive: true);

        protected string PathOf(string name) => Path.Combine(Folder, name);
    }
}
