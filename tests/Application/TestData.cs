using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Platosphere.Application.Tests
{
    /// <summary>
    /// Gives the tests a data folder of their own, so the worlds they open and save never reach the user's recent
    /// list.
    /// </summary>
    [TestClass]
    public static class TestData
    {
        public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "Platosphere.Application.Tests", "data-" + Guid.NewGuid().ToString("N"));

        [AssemblyInitialize]
        public static void UseATemporaryDataFolder(TestContext context)
            => Environment.SetEnvironmentVariable("PLATOSPHERE_DATA_FOLDER", Folder);

        [AssemblyCleanup]
        public static void DeleteIt()
        {
            if (Directory.Exists(Folder))
                Directory.Delete(Folder, recursive: true);
        }
    }
}
