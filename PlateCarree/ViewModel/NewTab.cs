using System.Collections.ObjectModel;
using PlateCarree.Model.World;

namespace PlateCarree.ViewModel
{
    /// <summary>
    /// The start panel: start a world, open one, or reopen a recent one. It's shown on its own when no tabs are open
    /// (<see cref="Main.Home"/>), and in a "New" tab opened with +. Whatever it starts or opens takes the New tab's
    /// place, or, with no tabs open, becomes the first tab.
    /// </summary>
    public class NewTab : Tab
    {
        public NewTab(Main main)
        {
            Title = "New";
            Main = main;

            NewProjection = new RelayCommand(() => main.Replace(this, new WorldTab(Geometry.Projection)));
            NewPlatonicSolid = new RelayCommand(() => main.Replace(this, new WorldTab(Geometry.Tetrahedron)));
            OpenFile = new AsyncRelayCommand(async () =>
            {
                string path = await Main.PickWorldFileAsync();
                if (path != null)
                    await main.OpenFileAsync(path, this);
            }, "Couldn't open the world");
            OpenRecent = new AsyncRelayCommand<RecentWorld>(world => main.OpenRecentAsync(world.Path, this), null, "Couldn't open the world");
            RemoveRecent = new RelayCommand<RecentWorld>(world => main.Recent.Remove(world.Path));
            main.RecentWorlds.CollectionChanged += (sender, e) => OnPropertyChanged(nameof(HasNoRecentWorlds));
        }

        /// <summary>True while the recent list is empty: the panel says what will appear there.</summary>
        public bool HasNoRecentWorlds => RecentWorlds.Count == 0;

        public Main Main { get; }

        public RelayCommand NewProjection { get; private set; }

        public RelayCommand NewPlatonicSolid { get; private set; }

        /// <summary>Asks for a world file and opens it.</summary>
        public AsyncRelayCommand OpenFile { get; private set; }

        /// <summary>Opens a world from the recent list.</summary>
        public AsyncRelayCommand<RecentWorld> OpenRecent { get; private set; }

        /// <summary>Takes a world off the recent list (the file is left alone).</summary>
        public RelayCommand<RecentWorld> RemoveRecent { get; private set; }

        public ObservableCollection<RecentWorld> RecentWorlds => Main.RecentWorlds;
    }
}
