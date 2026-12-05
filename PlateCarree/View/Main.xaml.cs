using PlateCarree.ViewModel;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace PlateCarree.View
{
    public sealed partial class Main : Page
    {
        public Main()
        {
            InitializeComponent();
            App.MainWindow.SetTitleBar(TitleBar);
        }

        /// <summary>
        /// The parameter is either a new tab to show, or the path of a setup file to open
        /// (from the Start page's Open, or the command line).
        /// </summary>
        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            switch (e.Parameter)
            {
                case Tab tab:
                    VM.OpenTabs.Add(tab);
                    VM.ActiveTab = tab;
                    break;
                case string path:
                    // OpenFile reports its own errors. If the file couldn't be opened, show a New tab rather
                    // than an empty window.
                    await VM.OpenFile.ExecuteAsync(path);
                    if (VM.OpenTabs.Count == 0)
                        VM.NewTab.Execute();
                    break;
            }
        }
    }
}
