using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

        private void OpenRecent(object sender, ItemClickEventArgs e) => _ = VM.OpenRecent.ExecuteAsync((RecentWorld)e.ClickedItem);

        private void RemoveRecent(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is RecentWorld world)
                VM.RemoveRecent.Execute(world);
        }
    }
}
