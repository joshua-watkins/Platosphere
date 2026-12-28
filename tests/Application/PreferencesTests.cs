using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.State;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class PreferencesTests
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

        private string PreferencesFile => Path.Combine(folder, "settings", "preferences.txt");

        [TestMethod]
        public void TheAppIcon_IsLatitudes_UntilChosen_AndIsKept()
        {
            Preferences preferences = new Preferences(PreferencesFile);
            Assert.AreEqual("Latitudes", preferences.AppIcon);
            int changes = 0;
            preferences.Changed += (sender, e) => changes++;

            preferences.AppIcon = "Atlantic";
            preferences.AppIcon = "Atlantic";

            Assert.AreEqual(1, changes, "only a change is announced");
            Assert.AreEqual("Atlantic", new Preferences(PreferencesFile).AppIcon);
        }

        [TestMethod]
        public void AnUnknownIcon_IsIgnored_AndReadsAsLatitudes()
        {
            Preferences preferences = new Preferences(PreferencesFile);
            preferences.AppIcon = "Mars";
            Assert.AreEqual("Latitudes", preferences.AppIcon);

            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesFile));
            File.WriteAllLines(PreferencesFile, new[] { "AppIcon=Saturn", "Future=kept" });
            Assert.AreEqual("Latitudes", new Preferences(PreferencesFile).AppIcon, "from a newer copy of the app");
        }

        [TestMethod]
        [DataRow("Logo")]
        [DataRow("LinesCoarse")]
        [DataRow("LinesMedium")]
        [DataRow("LinesFine")]
        public void AnIconThatWasRemoved_ReadsAsLatitudes(string old)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesFile));
            File.WriteAllLines(PreferencesFile, new[] { "AppIcon=" + old });
            Assert.AreEqual("Latitudes", new Preferences(PreferencesFile).AppIcon);
        }

        [TestMethod]
        public void LinesItDoesntKnow_AreKept()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesFile));
            File.WriteAllLines(PreferencesFile, new[] { "Theme=Light", "not a setting", "" });

            new Preferences(PreferencesFile).AppIcon = "Pacific";

            CollectionAssert.AreEquivalent(new[] { "Theme=Light", "AppIcon=Pacific" }, File.ReadAllLines(PreferencesFile));
        }

        [TestMethod]
        public void TheSettingsPanel_IsShown_UntilHidden_AndIsKept()
        {
            Preferences preferences = new Preferences(PreferencesFile);
            Assert.IsTrue(preferences.IsSettingsPanelShown);
            int changes = 0;
            preferences.Changed += (sender, e) => changes++;

            preferences.IsSettingsPanelShown = false;
            preferences.IsSettingsPanelShown = false;

            Assert.AreEqual(1, changes, "only a change is announced");
            Assert.IsFalse(new Preferences(PreferencesFile).IsSettingsPanelShown);
            preferences.IsSettingsPanelShown = true;
            Assert.IsTrue(new Preferences(PreferencesFile).IsSettingsPanelShown);
        }

        [TestMethod]
        [DataRow("Shown", true)]
        [DataRow("hidden", false)]
        [DataRow("Sideways", true)]
        [DataRow("", true)]
        public void TheSettingsPanel_IsShownUnlessHidden(string saved, bool isShown)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesFile));
            File.WriteAllLines(PreferencesFile, new[] { "SettingsPanel=" + saved });
            Assert.AreEqual(isShown, new Preferences(PreferencesFile).IsSettingsPanelShown);
        }

        [TestMethod]
        public void TheTheme_IsWindows_UntilChosen_AndIsKept()
        {
            Preferences preferences = new Preferences(PreferencesFile);
            Assert.AreEqual(AppTheme.System, preferences.Theme);
            int changes = 0;
            preferences.Changed += (sender, e) => changes++;

            preferences.Theme = AppTheme.Light;
            preferences.Theme = AppTheme.Light;
            preferences.Theme = (AppTheme)7; // Not a theme: ignored.

            Assert.AreEqual(1, changes, "only a change is announced");
            Assert.AreEqual(AppTheme.Light, new Preferences(PreferencesFile).Theme);
            CollectionAssert.Contains(File.ReadAllLines(PreferencesFile), "Theme=Light", "by name, not number");
        }

        [TestMethod]
        [DataRow("Dark", AppTheme.Dark)]
        [DataRow("light", AppTheme.Light)]
        [DataRow("Solarized", AppTheme.System)]
        [DataRow("7", AppTheme.System)]
        [DataRow("", AppTheme.System)]
        public void ASavedTheme_IsReadByName_AndAnUnknownOneIsWindows(string saved, AppTheme theme)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesFile));
            File.WriteAllLines(PreferencesFile, new[] { "Theme=" + saved });
            Assert.AreEqual(theme, new Preferences(PreferencesFile).Theme);
        }

        [TestMethod]
        public void EveryIcon_HasItsFiles()
        {
            string assets = FindAssets();
            Assert.IsTrue(File.Exists(Path.Combine(assets, "Latitudes.svg")), "the logo's drawing");
            Assert.IsTrue(File.Exists(Path.Combine(assets, "Platosphere.ico")), "the logo's icon");
            foreach (string name in Preferences.AppIcons)
            {
                if (name == Preferences.DefaultAppIcon)
                    continue;
                Assert.IsTrue(File.Exists(Path.Combine(assets, "Globes", name + ".svg")), name + ".svg");
                Assert.IsTrue(File.Exists(Path.Combine(assets, "Globes", name + ".ico")), name + ".ico");
            }
        }

        /// <summary>src\Application\Assets, found by walking up from the test's folder to the repository.</summary>
        private static string FindAssets()
        {
            for (DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "src", "Application", "Assets");
                if (Directory.Exists(Path.Combine(candidate, "Globes")))
                    return candidate;
            }
            throw new AssertFailedException("src\\Application\\Assets not found");
        }
    }
}
