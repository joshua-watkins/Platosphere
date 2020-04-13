using PlateCarree.ViewModel;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace PlateCarree.View
{
    public sealed partial class Main : Page
    {
        public Main()
        {
            InitializeComponent();
            Window.Current.SetTitleBar(TitleBar);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            VM.OpenTabs.Add((Tab)e.Parameter);
            VM.ActiveTab = (Tab)e.Parameter;

            base.OnNavigatedTo(e);
        }
    }
}