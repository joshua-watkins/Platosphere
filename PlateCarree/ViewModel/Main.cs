using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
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
            OpenTab = new AsyncRelayCommand(async () =>
            {
                string path = await PickWorldFileAsync();
                if (path != null)
                    await OpenFile.ExecuteAsync(path);
            }, "Couldn't open the world");
            OpenFile = new AsyncRelayCommand<string>(OpenFileAsync, null, "Couldn't open the world");
            SaveTab = new AsyncRelayCommand(async () =>
            {
                WorldTab worldTab = (WorldTab)ActiveTab;
                if (worldTab.SaveFilePath == null)
                    await SaveTabAs.ExecuteAsync();
                else
                    await worldTab.SaveAsync(worldTab.SaveFilePath);
            }, () => ActiveTab is WorldTab, "Couldn't save the world");
            SaveTabAs = new AsyncRelayCommand(async () =>
            {
                WorldTab worldTab = (WorldTab)ActiveTab;
                FileSavePicker filePicker = NewSavePicker(worldTab.Title);
                // The dialog defaults to the first choice, so offer the tab's current format first.
                (string Name, string Extension) setup = ("Extensible Terminus World", WorldSetup.FileExtension),
                    package = ("Packaged Terminus World (includes the maps)", WorldPackage.FileExtension);
                foreach ((string name, string extension) in worldTab.SaveFilePath != null && WorldTab.IsPackage(worldTab.SaveFilePath)
                    ? new[] { package, setup } : new[] { setup, package })
                    filePicker.FileTypeChoices.Add(name, new List<string> { extension });
                StorageFile file = await filePicker.PickSaveFileAsync();
                if (file != null)
                    await worldTab.SaveAsync(file.Path);
            }, () => ActiveTab is WorldTab, "Couldn't save the world");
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

        /// <summary>
        /// Shows the open dialog for world setup files. Shared by File > Open and the Start page.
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

        private static FileSavePicker NewSavePicker(string suggestedName)
        {
            FileSavePicker filePicker = new FileSavePicker() { SuggestedFileName = suggestedName };
            WinRT.Interop.InitializeWithWindow.Initialize(filePicker, App.MainWindowHandle);
            return filePicker;
        }

        private async Task OpenFileAsync(string path)
        {
            (WorldTab tab, List<string> problems) = await WorldTab.OpenAsync(path);
            OpenTabs.Add(tab);
            ActiveTab = tab;
            if (problems.Count > 0)
                await App.ShowMessageAsync("Some maps couldn't be loaded", string.Join("\n\n", problems));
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
