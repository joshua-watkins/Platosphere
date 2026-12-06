using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model.World;
using PlateCarree.ViewModel;

namespace PlateCarree.ViewModelTests
{
    [TestClass]
    public class CommandTests : FileTests
    {
        [TestMethod]
        public async Task AsyncCommand_IsDisabledWhileRunning()
        {
            TaskCompletionSource finish = new TaskCompletionSource();
            int runs = 0;
            AsyncRelayCommand command = new AsyncRelayCommand(() => { runs++; return finish.Task; }, "Failed");
            int changes = 0;
            command.CanExecuteChanged += (sender, e) => changes++;

            Task running = command.ExecuteAsync();
            Assert.IsTrue(command.IsRunning);
            Assert.IsFalse(command.CanExecute(null));

            await command.ExecuteAsync(); // Ignored: already running.
            Assert.AreEqual(1, runs);

            finish.SetResult();
            await running;
            Assert.IsTrue(command.CanExecute(null));
            Assert.AreEqual(2, changes, "disabled, then enabled again");
        }

        [TestMethod]
        public async Task AsyncCommand_CatchesFailures()
        {
            AsyncRelayCommand command = new AsyncRelayCommand(() => throw new IOException("disk full"), "Couldn't save");

            await command.ExecuteAsync(); // Reported to the user (no window here, so nowhere), not thrown.

            Assert.IsFalse(command.IsRunning);
            Assert.IsTrue(command.CanExecute(null));
        }

        [TestMethod]
        public async Task AsyncCommand_CatchesFailuresThroughICommand()
        {
            TaskCompletionSource done = new TaskCompletionSource();
            AsyncRelayCommand command = new AsyncRelayCommand(async () =>
            {
                await Task.Yield();
                done.SetResult();
                throw new InvalidOperationException("boom");
            }, "Failed");

            ((ICommand)command).Execute(null); // async void: an escaping exception would crash the test host.
            await done.Task;
            await Task.Delay(50);

            Assert.IsFalse(command.IsRunning);
        }

        [TestMethod]
        public async Task AsyncCommand_PassesItsParameterAndChecksCanExecute()
        {
            List<string> received = new List<string>();
            AsyncRelayCommand<string> command = new AsyncRelayCommand<string>(s => { received.Add(s); return Task.CompletedTask; },
                s => s != "no", "Failed");

            Assert.IsTrue(command.CanExecute("yes"));
            Assert.IsFalse(command.CanExecute("no"));
            await command.ExecuteAsync("yes");
            CollectionAssert.AreEqual(new[] { "yes" }, received);
        }

        [TestMethod]
        public void AsyncCommand_NeedsWork()
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => new AsyncRelayCommand<string>(null, null, "Failed"));
        }

        [TestMethod]
        public void RelayCommand_RunsAndChecks()
        {
            bool allowed = false;
            int runs = 0;
            RelayCommand command = new RelayCommand(() => runs++, () => allowed);
            int changes = 0;
            command.CanExecuteChanged += (sender, e) => changes++;

            Assert.IsFalse(command.CanExecute());
            allowed = true;
            command.OnCanExecuteChanged();
            Assert.IsTrue(((ICommand)command).CanExecute(null));
            ((ICommand)command).Execute(null);
            command.Execute();

            Assert.AreEqual(2, runs);
            Assert.AreEqual(1, changes);
            Assert.ThrowsExactly<ArgumentException>(() => ((ICommand)command).Execute("parameter"));
            Assert.ThrowsExactly<ArgumentNullException>(() => new RelayCommand(null));
        }

        [TestMethod]
        public void RelayCommandOfT_PassesItsParameter()
        {
            List<int> received = new List<int>();
            RelayCommand<int> command = new RelayCommand<int>(received.Add, i => i > 0);

            Assert.IsFalse(command.CanExecute(0));
            command.Execute(5);
            CollectionAssert.AreEqual(new[] { 5 }, received);
            Assert.IsTrue(new RelayCommand<int>(received.Add).CanExecute(0));
        }

        [TestMethod]
        public void Main_NewTabThenChooseAWorld()
        {
            Main main = new Main();
            main.NewTab.Execute();

            NewTab chooser = (NewTab)main.ActiveTab;
            Assert.AreEqual("New", chooser.Title);
            Assert.IsTrue(chooser.IsActive);
            Assert.IsFalse(main.SaveTab.CanExecute(null), "nothing to save on the New tab");

            chooser.NewPlatonicSolid.Execute();

            WorldTab world = (WorldTab)main.ActiveTab;
            Assert.AreEqual(Geometry.Tetrahedron, world.Geometry);
            Assert.HasCount(1, main.OpenTabs, "the New tab is replaced, not added to");
            Assert.IsTrue(world.IsActive);
            Assert.IsTrue(main.SaveTab.CanExecute(null));
            Assert.IsTrue(main.SaveTabAs.CanExecute(null));
            Assert.IsFalse(main.ExportTab.CanExecute(null), "nothing generated yet");
        }

        [TestMethod]
        public void Main_NewProjection()
        {
            Main main = new Main();
            main.NewTab.Execute();
            ((NewTab)main.ActiveTab).NewProjection.Execute();
            Assert.AreEqual(Geometry.Projection, ((WorldTab)main.ActiveTab).Geometry);
        }

        [TestMethod]
        public void Main_OnlyTheActiveTabIsActive()
        {
            Main main = new Main();
            WorldTab first = new WorldTab(Geometry.Cube), second = new WorldTab(Geometry.Cube);
            main.OpenTabs.Add(first);
            main.OpenTabs.Add(second);

            main.ActiveTab = first;
            main.ActiveTab = second;

            Assert.IsFalse(first.IsActive);
            Assert.IsTrue(second.IsActive);
        }

        [TestMethod]
        public async Task Main_OpenFileAddsAnActiveTab()
        {
            string path = PathOf("opened.xtw");
            File.WriteAllText(path, "<World version=\"1\"><Name>Opened</Name><Geometry>Cube</Geometry></World>");
            Main main = new Main();

            await main.OpenFile.ExecuteAsync(path);

            WorldTab tab = (WorldTab)main.ActiveTab;
            Assert.AreEqual("Opened", tab.Title);
            Assert.AreEqual(path, tab.SaveFilePath);
            CollectionAssert.Contains(main.OpenTabs, tab);
        }

        [TestMethod]
        public async Task Main_OpenFileThatFailsAddsNothing()
        {
            string path = PathOf("broken.xtw");
            File.WriteAllText(path, "broken");
            Main main = new Main();

            await main.OpenFile.ExecuteAsync(path); // The error is reported, not thrown.

            Assert.IsEmpty(main.OpenTabs);
            Assert.IsNull(main.ActiveTab);
        }

        [TestMethod]
        public async Task Main_SaveWritesToTheTabsFile()
        {
            Main main = new Main();
            WorldTab tab = new WorldTab(Geometry.Cube);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            await tab.SaveAsync(PathOf("first.xtw"));
            tab.Tilt = 30;

            await main.SaveTab.ExecuteAsync(); // Has a file, so no dialog.

            StringAssert.Contains(File.ReadAllText(PathOf("first.xtw")), "<Tilt>30</Tilt>");
        }
    }
}
