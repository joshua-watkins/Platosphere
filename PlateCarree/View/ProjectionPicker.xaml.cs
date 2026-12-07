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
        private string PickerMessage => $"Select {MapType} image...";

        /// <summary>What a tile's button reads as: "Topography tile A1".</summary>
        private string TileName(string tile) => $"{char.ToUpperInvariant(MapType[0])}{MapType[1..]} tile {tile}";

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}