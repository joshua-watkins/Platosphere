using PlateCarree.Model.World;

namespace PlateCarree.ViewModel
{
    public class Start
    {
        public RelayCommand NewProjection { get; private set; } = new RelayCommand(() =>
        {
            App.RootFrame.Navigate(typeof(View.Main), new WorldTab(Geometry.Projection));
        });

        public RelayCommand NewPlatonicSolid { get; private set; } = new RelayCommand(() =>
        {
            App.RootFrame.Navigate(typeof(View.Main), new WorldTab(Geometry.Tetrahedron));
        });

        public RelayCommand OpenFile { get; private set; } = new RelayCommand(() =>
        {
            //HexColor color = new HexColor();
            //color.PropertyChanged += (sender, eventArgs) => GeneratePattern.RaiseCanExecuteChanged();
            //ColorList.Add(color);
        });
    }
}