using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace PlateCarree.View
{
    public sealed partial class WorldTab : UserControl
    {
        public WorldTab()
        {
            InitializeComponent();
            CompositionTarget.Rendering += UpdateRendererFrame;
        }

        public ViewModel.WorldTab VM { get; set; }

        private void UpdateRendererFrame(object sender, object e)
        {
            if (Renderer.ImageSource != null)
                Renderer.UpdateFrame(((SolidColorBrush)Application.Current.Resources["PrimaryBackgroundBrush"]).Color);
        }

        public void ResizeRenderer(object sender, SizeChangedEventArgs e)
        {
            Renderer.Width = (int)(Col1.ActualWidth + Col2.ActualWidth + Col3.ActualWidth);
            Renderer.Height = (int)(Row1.ActualHeight + Row2.ActualHeight + Row3.ActualHeight);
        }
    }
}