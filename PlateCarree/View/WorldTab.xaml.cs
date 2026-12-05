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
            background = ((SolidColorBrush)Application.Current.Resources["PrimaryBackgroundBrush"]).Color;

            Loaded += (sender, e) => { isLoaded = true; UpdateRenderLoop(); };
            Unloaded += (sender, e) => { isLoaded = false; UpdateRenderLoop(); };
        }

        private readonly Windows.UI.Color background;
        private bool isLoaded, isRendering;

        /// <summary>
        /// Draws every frame only while this view is on screen and its tab is selected. Hidden tabs cost nothing,
        /// and an unloaded view drops its subscription, so CompositionTarget no longer keeps it alive.
        /// </summary>
        private void UpdateRenderLoop()
        {
            bool shouldRender = isLoaded && VM?.IsActive == true;
            if (shouldRender == isRendering)
                return;

            isRendering = shouldRender;
            if (shouldRender)
                CompositionTarget.Rendering += UpdateRendererFrame;
            else
                CompositionTarget.Rendering -= UpdateRendererFrame;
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
                UpdateRenderLoop();
            }
        }

        /// <summary>Passes the view model's display settings to the renderer.</summary>
        private void ApplyViewSettings(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewModel.WorldTab.Tilt))
                Renderer.ModelTransform = Matrix4x4.CreateRotationX(MathF.PI * VM.Tilt / 180f);
            else if (e.PropertyName == nameof(ViewModel.WorldTab.IsActive))
                UpdateRenderLoop();
        }

        public MeshRenderer Renderer { get; } = new MeshRenderer();

        private void UpdateRendererFrame(object sender, object e)
        {
            if (Renderer.IsReady)
                Renderer.UpdateFrame(background);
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
