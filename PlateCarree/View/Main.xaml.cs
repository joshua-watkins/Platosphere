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

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            VM.OpenTabs.Add((Tab)e.Parameter);
            VM.ActiveTab = (Tab)e.Parameter;

            base.OnNavigatedTo(e);
        }
    }
}
