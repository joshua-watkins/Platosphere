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

        /// <summary>The same open dialog as File > Open; the Main page then opens the file the same way.</summary>
        public AsyncRelayCommand OpenFile { get; private set; } = new AsyncRelayCommand(async () =>
        {
            string path = await Main.PickWorldFileAsync();
            if (path != null)
                App.RootFrame.Navigate(typeof(View.Main), path);
        }, "Couldn't open the world");
    }
}
