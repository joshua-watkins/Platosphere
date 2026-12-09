using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Tellurion.Application.Tests
{
    /// <summary>
    /// Gives the tests a data folder of their own, so the worlds they open and save never reach the user's recent
    /// list.
    /// </summary>
    [TestClass]
    public static class TestData
    {
        public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "Tellurion.Application.Tests", "data-" + Guid.NewGuid().ToString("N"));

        [AssemblyInitialize]
        public static void UseATemporaryDataFolder(TestContext context)
            => Environment.SetEnvironmentVariable("TELLURION_DATA_FOLDER", Folder);

        [AssemblyCleanup]
        public static void DeleteIt()
        {
            if (Directory.Exists(Folder))
                Directory.Delete(Folder, recursive: true);
        }
    }
}
