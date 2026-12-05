using Microsoft.UI.Xaml.Controls;

namespace PlateCarree.View
{
    public sealed partial class Start : Page
    {
        public Start()
        {
            InitializeComponent();
            App.MainWindow.SetTitleBar(TitleBar);
        }
    }
}
