using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.Pickers;
using PlateCarree.Model;

namespace PlateCarree.ViewModel
{
    public class Main : INotifyPropertyChanged
    {
        private const string ObjExtension = ".obj";

        public Main()
        {
            NewTab = new RelayCommand(() =>
            {
                Tab newTab = new NewTab(this);
                OpenTabs.Add(newTab);
                ActiveTab = newTab;
            });
            CloseTab = new AsyncRelayCommand<Tab>(tab => CloseAsync(tab), null, "Couldn't close the tab");
            CloseActiveTab = new AsyncRelayCommand(() => CloseAsync(ActiveTab), () => ActiveTab != null, "Couldn't close the tab");
            OpenTab = new AsyncRelayCommand(async () =>
            {
                string path = await PickWorldFileAsync();
                if (path != null)
                    await OpenFile.ExecuteAsync(path);
            }, "Couldn't open the world");
            OpenFile = new AsyncRelayCommand<string>(path => OpenFileAsync(path), null, "Couldn't open the world");
            Home = new NewTab(this);
            OpenTabs.CollectionChanged += (sender, e) =>
            {
                OnPropertyChanged(nameof(HasTabs));
                OnPropertyChanged(nameof(HasNoTabs));
            };
            SaveTab = new AsyncRelayCommand(() => SaveAsync((WorldTab)ActiveTab, choosePath: false),
                () => ActiveTab is WorldTab, "Couldn't save the world");
            SaveTabAs = new AsyncRelayCommand(() => SaveAsync((WorldTab)ActiveTab, choosePath: true),
                () => ActiveTab is WorldTab, "Couldn't save the world");
            ExportTab = new AsyncRelayCommand(async () =>
            {
                WorldTab worldTab = (WorldTab)ActiveTab;
                FileSavePicker filePicker = NewSavePicker(worldTab.Title);
                filePicker.FileTypeChoices.Add("Wavefront Object", new List<string> { ObjExtension });
                StorageFile file = await filePicker.PickSaveFileAsync();
                if (file != null)
                    await worldTab.ExportObjAsync(file.Path);
            }, () => ActiveTab is WorldTab { GeneratedWorld: not null }, "Couldn't export the world");
        }

        /// <summary>The start panel shown when no tabs are open. It isn't a tab itself.</summary>
        public NewTab Home { get; }

        /// <summary>False when no tabs are open: the window shows <see cref="Home"/> instead of the tabs.</summary>
        public bool HasTabs => OpenTabs.Count > 0;
        public bool HasNoTabs => !HasTabs;

        private RecentWorlds recent;
        /// <summary>
        /// The worlds opened or saved most recently, which the start panel offers. By default the app's own list;
        /// tests give one of their own.
        /// </summary>
        public RecentWorlds Recent
        {
            get => recent ??= SubscribeTo(App.RecentWorlds);
            set => SubscribeTo(value);
        }

        private RecentWorlds SubscribeTo(RecentWorlds list)
        {
            if (recent != null)
                recent.Changed -= RefreshRecentWorlds;
            recent = list;
            recent.Changed += RefreshRecentWorlds;
            RefreshRecentWorlds(this, EventArgs.Empty);
            return recent;
        }

        private void RefreshRecentWorlds(object sender, EventArgs e)
        {
            recentWorlds ??= new ObservableCollection<RecentWorld>();
            recentWorlds.Clear();
            foreach (string path in recent.Paths)
                recentWorlds.Add(new RecentWorld(path));
        }

        private ObservableCollection<RecentWorld> recentWorlds;
        /// <summary><see cref="Recent"/>, for the start panel to show.</summary>
        public ObservableCollection<RecentWorld> RecentWorlds
        {
            get
            {
                _ = Recent; // Loads the list the first time.
                return recentWorlds;
            }
        }

        /// <summary>
        /// Shows <paramref name="tab"/> in <paramref name="placeholder"/>'s place: a New tab is replaced by what was
        /// started or opened from it. With no placeholder open (the start panel shown with no tabs), it's added.
        /// </summary>
        public void Replace(Tab placeholder, Tab tab)
        {
            int index = placeholder == null ? -1 : OpenTabs.IndexOf(placeholder);
            if (index >= 0)
            {
                OpenTabs[index] = tab;
                placeholder.Close();
            }
            else
                OpenTabs.Add(tab);
            ActiveTab = tab;
        }

