using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PlateCarree.ViewModel;

namespace PlateCarree.View
{
    /// <summary>The start panel; see <see cref="ViewModel.NewTab"/>.</summary>
    public sealed partial class NewTab : UserControl
    {
        public NewTab()
        {
            InitializeComponent();
        }

        public ViewModel.NewTab VM { get; set; }

        private void OpenRecent(object sender, ItemClickEventArgs e) => _ = VM.OpenRecent.ExecuteAsync((RecentWorld)e.ClickedItem);

        private void RemoveRecent(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is RecentWorld world)
                VM.RemoveRecent.Execute(world);
        }
    }
}
