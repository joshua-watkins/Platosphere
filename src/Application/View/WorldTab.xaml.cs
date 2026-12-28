using System;
using System.ComponentModel;
using System.Numerics;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Platosphere.Rendering;
using Vortice.Mathematics;
using Windows.Globalization.NumberFormatting;

namespace Platosphere.View
{
    public sealed partial class WorldTab : UserControl
    {
        public WorldTab()
        {
            InitializeComponent();
            // Shown rounded; a typed value is kept as typed.
            LatitudeBox.NumberFormatter = LongitudeBox.NumberFormatter = TiltBox.NumberFormatter = Format(new IncrementNumberRounder() { Increment = 0.01 });
            ReliefBox.NumberFormatter = Format(new IncrementNumberRounder() { Increment = 0.1 });
            ResolutionBox.NumberFormatter = PlatesBox.NumberFormatter = ErosionBox.NumberFormatter = Format(new IncrementNumberRounder() { Increment = 1 });
            SeedBox.NumberFormatter = Format(new IncrementNumberRounder() { Increment = 1 }, grouped: false);
            LandShareBox.NumberFormatter = Format(new IncrementNumberRounder() { Increment = 0.1 });
            RoughnessBox.NumberFormatter = Format(new IncrementNumberRounder() { Increment = 0.01 });
            // Kilometres for a world, but a few units for the preview, which is on the unit sphere.
            DistanceBox.NumberFormatter = Format(new SignificantDigitsNumberRounder() { SignificantDigits = 4 });
            // To the metre. Ungrouped, as three axes share the panel's width.
            foreach (NumberBox box in new[] { AxisABox, AxisBBox, AxisCBox, HighestBox, DeepestBox })
                box.NumberFormatter = Format(new IncrementNumberRounder() { Increment = 0.001 }, grouped: false);
            Renderer.SwapChainCreated += AttachSwapChain;
            UpdateBackground();

            // View > Theme sets the theme on the window's page, and only the page is told when it changes, not what's
            // in it (seen: this control's own ActualThemeChanged didn't come), so the view listens to the page.
            Loaded += (sender, e) =>
            {
                isLoaded = true;
                UpdateRenderLoop();
                themeRoot = XamlRoot?.Content as FrameworkElement;
                if (themeRoot != null)
                    themeRoot.ActualThemeChanged += UpdateBackground;
                UpdateBackground(); // In the window, it has the window's theme.
                ShowSettingsPanel();
                App.Preferences.Changed += ShowSettingsPanel;
            };
            Unloaded += (sender, e) =>
            {
                isLoaded = false;
                UpdateRenderLoop();
                if (themeRoot != null)
                    themeRoot.ActualThemeChanged -= UpdateBackground;
                themeRoot = null;
                App.Preferences.Changed -= ShowSettingsPanel;
            };
        }

        /// <summary>The colour around the world: the theme's background, so the view is part of the window.</summary>
        private Color4 background;

        /// <summary>The window's content, which View > Theme sets the theme of, while this is in the window.</summary>
        private FrameworkElement themeRoot;

        private void UpdateBackground(FrameworkElement sender = null, object e = null)
        {
            Windows.UI.Color color = ThemeResources.Color(themeRoot ?? this, "PrimaryBackgroundBrush");
            background = new Color4(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
            if (vm != null)
                vm.ViewBackground = background;
        }

        /// <summary>
        /// View > Settings panel (Ctrl+B): the panel at the right, or none, so the view has the whole tab. For every tab,
        /// as the preference is the app's.
        /// </summary>
        private void ShowSettingsPanel(object sender = null, EventArgs e = null)
        {
            bool isShown = App.Preferences.IsSettingsPanelShown;
            SettingsPanel.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
            PanelGapColumn.Width = new GridLength(isShown ? 12 : 0);
            PanelColumn.Width = new GridLength(isShown ? 268 : 0);
        }

        /// <summary>A slider's value as its box shows it: rounded, with no trailing zeros, in the user's format.</summary>
        private static DecimalFormatter Format(INumberRounder rounder, bool grouped = true) => new DecimalFormatter()
        {
            IntegerDigits = 1,
            FractionDigits = 0,
            IsGrouped = grouped,
            NumberRounder = rounder,
        };

        /// <summary>The renderer knows nothing about XAML; this hands its swap chain to the panel.</summary>
        private void AttachSwapChain(object sender, EventArgs e)
            => SwapChainPanelNative.SetSwapChain(RenderPanel, Renderer.SwapChain.NativePointer);
        private bool isLoaded, isRendering;

        /// <summary>
        /// Draws every frame only while this view is on screen and its tab is selected. Hidden tabs cost nothing,
        /// and an unloaded view drops its subscription, so CompositionTarget no longer keeps it alive.
        /// </summary>
        private void UpdateRenderLoop()
        {
            bool shouldRender = isLoaded && !isReleased && VM?.IsActive == true;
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
                {
                    vm.PropertyChanged -= ApplyViewSettings;
                    vm.Closed -= ReleaseRenderer;
                    vm.RenameRequested -= StartRenaming;
                }
                vm = value;
                if (vm != null)
                {
                    vm.PropertyChanged += ApplyViewSettings;
                    vm.Closed += ReleaseRenderer;
                    vm.RenameRequested += StartRenaming;
                    vm.ViewBackground = background; // For pictures of the view.
                    vm.Camera = Renderer.Camera; // So it's saved with the world, and a saved one restored.
                    vm.Renderer = Renderer; // For the menus.
                    ApplyViewSettings(vm, new PropertyChangedEventArgs(nameof(ViewModel.WorldTab.Tilt)));
                    ApplyViewSettings(vm, new PropertyChangedEventArgs(nameof(ViewModel.WorldTab.PreviewMesh)));
                    ApplyViewSettings(vm, new PropertyChangedEventArgs(nameof(ViewModel.WorldTab.ReliefExaggeration)));
                }
                UpdateRenderLoop();
            }
        }

