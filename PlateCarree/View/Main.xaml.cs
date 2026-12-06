using PlateCarree.ViewModel;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace PlateCarree.View
{
    public sealed partial class Main : Page
    {
        public Main()
        {
            InitializeComponent();
            App.MainWindow.SetTitleBar(TitleBar);
            VM.AllTabsClosed += ShowStartPage;
            App.MainWindow.AppWindow.Closing += ConfirmClose;
        }

        /// <summary>With nothing left open, go back to the Start page, as when the app starts without a file.</summary>
        private void ShowStartPage(object sender, System.EventArgs e)
        {
            VM.AllTabsClosed -= ShowStartPage;
            App.MainWindow.AppWindow.Closing -= ConfirmClose;
            Frame.Navigate(typeof(Start));
            Frame.BackStack.Clear();
        }

        private bool isCloseConfirmed;

        /// <summary>
        /// The window is closing: if any tab has unsaved changes, hold the close and offer to save them. The window
        /// closes once every one is saved or let go, and stays open if the user cancels.
        /// </summary>
        private async void ConfirmClose(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
        {
            if (isCloseConfirmed || !VM.HasUnsavedChanges)
                return;
            args.Cancel = true;
            if (await VM.ConfirmCloseAllAsync())
            {
                isCloseConfirmed = true;
                App.MainWindow.Close();
            }
        }

        private void CloseTab(TabView sender, TabViewTabCloseRequestedEventArgs args) => _ = VM.CloseTab.ExecuteAsync((Tab)args.Item);

        private void AddTab(TabView sender, object args) => VM.NewTab.Execute();

        /// <summary>
        /// The parameter is either a new tab to show, or the path of a setup file to open
        /// (from the Start page's Open, or the command line).
        /// </summary>
        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            switch (e.Parameter)
            {
                case Tab tab:
                    VM.OpenTabs.Add(tab);
                    VM.ActiveTab = tab;
                    break;
                case string path:
                    // OpenFile reports its own errors. If the file couldn't be opened, show a New tab rather
                    // than an empty window.
                    await VM.OpenFile.ExecuteAsync(path);
                    if (VM.OpenTabs.Count == 0)
                        VM.NewTab.Execute();
                    break;
            }
        }
    }
}
