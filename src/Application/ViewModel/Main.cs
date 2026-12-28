using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.Pickers;
using Platosphere.Core.Model;
using Platosphere.State;

namespace Platosphere.ViewModel
{
    public class Main : INotifyPropertyChanged
    {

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
                if (!await AskExportSettings(worldTab))
                    return;
                string path = await PickExportPath(worldTab);
                if (path != null)
                    await worldTab.ExportAsync(worldTab.ExportSettings, path);
            }, () => ActiveTab is WorldTab { GeneratedWorld: not null }, "Couldn't export the world");
            SaveAll = new AsyncRelayCommand(SaveAllAsync, () => OpenTabs.Any(tab => tab is WorldTab), "Couldn't save the world");
            OpenRecent = new AsyncRelayCommand<string>(path => OpenRecentAsync(path, ActiveTab as NewTab), null, "Couldn't open the world");
            ClearRecent = new RelayCommand(() => Recent.Clear(), () => RecentWorlds.Count > 0);
            Generate = new AsyncRelayCommand(() => ActiveWorld.GenerateWorld.ExecuteAsync(ActiveWorld.Renderer),
                () => ActiveWorld?.Renderer != null && ActiveWorld.GenerateWorld.CanExecute(null), "Couldn't generate the world");
            CancelGenerating = new RelayCommand(() => ActiveWorld.CancelGenerating.Execute(), () => ActiveWorld?.CanCancelGenerating == true);
            Undo = new RelayCommand(() => ActiveWorld.Undo.Execute(), () => ActiveWorld?.CanUndo == true);
            Redo = new RelayCommand(() => ActiveWorld.Redo.Execute(), () => ActiveWorld?.CanRedo == true);
            ResetView = new RelayCommand(() => ActiveWorld.ResetView(), () => HasActiveWorld);
            ZoomIn = new RelayCommand(() => ActiveWorld.Zoom(1), () => HasActiveWorld);
            ZoomOut = new RelayCommand(() => ActiveWorld.Zoom(-1), () => HasActiveWorld);
            LookAtNorthPole = new RelayCommand(() => ActiveWorld.LookAt(90, 0), () => HasActiveWorld);
            LookAtSouthPole = new RelayCommand(() => ActiveWorld.LookAt(-90, 0), () => HasActiveWorld);
            LookAtOrigin = new RelayCommand(() => ActiveWorld.LookAt(0, 0), () => HasActiveWorld);
            OpenTabs.CollectionChanged += (sender, e) => SaveAll.OnCanExecuteChanged();
            DuplicateTab = new RelayCommand<Tab>(tab => Duplicate((WorldTab)(tab ?? ActiveTab)), tab => (tab ?? ActiveTab) is WorldTab);
            RenameTab = new RelayCommand<Tab>(tab =>
            {
                ActiveTab = tab ?? ActiveTab; // So its Name box is on screen,
                IsSettingsPanelShown = true; // and the panel it's in.
                ActiveWorld.RequestRename();
            }, tab => (tab ?? ActiveTab) is WorldTab);
            CopyView = new AsyncRelayCommand(async () =>
            {
                if (ActiveWorld.CaptureView() is (byte[] pixels, int width, int height))
                    await PutImageOnClipboard(pixels, width, height);
            }, () => HasActiveWorld, "Couldn't copy the view");
            CloseOtherTabs = new AsyncRelayCommand<Tab>(async tab =>
            {
                foreach (Tab other in OpenTabs.Where(t => t != tab).ToList())
                    if (!await CloseAsync(other))
                        return; // Kept open to save it, or cancelled: the rest stay too, and it stays shown.
                if (OpenTabs.Contains(tab))
                    ActiveTab = tab;
            }, tab => OpenTabs.Any(t => t != tab), "Couldn't close the tabs");
            CopyPath = new RelayCommand<Tab>(tab => CopyText(((WorldTab)tab).SaveFilePath), HasFile);
            ShowInFolder = new RelayCommand<Tab>(tab => ShowFileInFolder(((WorldTab)tab).SaveFilePath), HasFile);
            OpenTabs.CollectionChanged += (sender, e) => CloseOtherTabs.OnCanExecuteChanged();
            ToggleSettingsPanel = new RelayCommand(() => IsSettingsPanelShown = !IsSettingsPanelShown);
        }

        private static bool HasFile(Tab tab) => tab is WorldTab { SaveFilePath: not null };

        /// <summary>Puts text on the clipboard: a tab's Copy path. Tests replace it.</summary>
        public Action<string> CopyText { get; set; } = Shell.CopyText;

        /// <summary>Shows a file in File Explorer: a tab's Open containing folder. Tests replace it.</summary>
        public Action<string> ShowFileInFolder { get; set; } = Shell.ShowInFolder;

        /// <summary>
        /// Puts a picture on the clipboard, for Edit > Copy view: 32-bit BGRA, top row first, opaque. Tests replace it,
        /// so they don't take over the clipboard.
        /// </summary>
        public Func<byte[], int, int, Task> PutImageOnClipboard { get; set; } = PutImageOnClipboardAsync;

        /// <summary>
        /// As a PNG, which Windows also offers to other programs as a bitmap, so it pastes into anything that takes a
        /// picture. Flushed, so it stays on the clipboard after the app closes.
        /// </summary>
        private static async Task PutImageOnClipboardAsync(byte[] pixels, int width, int height)
        {
            using MemoryStream png = new MemoryStream();
            Core.Model.Export.PngWriter.WriteRgbFromBgra(png, pixels, width, height);
            Windows.Storage.Streams.InMemoryRandomAccessStream stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (Windows.Storage.Streams.DataWriter writer = new Windows.Storage.Streams.DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(png.ToArray());
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            Windows.ApplicationModel.DataTransfer.DataPackage package = new Windows.ApplicationModel.DataTransfer.DataPackage
            {
                RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy,
            };
            package.SetBitmap(Windows.Storage.Streams.RandomAccessStreamReference.CreateFromStream(stream));
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            Windows.ApplicationModel.DataTransfer.Clipboard.Flush();
        }

        /// <summary>Opens a copy of a world in a new tab beside it (see <see cref="WorldTab.Duplicate"/>), and shows it.</summary>
        private void Duplicate(WorldTab tab)
        {
            WorldTab copy = tab.Duplicate();
            int index = OpenTabs.IndexOf(tab);
            OpenTabs.Insert(index < 0 ? OpenTabs.Count : index + 1, copy);
            ActiveTab = copy;
        }

        /// <summary>
        /// File > Save all: saves every world tab with unsaved changes, asking where for any never saved. Stops at
        /// the first one whose Save As dialog is cancelled.
        /// </summary>
        private async Task SaveAllAsync()
        {
            foreach (WorldTab tab in OpenTabs.OfType<WorldTab>().Where(tab => tab.IsDirty).ToList())
            {
                ActiveTab = tab; // So it's clear which world a Save As dialog is for.
                if (!await SaveAsync(tab, choosePath: false))
                    return;
            }
        }

        /// <summary>The active tab if it's a world, or null: what the View and World menus act on.</summary>
        public WorldTab ActiveWorld => ActiveTab as WorldTab;
        public bool HasActiveWorld => ActiveWorld != null;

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

        private DefaultWorlds defaults;
        /// <summary>
        /// The worlds the app comes with, which can be saved elsewhere but not over. By default the app's own; tests
        /// give their own.
        /// </summary>
        public DefaultWorlds Defaults
        {
            get => defaults ??= App.DefaultWorlds;
            set => defaults = value;
        }

        private WorldPreviews previews;
        /// <summary>
        /// The pictures of worlds as last seen, which the recent list shows. By default the app's own cache; tests
        /// give their own.
        /// </summary>
        public WorldPreviews Previews
        {
            get => previews ??= App.WorldPreviews;
            set => previews = value;
        }

        private void RefreshRecentWorlds(object sender, EventArgs e)
        {
            recentWorlds ??= new ObservableCollection<RecentWorld>();
            recentWorlds.Clear();
            foreach (string path in recent.Paths)
                recentWorlds.Add(new RecentWorld(path, Previews.Find(path)));
            ClearRecent?.OnCanExecuteChanged();
        }

        /// <summary>
        /// Keeps a picture of a world tab's generated world as it's shown, for the recent list: when it's saved, when
        /// its tab closes and when the window closes. A world never generated, or never saved, has none to keep.
        /// </summary>
        public void RememberPreview(WorldTab tab)
        {
            if (tab?.SaveFilePath == null)
                return;
            byte[] pixels = tab.CapturePreview(WorldPreviews.Size);
            if (pixels == null)
                return;
            Previews.Save(tab.SaveFilePath, pixels, WorldPreviews.Size, WorldPreviews.Size);
            if (recent != null)
                RefreshRecentWorlds(this, EventArgs.Empty);
        }

        /// <summary>Keeps a picture of every open world: the window is closing.</summary>
        public void RememberAllPreviews()
        {
            foreach (WorldTab tab in OpenTabs.OfType<WorldTab>())
                RememberPreview(tab);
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
        /// Saves a world tab to its file, or asks where first if it has none, if it's one of the default worlds, or if
        /// <paramref name="choosePath"/>. Returns false if the user cancelled the dialog. Failures throw, including
        /// choosing the default worlds' folder.
        /// </summary>
        private async Task<bool> SaveAsync(WorldTab worldTab, bool choosePath)
        {
            string path = choosePath || worldTab.SaveFilePath == null || Defaults.Contains(worldTab.SaveFilePath)
                ? await PickSavePath(worldTab) : worldTab.SaveFilePath;
            if (path == null)
                return false;
            if (Defaults.Contains(path))
                throw new InvalidOperationException("The worlds that come with the app can't be saved over. Save it in another folder.");
            await worldTab.SaveAsync(path);
            Recent.Add(path);
            RememberPreview(worldTab);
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
            (string Name, string Extension) setup = ("Extensible World", WorldSetup.FileExtension),
                package = ("Packaged World (includes the maps)", WorldPackage.FileExtension);
            foreach ((string name, string extension) in worldTab.SaveFilePath != null && WorldTab.IsPackage(worldTab.SaveFilePath)
                ? new[] { package, setup } : new[] { setup, package })
                filePicker.FileTypeChoices.Add(name, new List<string> { extension });
            StorageFile file = await filePicker.PickSaveFileAsync();
            return file?.Path;
        }

        /// <summary>
        /// File > Export...: asks what to export (the format and its options, kept in the tab's
        /// <see cref="WorldTab.ExportSettings"/>), and returns false if cancelled. Tests replace it.
        /// </summary>
        public Func<WorldTab, Task<bool>> AskExportSettings { get; set; } = tab => App.AskExportSettingsAsync(tab.ExportSettings);

        /// <summary>Asks where to export to, as the chosen format: the save dialog, or null if cancelled. Tests replace it.</summary>
        public Func<WorldTab, Task<string>> PickExportPath { get; set; } = PickExportPathAsync;

        private static async Task<string> PickExportPathAsync(WorldTab worldTab)
        {
            FileSavePicker filePicker = NewSavePicker(worldTab.Title);
            (string name, string extension) = worldTab.ExportSettings.FileType;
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
        /// and puts it at the top of the recent list. A default world already on the list keeps its place, so the
        /// worlds the user opens and saves still push the defaults off the end.
        /// </summary>
        public async Task OpenFileAsync(string path, Tab replacing = null)
        {
            (WorldTab tab, List<string> problems) = await WorldTab.OpenAsync(path);
            Replace(replacing, tab);
            if (!Defaults.Contains(path) || !Recent.Paths.Any(p => string.Equals(p, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)))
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

            RememberPreview(tab as WorldTab); // While its renderer is still there.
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
                if (ActiveWorld != null)
                    ActiveWorld.GenerateWorld.CanExecuteChanged -= OnActiveGenerateChanged;
                activeTab = value;
                if (activeTab != null)
                {
                    activeTab.PropertyChanged += OnActiveTabChanged;
                    activeTab.IsActive = true;
                }
                if (ActiveWorld != null)
                    ActiveWorld.GenerateWorld.CanExecuteChanged += OnActiveGenerateChanged;

                OnPropertyChanged(nameof(ActiveTab));
                OnPropertyChanged(nameof(ActiveWorld));
                OnPropertyChanged(nameof(HasActiveWorld));
                CloseActiveTab.OnCanExecuteChanged();
                SaveTab.OnCanExecuteChanged();
                SaveTabAs.OnCanExecuteChanged();
                ExportTab.OnCanExecuteChanged();
                Generate.OnCanExecuteChanged();
                foreach (RelayCommand command in new[] { CancelGenerating, Undo, Redo, ResetView, ZoomIn, ZoomOut, LookAtNorthPole, LookAtSouthPole, LookAtOrigin })
                    command.OnCanExecuteChanged();
                DuplicateTab.OnCanExecuteChanged();
                RenameTab.OnCanExecuteChanged();
                CopyView.OnCanExecuteChanged();
            }
        }

        private void OnActiveTabChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(WorldTab.GeneratedWorld))
                ExportTab.OnCanExecuteChanged();
            else if (e.PropertyName == nameof(WorldTab.CanUndo))
                Undo.OnCanExecuteChanged();
            else if (e.PropertyName == nameof(WorldTab.CanRedo))
                Redo.OnCanExecuteChanged();
            else if (e.PropertyName == nameof(WorldTab.CanCancelGenerating))
                CancelGenerating.OnCanExecuteChanged();
        }

        private void OnActiveGenerateChanged(object sender, EventArgs e) => Generate.OnCanExecuteChanged();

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

        /// <summary>File > Save all (Ctrl+Alt+S).</summary>
        public AsyncRelayCommand SaveAll { get; private set; }

        /// <summary>File > Open recent: opens the world at the given path in a new tab, or in place of an active New tab.</summary>
        public AsyncRelayCommand<string> OpenRecent { get; private set; }

        /// <summary>File > Open recent > Clear recent list.</summary>
        public RelayCommand ClearRecent { get; private set; }

        /// <summary>World > Generate (F5): the active world's Generate button.</summary>
        public AsyncRelayCommand Generate { get; private set; }

        /// <summary>World > Cancel generating (Esc): the active world's Cancel button, while it generates.</summary>
        public RelayCommand CancelGenerating { get; private set; }

        /// <summary>World > Duplicate (Ctrl+Shift+D), and a tab's own menu: a copy of the given world, or the active one, in a new tab.</summary>
        public RelayCommand<Tab> DuplicateTab { get; private set; }

        /// <summary>World > Rename (F2), and a tab's own menu: shows the given world, or the active one, ready to type its name.</summary>
        public RelayCommand<Tab> RenameTab { get; private set; }

        /// <summary>A tab's own menu: closes every other tab, offering to save each first, and stops at the first kept open.</summary>
        public AsyncRelayCommand<Tab> CloseOtherTabs { get; private set; }

        /// <summary>A tab's own menu: its world's file's full path, on the clipboard. Only for a world that's been saved.</summary>
        public RelayCommand<Tab> CopyPath { get; private set; }

        /// <summary>A tab's own menu: its world's file in File Explorer. Only for a world that's been saved.</summary>
        public RelayCommand<Tab> ShowInFolder { get; private set; }

        /// <summary>Edit > Copy view (Ctrl+Shift+C): a picture of the active world's view, as shown, on the clipboard.</summary>
        public AsyncRelayCommand CopyView { get; private set; }

        /// <summary>Edit > Undo and Redo, for the active world's settings and maps.</summary>
        public RelayCommand Undo { get; private set; }
        public RelayCommand Redo { get; private set; }

        /// <summary>The View menu's camera commands, for the active world.</summary>
        public RelayCommand ResetView { get; private set; }
        public RelayCommand ZoomIn { get; private set; }
        public RelayCommand ZoomOut { get; private set; }
        public RelayCommand LookAtNorthPole { get; private set; }
        public RelayCommand LookAtSouthPole { get; private set; }
        public RelayCommand LookAtOrigin { get; private set; }

        private Preferences preferences;
        /// <summary>The app's own settings, kept between runs. By default the app's; tests give their own.</summary>
        public Preferences Preferences
        {
            get
            {
                if (preferences == null)
                    Preferences = App.Preferences;
                return preferences;
            }
            set
            {
                if (preferences != null)
                    preferences.Changed -= ReportPreferences;
                preferences = value;
                preferences.Changed += ReportPreferences;
                ReportPreferences(this, EventArgs.Empty);
            }
        }

        private void ReportPreferences(object sender, EventArgs e)
        {
            OnPropertyChanged(nameof(IsSettingsPanelShown));
            OnPropertyChanged(nameof(Theme));
        }

        /// <summary>View > Settings panel: whether world tabs show their settings, for every tab, kept between runs.</summary>
        public bool IsSettingsPanelShown
        {
            get => Preferences.IsSettingsPanelShown;
            set => Preferences.IsSettingsPanelShown = value;
        }

        /// <summary>Shows or hides the settings panel (Ctrl+B): the whole window is then the view.</summary>
        public RelayCommand ToggleSettingsPanel { get; }

        /// <summary>View > Theme: Windows' light or dark mode, or one of them always, kept between runs.</summary>
        public AppTheme Theme
        {
            get => Preferences.Theme;
            set => Preferences.Theme = value;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