        /// <summary>
        /// World > Rename: the cursor goes to the Name box with the name selected. Queued, so a tab that was only just
        /// selected has been shown first; the box's own focus rectangle shows, as if tabbed to.
        /// </summary>
        private void StartRenaming(object sender, EventArgs e) => DispatcherQueue.TryEnqueue(
            Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                NameBox.StartBringIntoView();
                if (NameBox.Focus(FocusState.Keyboard))
                    NameBox.SelectAll();
            });

        /// <summary>Passes the view model's display settings to the renderer.</summary>
        private void ApplyViewSettings(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewModel.WorldTab.Tilt))
                Renderer.ModelTransform = Matrix4x4.CreateRotationX(MathF.PI * VM.Tilt / 180f);
            else if (e.PropertyName == nameof(ViewModel.WorldTab.ReliefExaggeration))
                Renderer.ReliefExaggeration = VM.ReliefExaggeration; // Takes effect from the next frame.
            else if (e.PropertyName == nameof(ViewModel.WorldTab.IsActive))
                UpdateRenderLoop();
            // Until a world is generated, the view shows the chosen geometry. A generated world stays until the next
            // Generate, even if the geometry changes, as the other settings work the same way.
            else if (e.PropertyName == nameof(ViewModel.WorldTab.PreviewMesh) && VM.GeneratedWorld == null && !isReleased)
            {
                Renderer.Mesh = VM.PreviewMesh;
                Renderer.Camera.Radius = Renderer.Camera.MaxRadius; // Fully zoomed out, as for a generated world.
            }
        }

        public MeshRenderer Renderer { get; } = new MeshRenderer();

        private bool isReleased;

        /// <summary>
        /// The tab was closed: stop drawing, detach the swap chain and release the graphics device, its buffers and
        /// the mesh. Until now every tab kept these until the app exited.
        /// </summary>
        private void ReleaseRenderer(object sender, EventArgs e)
        {
            isReleased = true;
            UpdateRenderLoop();
            SwapChainPanelNative.SetSwapChain(RenderPanel, IntPtr.Zero);
            Renderer.Dispose();
        }

        private void UpdateRendererFrame(object sender, object e)
        {
            if (Renderer.IsReady)
                Renderer.UpdateFrame(background);
        }

        /// <summary>The pointer dragging the world, and where it was last, or null when none is.</summary>
        private uint? dragPointer;
        private Windows.Foundation.Point dragFrom;

        /// <summary>The left mouse button, a finger or a pen on the view starts turning the world.</summary>
        private void StartDrag(object sender, PointerRoutedEventArgs e)
        {
            PointerPoint point = e.GetCurrentPoint(DragSurface);
            if (dragPointer != null || isReleased || (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse && !point.Properties.IsLeftButtonPressed))
                return;
            if (DragSurface.CapturePointer(e.Pointer))
            {
                dragPointer = e.Pointer.PointerId;
                dragFrom = point.Position;
                e.Handled = true;
            }
        }

        /// <summary>Turns the world by how far the pointer moved; the camera's sliders follow.</summary>
        private void ContinueDrag(object sender, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerId != dragPointer)
                return;
            Windows.Foundation.Point position = e.GetCurrentPoint(DragSurface).Position;
            Renderer.Drag(position.X - dragFrom.X, position.Y - dragFrom.Y);
            dragFrom = position;
            e.Handled = true;
        }

        /// <summary>The mouse wheel zooms: away from you brings the camera closer. One notch is 120.</summary>
        private void ZoomView(object sender, PointerRoutedEventArgs e)
        {
            if (isReleased)
                return;
            Renderer.Zoom(e.GetCurrentPoint(DragSurface).Properties.MouseWheelDelta / 120.0);
            e.Handled = true;
        }

        private void EndDrag(object sender, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerId != dragPointer)
                return;
            dragPointer = null;
            DragSurface.ReleasePointerCapture(e.Pointer);
            e.Handled = true;
        }

        private void ResizeRenderer(object sender, SizeChangedEventArgs e)
        {
            if (!isReleased)
                Renderer.Resize(e.NewSize.Width, e.NewSize.Height, RenderPanel.CompositionScaleX, RenderPanel.CompositionScaleY);
        }

        private void RescaleRenderer(SwapChainPanel sender, object args)
        {
            if (!isReleased)
                Renderer.Resize(sender.ActualWidth, sender.ActualHeight, sender.CompositionScaleX, sender.CompositionScaleY);
        }
    }
}
