using PlateCarree.Model.World;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace PlateCarree.ViewModel
{
    public class Start
    {
        public RelayCommand NewProjection { get; private set; } = new RelayCommand(() =>
        {
            ((Frame)Window.Current.Content).Navigate(typeof(View.Main), new WorldTab(Geometry.Projection));
        });

        public RelayCommand NewPlatonicSolid { get; private set; } = new RelayCommand(() =>
        {
            ((Frame)Window.Current.Content).Navigate(typeof(View.Main), new WorldTab(Geometry.Tetrahedron));
        });

        public RelayCommand OpenFile { get; private set; } = new RelayCommand(() =>
        {
            //HexColor color = new HexColor();
            //color.PropertyChanged += (sender, eventArgs) => GeneratePattern.RaiseCanExecuteChanged();
            //ColorList.Add(color);
        });
    }
}