using PlateCarree.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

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
        }

        /// <summary>The part of the page the window treats as its title bar, for dragging.</summary>
        public UIElement TitleBar => TitleBarArea;

        private void CloseTab(TabView sender, TabViewTabCloseRequestedEventArgs args) => _ = VM.CloseTab.ExecuteAsync((Tab)args.Item);

        private void AddTab(TabView sender, object args) => VM.NewTab.Execute();

        /// <summary>
        /// Opens the world file the app was started with (from the command line, or by double-clicking a file).
        /// If it can't be opened, the error is shown and the start panel stays.
        /// </summary>
        public void OpenAtStartup(string path) => _ = VM.OpenFile.ExecuteAsync(path);
    }
}
