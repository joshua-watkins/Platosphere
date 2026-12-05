using System;
using System.ComponentModel;
using System.Numerics;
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

        private ViewModel.WorldTab vm;
        public ViewModel.WorldTab VM
        {
            get => vm;
            set
            {
                if (vm != null)
                    vm.PropertyChanged -= ApplyViewSettings;
                vm = value;
                if (vm != null)
                {
                    vm.PropertyChanged += ApplyViewSettings;
                    ApplyViewSettings(vm, new PropertyChangedEventArgs(nameof(ViewModel.WorldTab.Tilt)));
                }
            }
        }

        /// <summary>Passes the view model's display settings to the renderer.</summary>
        private void ApplyViewSettings(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewModel.WorldTab.Tilt))
                Renderer.ModelTransform = Matrix4x4.CreateRotationX(MathF.PI * VM.Tilt / 180f);
        }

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
