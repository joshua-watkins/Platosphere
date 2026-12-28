using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Platosphere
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
            // The taskbar and Alt+Tab show the window's icon, which isn't taken from the .exe's by itself. It's the
            // one chosen in View > App icon; the .exe's own, which Explorer and shortcuts show, is always the logo.
            ShowAppIcon();
            ShowTheme();
            App.Preferences.Changed += (sender, e) =>
            {
                ShowAppIcon();
                ShowTheme();
            };
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(Page.TitleBar);
            AppWindow.Closing += ConfirmClose;
            Activated += (sender, args) => Page.ShowActive(args.WindowActivationState != WindowActivationState.Deactivated);
            ColorCaptionButtons();
            Page.ActualThemeChanged += (sender, args) => ColorCaptionButtons();
        }

        /// <summary>
        /// Colours the minimize, maximize and close buttons from the theme, like the rest of the title bar. Windows
        /// draws them, so they don't follow the theme's brushes by themselves.
        /// </summary>
        private void ColorCaptionButtons()
        {
            Windows.UI.Color Color(string key) => View.ThemeResources.Color(Page, key);
            Windows.UI.Color content = Color("PrimaryContentBrush"), emphasized = Color("EmphesizedContentBrush"), dim = Color("SecondaryContentBrush");
            Windows.UI.Color hover = content, pressed = content;
            hover.A = 0x26;
            pressed.A = 0x40;

            AppWindowTitleBar titleBar = AppWindow.TitleBar;
            titleBar.ButtonBackgroundColor = titleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
            titleBar.ButtonForegroundColor = content;
            titleBar.ButtonInactiveForegroundColor = dim;
            titleBar.ButtonHoverBackgroundColor = hover;
            titleBar.ButtonHoverForegroundColor = emphasized;
            titleBar.ButtonPressedBackgroundColor = pressed;
            titleBar.ButtonPressedForegroundColor = emphasized;
        }

        private void ShowAppIcon()
        {
            AppWindow.SetIcon(App.AppIconFile(App.Preferences.AppIcon));
            Page.ShowAppIcon(App.Preferences.AppIcon);
        }

        /// <summary>
        /// View > Theme: the page, and so everything in the window, in light or dark, or as Windows is set (the app's
        /// own theme follows Windows). The page raises ActualThemeChanged, which recolours what isn't done by XAML.
        /// </summary>
        private void ShowTheme() => Page.RequestedTheme = View.ThemeResources.ToElementTheme(App.Preferences.Theme);

        public View.Main MainPage => Page;

        private bool isCloseConfirmed;

        /// <summary>
        /// The window is closing: if any tab has unsaved changes, hold the close and offer to save them. The window
        /// closes once every one is saved or let go, and stays open if the user cancels.
        /// </summary>
        private async void ConfirmClose(AppWindow sender, AppWindowClosingEventArgs args)
        {
            if (!isCloseConfirmed)
                Page.VM.RememberAllPreviews(); // Each world as last seen, for the recent list next time.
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
