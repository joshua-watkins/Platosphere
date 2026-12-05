using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace PlateCarree.ViewModel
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
            OpenTab = new AsyncRelayCommand(async () =>
            {
                FileOpenPicker filePicker = new FileOpenPicker();
                WinRT.Interop.InitializeWithWindow.Initialize(filePicker, App.MainWindowHandle);
                //filePicker.SuggestedStartLocation = PickerLocationId.Desktop;
                filePicker.FileTypeFilter.Add(".xtw");
                StorageFile file = await filePicker.PickSingleFileAsync();
                if (file != null)
                {
                    WorldTab worldTab = new WorldTab(file);
                    await worldTab.LoadFromSaveFile();
                    OpenTabs.Add(worldTab);
                    ActiveTab = worldTab;
                }
            }, "Couldn't open the world");
            SaveTab = new AsyncRelayCommand(async () =>
            {
                WorldTab worldTab = (WorldTab)ActiveTab;
                if (worldTab.SaveFile == null)
                    await SaveTabAs.ExecuteAsync();
                else
                    await worldTab.StoreToSaveFile();
            }, () => ActiveTab is WorldTab, "Couldn't save the world");
            SaveTabAs = new AsyncRelayCommand(async () =>
            {
                WorldTab worldTab = (WorldTab)ActiveTab;
                FileSavePicker filePicker = new FileSavePicker();
                WinRT.Interop.InitializeWithWindow.Initialize(filePicker, App.MainWindowHandle);
                filePicker.FileTypeChoices.Add("Extensible Terminus World", new string[] { ".xtw" });
                StorageFile file = await filePicker.PickSaveFileAsync();
                if (file != null)
                {
                    worldTab.SaveFile = file;
                    await ((WorldTab)ActiveTab).StoreToSaveFile();
                }
            }, () => ActiveTab is WorldTab, "Couldn't save the world");
            ExportTab = new AsyncRelayCommand(async () =>
            {
                WorldTab worldTab = (WorldTab)ActiveTab;
                FileSavePicker filePicker = new FileSavePicker();
                WinRT.Interop.InitializeWithWindow.Initialize(filePicker, App.MainWindowHandle);
                filePicker.FileTypeChoices.Add("Wavefront Object", new string[] { ".obj" });
                filePicker.FileTypeChoices.Add("Serialized Terminus World", new string[] { ".stw" });
                StorageFile file = await filePicker.PickSaveFileAsync();
                if(file != null)
                    await worldTab.ExportToObjFile(file);
            }, () => ActiveTab is WorldTab, "Couldn't export the world");
        }

        private Tab activeTab;
        public Tab ActiveTab
        {
            get => activeTab;
            set
            {
                activeTab = value;
                OnPropertyChanged(nameof(ActiveTab));
                SaveTab.OnCanExecuteChanged();
                SaveTabAs.OnCanExecuteChanged();
                ExportTab.OnCanExecuteChanged();
            }
        }
        public ObservableCollection<Tab> OpenTabs { get; private set; } = new ObservableCollection<Tab>();

        public RelayCommand NewTab { get; private set; }

        public AsyncRelayCommand OpenTab { get; private set; }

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