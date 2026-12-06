using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace PlateCarree
{
    /// <summary>
    /// The application window. Its one page draws its own title bar, and the window asks to save unsaved changes
    /// before it closes.
    /// </summary>
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(Page.TitleBar);
            AppWindow.Closing += ConfirmClose;
        }

        public View.Main MainPage => Page;

        private bool isCloseConfirmed;

        /// <summary>
        /// The window is closing: if any tab has unsaved changes, hold the close and offer to save them. The window
        /// closes once every one is saved or let go, and stays open if the user cancels.
        /// </summary>
        private async void ConfirmClose(AppWindow sender, AppWindowClosingEventArgs args)
        {
            if (isCloseConfirmed || !Page.VM.HasUnsavedChanges)
                return;
            args.Cancel = true;
            if (await Page.VM.ConfirmCloseAllAsync())
            {
                isCloseConfirmed = true;
                Close();
            }
        }
    }
}
