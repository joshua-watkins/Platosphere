using System;
using PlateCarree.ViewModel;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.Graphics;

namespace PlateCarree.View
{
    /// <summary>
    /// The window's content: the title bar with its menus, and the open tabs, or the start panel when none are open.
    /// </summary>
    public sealed partial class Main : Page
    {
        public Main()
        {
            InitializeComponent();
            Loaded += (sender, e) =>
            {
                UpdateTitleBarRegions(this, null);
                XamlRoot.Changed += (root, args) => UpdateTitleBarRegions(this, null); // Such as a new DPI.
                // Otherwise the first thing that can take focus, the File menu, gets it with a focus rectangle.
                HomePanel.FocusFirst();
            };
        }

        /// <summary>The part of the page the window treats as its title bar, for dragging.</summary>
        public UIElement TitleBar => TitleBarArea;

        /// <summary>
        /// The whole title bar drags the window, so clicks on it never reach the page. The menu bar's area is let
        /// through so the menus work. Regions are in physical pixels, so this runs again when the scale changes.
        /// </summary>
        private void UpdateTitleBarRegions(object sender, SizeChangedEventArgs e)
        {
            if (XamlRoot?.ContentIslandEnvironment == null)
                return;
            double scale = XamlRoot.RasterizationScale;
            Rect bounds = Menus.TransformToVisual(null).TransformBounds(new Rect(0, 0, Menus.ActualWidth, Menus.ActualHeight));
            InputNonClientPointerSource.GetForWindowId(XamlRoot.ContentIslandEnvironment.AppWindowId).SetRegionRects(
                NonClientRegionKind.Passthrough,
                [new RectInt32((int)Math.Round(bounds.X * scale), (int)Math.Round(bounds.Y * scale),
                    (int)Math.Round(bounds.Width * scale), (int)Math.Round(bounds.Height * scale))]);
        }

        /// <summary>Dims the title, as Windows does, while the window isn't the active one.</summary>
        public void ShowActive(bool isActive)
            => WindowTitle.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[isActive ? "PrimaryContentBrush" : "SecondaryContentBrush"];

        private void CloseTab(TabView sender, TabViewTabCloseRequestedEventArgs args) => _ = VM.CloseTab.ExecuteAsync((Tab)args.Item);

        private void AddTab(TabView sender, object args) => VM.NewTab.Execute();

        /// <summary>
        /// Opens the world file the app was started with (from the command line, or by double-clicking a file).
        /// If it can't be opened, the error is shown and the start panel stays.
        /// </summary>
        public void OpenAtStartup(string path) => _ = VM.OpenFile.ExecuteAsync(path);
    }
}
