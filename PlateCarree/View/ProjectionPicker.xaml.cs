using System.ComponentModel;
using Microsoft.UI.Xaml.Controls;

namespace PlateCarree.View
{
    public sealed partial class ProjectionPicker : UserControl, INotifyPropertyChanged
    {
        public ProjectionPicker()
        {
            InitializeComponent();
        }

        public ViewModel.ProjectionPicker VM { get; set; }

        private bool isSplitMap = false;
        public bool IsSplitMap
        {
            get => isSplitMap;
            set
            {
                if (value != isSplitMap)
                {
                    isSplitMap = value;
                    OnPropertyChanged(nameof(IsSplitMap));
                    OnPropertyChanged(nameof(IsSingleMap));
                }
            }
        }
        public bool IsSingleMap => !IsSplitMap;
        
        private string mapType;
        public string MapType
        {
            get => mapType;
            set
            {
                if(value != mapType)
                {
                    mapType = value;
                    OnPropertyChanged(nameof(MapType));
                    OnPropertyChanged(nameof(PickerMessage));
                }
            }
        }
        private string PickerMessage => string.Format("Select {0} image...", MapType);

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}