using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Platosphere.ViewModel;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;

namespace Platosphere.View
{
    /// <summary>
    /// The window's content: the title bar with its menus, and the open tabs, or the start panel when none are open.
    /// </summary>
    public sealed partial class Main : Page
    {
        public Main()
        {
            InitializeComponent();
            // Ctrl+= and Ctrl+- are the keys' own codes, which VirtualKey has no names for; the number pad's work too.
            foreach ((MenuFlyoutItem item, VirtualKey[] keys) in new[]
                { (ZoomInItem, new[] { (VirtualKey)187, VirtualKey.Add }), (ZoomOutItem, new[] { (VirtualKey)189, VirtualKey.Subtract }) })
                foreach (VirtualKey key in keys)
                    item.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = VirtualKeyModifiers.Control, Key = key });
            VM.RecentWorlds.CollectionChanged += (sender, e) => FillOpenRecent();
            FillAppIconMenu();
            FillThemeMenu();
            ActualThemeChanged += (sender, e) => ShowActive(isWindowActive);
            FocusManager.GotFocus += TrackEditTarget;
            FillOpenRecent();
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

        private bool isWindowActive = true;

        /// <summary>Dims the title, as Windows does, while the window isn't the active one.</summary>
        public void ShowActive(bool isActive)
        {
            isWindowActive = isActive;
            WindowTitle.Foreground = (Microsoft.UI.Xaml.Media.Brush)ThemeResources.Get(this, isActive ? "PrimaryContentBrush" : "SecondaryContentBrush");
        }

        private void CloseTab(TabView sender, TabViewTabCloseRequestedEventArgs args) => _ = VM.CloseTab.ExecuteAsync((Tab)args.Item);

        private void AddTab(TabView sender, object args) => VM.NewTab.Execute();

