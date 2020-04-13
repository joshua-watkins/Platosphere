using PlateCarree.Model.World;

namespace PlateCarree.ViewModel
{
    public class NewTab : Tab
    {
        public NewTab(Main main)
        {
            Title = "New";

            NewProjection = new RelayCommand(() =>
            {
                main.ActiveTab = main.OpenTabs[main.OpenTabs.IndexOf(this)] = new WorldTab(Geometry.Projection);
            });
            NewPlatonicSolid = new RelayCommand(() =>
            {
                main.ActiveTab = main.OpenTabs[main.OpenTabs.IndexOf(this)] = new WorldTab(Geometry.Tetrahedron);
            });
        }

        public RelayCommand NewProjection { get; private set; }

        public RelayCommand NewPlatonicSolid { get; private set; }
    }
}