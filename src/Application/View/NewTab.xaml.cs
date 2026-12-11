using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Platosphere.ViewModel;

namespace Platosphere.View
{
    /// <summary>The start panel; see <see cref="ViewModel.NewTab"/>.</summary>
    public sealed partial class NewTab : UserControl
    {
        public NewTab()
        {
            InitializeComponent();
        }

        public ViewModel.NewTab VM { get; set; }

        /// <summary>
        /// Puts focus on the first button, as if clicked, so there's no focus rectangle until the keyboard is used.
        /// </summary>
        public void FocusFirst() => FirstButton.Focus(FocusState.Pointer);

        /// <summary>
        /// A recent world's picture, read afresh each time: the same file is rewritten whenever the world is seen
        /// again, so a cached copy would be out of date. Null (no picture) when there's none.
        /// </summary>
        public static ImageSource PreviewImage(string path) => path == null ? null
            : new BitmapImage { CreateOptions = BitmapCreateOptions.IgnoreImageCache, UriSource = new System.Uri(path) };

        private void OpenRecent(object sender, ItemClickEventArgs e) => _ = VM.OpenRecent.ExecuteAsync((RecentWorld)e.ClickedItem);

        private void RemoveRecent(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is RecentWorld world)
                VM.RemoveRecent.Execute(world);
        }
    }
}
