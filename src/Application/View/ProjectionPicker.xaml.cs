using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Platosphere.View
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

        /// <summary>A tile's ordinary button shows until the tile has a preview; then the one over the preview does.</summary>
        private Visibility ShowUnloadedTile(bool split, object preview) => split && preview == null ? Visibility.Visible : Visibility.Collapsed;
        private Visibility ShowLoadedTile(bool split, object preview) => split && preview != null ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>The right-click menu's first item: Choose until a map is loaded, then Replace. Split, a tile is clicked instead.</summary>
        private string ChooseText(bool hasMap) => hasMap ? "Replace..." : "Choose...";

        /// <summary>Remove takes away the image, or, split, every tile.</summary>
        private string RemoveText(bool split) => split ? "Remove tiles" : "Remove";

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}