using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PlateCarree.Rendering;

namespace PlateCarree.View
{
    public sealed partial class WorldTab : UserControl
    {
        public WorldTab()
        {
            InitializeComponent();
            Renderer.AttachTo(RenderPanel);
            CompositionTarget.Rendering += UpdateRendererFrame;
        }

        public ViewModel.WorldTab VM { get; set; }

        public MeshRenderer Renderer { get; } = new MeshRenderer();

        private void UpdateRendererFrame(object sender, object e)
        {
            if (Renderer.IsReady)
                Renderer.UpdateFrame(((SolidColorBrush)Application.Current.Resources["PrimaryBackgroundBrush"]).Color);
        }

        private void ResizeRenderer(object sender, SizeChangedEventArgs e)
        {
            Renderer.Resize(e.NewSize.Width, e.NewSize.Height, RenderPanel.CompositionScaleX, RenderPanel.CompositionScaleY);
        }

        private void RescaleRenderer(SwapChainPanel sender, object args)
        {
            Renderer.Resize(sender.ActualWidth, sender.ActualHeight, sender.CompositionScaleX, sender.CompositionScaleY);
        }
    }
}