        /// <summary>
        /// Opens a world from the recent list. If it's been moved or deleted, says so and takes it off the list.
        /// </summary>
        public async Task OpenRecentAsync(string path, Tab replacing)
        {
            if (!File.Exists(path))
            {
                Recent.Remove(path);
                await App.ShowMessageAsync("The world isn't there any more",
                    $"“{path}” has been moved or deleted, so it's been taken off the recent list.");
                return;
            }
            await OpenFileAsync(path, replacing);
        }

        /// <summary>
        /// Shows the open dialog for world setup files. Shared by File > Open and the start panel.
        /// Returns the chosen path, or null if cancelled.
        /// </summary>
        public static async Task<string> PickWorldFileAsync()
        {
            FileOpenPicker filePicker = new FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(filePicker, App.MainWindowHandle);
            filePicker.FileTypeFilter.Add(WorldSetup.FileExtension);
            filePicker.FileTypeFilter.Add(WorldPackage.FileExtension);
            StorageFile file = await filePicker.PickSingleFileAsync();
            return file?.Path;
        }

        /// <summary>
        /// Saves a world tab to its file, or asks where first if it has none (or <paramref name="choosePath"/>).
        /// Returns false if the user cancelled the dialog. Failures throw.
        /// </summary>
        private async Task<bool> SaveAsync(WorldTab worldTab, bool choosePath)
        {
            string path = choosePath || worldTab.SaveFilePath == null ? await PickSavePath(worldTab) : worldTab.SaveFilePath;
            if (path == null)
                return false;
            await worldTab.SaveAsync(path);
            Recent.Add(path);
            return true;
        }

        /// <summary>
        /// Asks where to save a world: the Save As dialog, or null if cancelled. Tests replace it, as the dialog needs
        /// a window.
        /// </summary>
        public Func<WorldTab, Task<string>> PickSavePath { get; set; } = PickSavePathAsync;

        private static async Task<string> PickSavePathAsync(WorldTab worldTab)
        {
            FileSavePicker filePicker = NewSavePicker(worldTab.Title);
            // The dialog defaults to the first choice, so offer the tab's current format first.
            (string Name, string Extension) setup = ("Extensible Terminus World", WorldSetup.FileExtension),
                package = ("Packaged Terminus World (includes the maps)", WorldPackage.FileExtension);
            foreach ((string name, string extension) in worldTab.SaveFilePath != null && WorldTab.IsPackage(worldTab.SaveFilePath)
                ? new[] { package, setup } : new[] { setup, package })
                filePicker.FileTypeChoices.Add(name, new List<string> { extension });
            StorageFile file = await filePicker.PickSaveFileAsync();
            return file?.Path;
        }

        /// <summary>
        /// Asks whether to save a tab's changes before they're lost: the Save / Don't save / Cancel dialog. Tests
        /// replace it.
        /// </summary>
        public Func<Tab, Task<SaveChoice>> AskToSave { get; set; } = tab => App.AskToSaveAsync(tab.Title);

        /// <summary>
        /// Gives the user the chance to save a tab with unsaved changes. It's shown first, so they can see what they're
        /// being asked about. Returns true if the changes are saved or can be let go, and false to keep the tab open:
        /// the user cancelled, cancelled the Save As dialog, or saving failed (which is reported).
        /// </summary>
        private async Task<bool> ConfirmLosingChangesAsync(Tab tab)
        {
            if (!tab.IsDirty)
                return true;
            ActiveTab = tab;
            switch (await AskToSave(tab))
            {
                case SaveChoice.DontSave:
                    return true;
                case SaveChoice.Save:
                    try
                    {
                        return await SaveAsync((WorldTab)tab, choosePath: false);
                    }
                    catch (Exception e)
                    {
                        await App.ShowErrorAsync("Couldn't save the world", e);
                        return false;
                    }
                default:
                    return false;
            }
        }

        /// <summary>True if any open tab has unsaved changes.</summary>
        public bool HasUnsavedChanges => OpenTabs.Any(tab => tab.IsDirty);

