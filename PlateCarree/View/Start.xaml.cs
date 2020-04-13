using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace PlateCarree.View
{
    public sealed partial class Start : Page
    {
        public Start()
        {
            InitializeComponent();
            Window.Current.SetTitleBar(TitleBar);
        }
    }
}