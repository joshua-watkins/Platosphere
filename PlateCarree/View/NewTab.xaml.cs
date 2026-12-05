using Microsoft.UI.Xaml.Controls;

namespace PlateCarree.View
{
    public sealed partial class NewTab : UserControl
    {
        public NewTab()
        {
            InitializeComponent();
        }

        public ViewModel.NewTab VM { get; set; }
    }
}