        /// <summary>
        /// A tab's right-click menu (or the menu key, or Shift+F10, on a focused tab): Close, Close others, Rename,
        /// Duplicate, Copy path and Open containing folder, each for that tab, whether or not it's the one shown.
        /// Made fresh each time, so what's available is as of now. Only for the tab itself, not its content.
        /// </summary>
        private void ShowTabMenu(UIElement sender, ContextRequestedEventArgs args)
        {
            if (sender is not TabViewItem { Tag: Tab tab } item
                || (item.Content is DependencyObject content && args.OriginalSource is DependencyObject source && IsWithin(source, content)))
                return;
            MenuFlyout menu = new MenuFlyout();
            void Add(string text, System.Windows.Input.ICommand command)
                => menu.Items.Add(new MenuFlyoutItem { Text = text, CommandParameter = tab, Command = command }); // The parameter first, so it's what's checked.
            Add("Close", VM.CloseTab);
            Add("Close others", VM.CloseOtherTabs);
            if (tab is ViewModel.WorldTab)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
                Add("Rename", VM.RenameTab);
                Add("Duplicate", VM.DuplicateTab);
                menu.Items.Add(new MenuFlyoutSeparator());
                Add("Copy path", VM.CopyPath);
                Add("Open containing folder", VM.ShowInFolder);
            }
            if (args.TryGetPosition(item, out Point point))
                menu.ShowAt(item, point);
            else
                menu.ShowAt(item);
            args.Handled = true;
        }

        /// <summary>File > Open recent: the start panel's list, numbered, then Clear recent list.</summary>
        private void FillOpenRecent()
        {
            OpenRecentMenu.Items.Clear();
            int number = 1;
            foreach (RecentWorld world in VM.RecentWorlds)
            {
                MenuFlyoutItem item = new MenuFlyoutItem { Text = $"{number++}  {world.Path}", Command = VM.OpenRecent, CommandParameter = world.Path };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, world.Name);
                OpenRecentMenu.Items.Add(item);
            }
            if (VM.RecentWorlds.Count == 0)
                OpenRecentMenu.Items.Add(new MenuFlyoutItem { Text = "No recent worlds", IsEnabled = false });
            OpenRecentMenu.Items.Add(new MenuFlyoutSeparator());
            OpenRecentMenu.Items.Add(new MenuFlyoutItem { Text = "Clear recent list", Command = VM.ClearRecent });
        }

        /// <summary>The text or number box the Edit menu's text commands act on: the last one with focus.</summary>
        private TextBox editTarget;

        /// <summary>
        /// Remembers the focused text box. Opening a menu moves focus into it, so the box is kept while focus is in a
        /// menu, and the Edit items are enabled for what it can do at that moment.
        /// </summary>
        private void TrackEditTarget(object sender, FocusManagerGotFocusEventArgs e)
        {
            // Menus open in popups, outside the page; only somewhere else on the page lets the box go.
            if (e.NewFocusedElement is TextBox box)
                editTarget = box;
            else if (e.NewFocusedElement is DependencyObject focused && IsWithin(focused, this) && !IsWithin(focused, Menus))
                editTarget = null;
            bool hasSelection = editTarget?.SelectionLength > 0, isEditable = editTarget is { IsReadOnly: false, IsEnabled: true };
            CutItem.IsEnabled = hasSelection && isEditable;
            CopyItem.IsEnabled = hasSelection;
            PasteItem.IsEnabled = isEditable;
            SelectAllItem.IsEnabled = !string.IsNullOrEmpty(editTarget?.Text);
        }

        private static bool IsWithin(DependencyObject element, DependencyObject ancestor)
        {
            for (; element != null; element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element))
                if (element == ancestor)
                    return true;
            return false;
        }

        /// <summary>
        /// Ctrl+Z and Ctrl+Y in a text box are the box's own undo and redo, of its typing: the world's are left
        /// for when the box isn't focused.
        /// </summary>
        private void UndoOrTextUndo(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            if (FocusManager.GetFocusedElement(XamlRoot) is TextBox)
                args.Handled = true; // Not invoked here; the box gets the key.
        }

        private void CutText(object sender, RoutedEventArgs e) => OnEditTarget(box => box.CutSelectionToClipboard());
        private void CopyText(object sender, RoutedEventArgs e) => OnEditTarget(box => box.CopySelectionToClipboard());
        private void PasteText(object sender, RoutedEventArgs e) => OnEditTarget(box => box.PasteFromClipboard());
        private void SelectAllText(object sender, RoutedEventArgs e) => OnEditTarget(box => box.SelectAll());

        /// <summary>Does a text command, then gives the box focus back so typing carries on there.</summary>
        private void OnEditTarget(Action<TextBox> command)
        {
            if (editTarget is not TextBox box)
                return;
            command(box);
            box.Focus(FocusState.Programmatic);
        }
        /// <summary>The names View > App icon shows for <see cref="State.Preferences.AppIcons"/>, in the same order.</summary>
        private static readonly string[] AppIconNames =
            { "Latitudes", "Americas", "Atlantic", "Europe and Africa", "North America", "Asia and Australia", "Pacific" };

        /// <summary>View > App icon: the logo, Latitudes, or one of six views of the Earth, kept as a preference.</summary>
        private void FillAppIconMenu()
        {
            for (int i = 0; i < State.Preferences.AppIcons.Count; i++)
            {
                string name = State.Preferences.AppIcons[i];
                RadioMenuFlyoutItem item = new RadioMenuFlyoutItem
                {
                    Text = AppIconNames[i],
                    GroupName = "AppIcon",
                    IsChecked = name == App.Preferences.AppIcon,
                };
                item.Click += (sender, e) => App.Preferences.AppIcon = name;
                if (i == 1)
                    AppIconMenu.Items.Add(new MenuFlyoutSeparator());
                AppIconMenu.Items.Add(item);
            }
        }

        /// <summary>
        /// View > Theme: System (as Windows is set), Light or Dark, kept as a preference. The window changes at once
        /// (see MainWindow.ShowTheme); the tick follows the preference.
        /// </summary>
        private void FillThemeMenu()
        {
            foreach ((State.AppTheme theme, string text) in new[]
                { (State.AppTheme.System, "System"), (State.AppTheme.Light, "Light"), (State.AppTheme.Dark, "Dark") })
            {
                RadioMenuFlyoutItem item = new RadioMenuFlyoutItem { Text = text, GroupName = "Theme", IsChecked = VM.Theme == theme };
                item.Click += (sender, e) => VM.Theme = theme;
                VM.PropertyChanged += (sender, e) =>
                {
                    if (e.PropertyName == nameof(ViewModel.Main.Theme))
                        item.IsChecked = VM.Theme == theme;
                };
                ThemeMenu.Items.Add(item);
            }
        }

        /// <summary>Shows the chosen icon at the title bar's left: the logo, or a globe drawn from its SVG.</summary>
        public void ShowAppIcon(string name)
        {
            bool isLogo = name == State.Preferences.DefaultAppIcon;
            if (!isLogo)
            {
                System.Xml.Linq.XElement svg = System.Xml.Linq.XElement.Load(Path.ChangeExtension(App.AppIconFile(name), ".svg"));
                string data = (string)svg.Elements().First(e => e.Name.LocalName == "path").Attribute("d");
                TitleGlobe.Data = (Microsoft.UI.Xaml.Media.Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(
                    typeof(Microsoft.UI.Xaml.Media.Geometry), "F0 " + data); // F0: even-odd, as the SVG's fill-rule.
            }
            TitleLogo.Visibility = isLogo ? Visibility.Visible : Visibility.Collapsed;
            TitleGlobe.Visibility = isLogo ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>File > Exit: closes the window, which first offers to save any changes.</summary>
        private void Exit(object sender, RoutedEventArgs e) => App.MainWindow.Close();

        /// <summary>View > Full screen (F11): the window fills the screen without its title bar, or goes back.</summary>
        private void ToggleFullScreen(object sender, RoutedEventArgs e)
        {
            AppWindow window = App.MainWindow.AppWindow;
            bool isFullScreen = window.Presenter.Kind == AppWindowPresenterKind.FullScreen;
            window.SetPresenter(isFullScreen ? AppWindowPresenterKind.Default : AppWindowPresenterKind.FullScreen);
            FullScreenItem.IsChecked = !isFullScreen; // F11 doesn't toggle the item by itself.
        }

        /// <summary>The project's home on GitHub, where its README and issues are.</summary>
        public const string GitHubPage = "https://github.com/joshua-watkins/Platosphere";

        private void ShowDocumentation(object sender, RoutedEventArgs e) => _ = Launcher.LaunchUriAsync(new Uri(GitHubPage + "#readme"));

        private void ReportProblem(object sender, RoutedEventArgs e) => _ = Launcher.LaunchUriAsync(new Uri(GitHubPage + "/issues/new"));

        /// <summary>Help > Open data folder: where the recent list is kept, in File Explorer.</summary>
        private void OpenDataFolder(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(App.DataFolder);
            Process.Start(new ProcessStartInfo { FileName = App.DataFolder, UseShellExecute = true });
        }

        /// <summary>Help > Keyboard shortcuts: read from the menu bar, so it lists what the menus actually have.</summary>
        private async void ShowKeyboardShortcuts(object sender, RoutedEventArgs e)
        {
            try
            {
                await new KeyboardShortcutsDialog(KeyboardShortcuts.Groups(MenuShortcuts())) { XamlRoot = XamlRoot, RequestedTheme = ActualTheme }.ShowAsync();
            }
            catch (Exception exception) // Such as another dialog already being open.
            {
                Debug.WriteLine(exception);
            }
        }

        /// <summary>
        /// Every menu item, under its menu's name ("View", or "View > Look at" for a submenu), with the keys its
        /// menu shows: the text that overrides them if there is one (as for Zoom, which has several keys), or else
        /// its first keyboard accelerator. Items with neither have no keys.
        /// </summary>
        private IEnumerable<(string Menu, string Command, string Keys)> MenuShortcuts()
        {
            IEnumerable<(string, string, string)> Walk(string menu, IEnumerable<MenuFlyoutItemBase> items)
            {
                foreach (MenuFlyoutItemBase item in items)
                {
                    if (item is MenuFlyoutSubItem sub)
                        foreach ((string, string, string) inner in Walk($"{menu} > {sub.Text}", sub.Items))
                            yield return inner;
                    else if (item is MenuFlyoutItem command)
                    {
                        string keys = !string.IsNullOrEmpty(command.KeyboardAcceleratorTextOverride) ? command.KeyboardAcceleratorTextOverride
                            : command.KeyboardAccelerators.FirstOrDefault() is KeyboardAccelerator first ? KeyboardShortcuts.Format(first.Modifiers, first.Key)
                            : null;
                        yield return (menu, command.Text, keys);
                    }
                }
            }
            return Menus.Items.SelectMany(menu => Walk(menu.Title, menu.Items));
        }

        private async void ShowAbout(object sender, RoutedEventArgs e)
        {
            try
            {
                await new AboutDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme }.ShowAsync();
            }
            catch (Exception exception) // Such as another dialog already being open.
            {
                Debug.WriteLine(exception);
            }
        }

        /// <summary>
        /// Opens the world file the app was started with (from the command line, or by double-clicking a file).
        /// If it can't be opened, the error is shown and the start panel stays.
        /// </summary>
        public void OpenAtStartup(string path) => _ = VM.OpenFile.ExecuteAsync(path);
    }
}
