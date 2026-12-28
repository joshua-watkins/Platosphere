using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.State;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    /// <summary>View > Settings panel (Ctrl+B) and View > Theme, as the main view model has them.</summary>
    [TestClass]
    public class SettingsPanelAndThemeTests
    {
        private string folder;

        [TestInitialize]
        public void CreateFolder()
        {
            folder = Path.Combine(Path.GetTempPath(), "Platosphere.Application.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TestCleanup]
        public void DeleteFolder() => Directory.Delete(folder, recursive: true);

        private string PreferencesFile => Path.Combine(folder, "preferences.txt");

        private Main NewMain() => new Main { Preferences = new Preferences(PreferencesFile) };

        [TestMethod]
        public void ToggleSettingsPanel_HidesAndShowsIt_AndKeepsIt()
        {
            Main main = NewMain();
            List<string> changed = new List<string>();
            main.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);
            Assert.IsTrue(main.IsSettingsPanelShown);
            Assert.IsTrue(main.ToggleSettingsPanel.CanExecute(), "with no tabs too: it's for every world tab");

            main.ToggleSettingsPanel.Execute();

            Assert.IsFalse(main.IsSettingsPanelShown);
            CollectionAssert.Contains(changed, nameof(Main.IsSettingsPanelShown), "so the menu's tick follows");
            Assert.IsFalse(new Preferences(PreferencesFile).IsSettingsPanelShown, "kept for next time");

            main.ToggleSettingsPanel.Execute();
            Assert.IsTrue(main.IsSettingsPanelShown);
        }

        [TestMethod]
        public void Theme_IsKept_AndAnnounced()
        {
            Main main = NewMain();
            List<string> changed = new List<string>();
            main.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);
            Assert.AreEqual(AppTheme.System, main.Theme);

            main.Theme = AppTheme.Dark;

            Assert.AreEqual(AppTheme.Dark, main.Theme);
            CollectionAssert.Contains(changed, nameof(Main.Theme), "so the menu's tick follows");
            Assert.AreEqual(AppTheme.Dark, new Preferences(PreferencesFile).Theme);
        }

        [TestMethod]
        public void AChangeMadeElsewhere_IsAnnounced_AndAnOldPreferencesIsLetGo()
        {
            Preferences old = new Preferences(PreferencesFile), current = new Preferences(Path.Combine(folder, "other.txt"));
            Main main = new Main { Preferences = old };
            main.Preferences = current;
            List<string> changed = new List<string>();
            main.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);

            old.Theme = AppTheme.Light;
            Assert.IsEmpty(changed, "no longer the main view's");

            current.IsSettingsPanelShown = false;
            CollectionAssert.Contains(changed, nameof(Main.IsSettingsPanelShown));
            Assert.IsFalse(main.IsSettingsPanelShown);
        }

        [TestMethod]
        public void RenameTab_ShowsAHiddenSettingsPanel_AsTheNameBoxIsInIt()
        {
            Main main = NewMain();
            WorldTab tab = new WorldTab(Platosphere.Core.Model.World.Geometry.Octahedron);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            main.IsSettingsPanelShown = false;
            int requests = 0;
            tab.RenameRequested += (sender, e) => requests++;

            main.RenameTab.Execute(null);

            Assert.IsTrue(main.IsSettingsPanelShown);
            Assert.AreEqual(1, requests);
        }
    }
}