        /// <summary>
        /// Before the window closes: offers to save each tab with unsaved changes, in order. Returns false if the
        /// user chose to keep the window open.
        /// </summary>
        public async Task<bool> ConfirmCloseAllAsync()
        {
            foreach (Tab tab in OpenTabs.ToList())
                if (!await ConfirmLosingChangesAsync(tab))
                    return false;
            return true;
        }

        /// <summary>Closes a tab, first offering to save its changes. Returns false if it stayed open.</summary>
        public async Task<bool> CloseAsync(Tab tab)
        {
            if (tab == null || !OpenTabs.Contains(tab))
                return false;
            if (!await ConfirmLosingChangesAsync(tab))
                return false;
            Close(tab);
            return true;
        }

        private static FileSavePicker NewSavePicker(string suggestedName)
        {
            FileSavePicker filePicker = new FileSavePicker() { SuggestedFileName = suggestedName };
            WinRT.Interop.InitializeWithWindow.Initialize(filePicker, App.MainWindowHandle);
            return filePicker;
        }

        /// <summary>
        /// Opens a world file in a new tab, in <paramref name="replacing"/>'s place if that's given and still open,
        /// and puts it at the top of the recent list.
        /// </summary>
        public async Task OpenFileAsync(string path, Tab replacing = null)
        {
            (WorldTab tab, List<string> problems) = await WorldTab.OpenAsync(path);
            Replace(replacing, tab);
            Recent.Add(path);
            if (problems.Count > 0)
                await App.ShowMessageAsync("Some maps couldn't be loaded", string.Join("\n\n", problems));
        }

        /// <summary>
        /// Closes a tab. If it was the active one, the tab that takes its place (or else the one before it) becomes
        /// active. The tab is told it's closed only after it has stopped being active, so its view has already
        /// stopped drawing when it releases its renderer. With the last tab closed, the window shows <see cref="Home"/>.
        /// </summary>
        private void Close(Tab tab)
        {
            int index = tab == null ? -1 : OpenTabs.IndexOf(tab);
            if (index < 0)
                return;

            if (ActiveTab == tab)
                ActiveTab = OpenTabs.Count == 1 ? null : OpenTabs[index + 1 < OpenTabs.Count ? index + 1 : index - 1];
            OpenTabs.RemoveAt(index);
            tab.Close();
        }

        private Tab activeTab;
        public Tab ActiveTab
        {
            get => activeTab;
            set
            {
                if (activeTab != null)
                {
                    activeTab.PropertyChanged -= OnActiveTabChanged;
                    activeTab.IsActive = false;
                }
                activeTab = value;
                if (activeTab != null)
                {
                    activeTab.PropertyChanged += OnActiveTabChanged;
                    activeTab.IsActive = true;
                }

                OnPropertyChanged(nameof(ActiveTab));
                CloseActiveTab.OnCanExecuteChanged();
                SaveTab.OnCanExecuteChanged();
                SaveTabAs.OnCanExecuteChanged();
                ExportTab.OnCanExecuteChanged();
            }
        }

        private void OnActiveTabChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(WorldTab.GeneratedWorld))
                ExportTab.OnCanExecuteChanged();
        }

        public ObservableCollection<Tab> OpenTabs { get; private set; } = new ObservableCollection<Tab>();

        public RelayCommand NewTab { get; private set; }

        /// <summary>Closes the given tab, offering to save it first: each tab's close button.</summary>
        public AsyncRelayCommand<Tab> CloseTab { get; private set; }

        /// <summary>Closes the active tab, offering to save it first: File > Close tab (Ctrl+W).</summary>
        public AsyncRelayCommand CloseActiveTab { get; private set; }

        /// <summary>Asks for a setup file and opens it.</summary>
        public AsyncRelayCommand OpenTab { get; private set; }

        /// <summary>Opens the setup file at the given path in a new tab.</summary>
        public AsyncRelayCommand<string> OpenFile { get; private set; }

        public AsyncRelayCommand SaveTab { get; private set; }

        public AsyncRelayCommand SaveTabAs { get; private set; }

        public AsyncRelayCommand ExportTab { get; private set; }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
