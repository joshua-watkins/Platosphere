using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Platosphere
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    public partial class App : Application
    {
        /// <summary>
        /// Initializes the singleton application object.  This is the first line of authored code
        /// executed, and as such is the logical equivalent of main() or WinMain().
        /// </summary>
        public App()
        {
            InitializeComponent();

            // Last resort for exceptions that escape onto the UI thread (commands catch their own).
            // Reporting and carrying on loses less work than letting the process die.
            UnhandledException += async (sender, e) =>
            {
                e.Handled = true;
                await ShowErrorAsync("Something went wrong", e.Exception);
            };
        }

        /// <summary>The application's only window.</summary>
        public static MainWindow MainWindow { get; private set; }

        /// <summary>The window handle, needed to parent file pickers in a desktop app.</summary>
        public static IntPtr MainWindowHandle => WinRT.Interop.WindowNative.GetWindowHandle(MainWindow);

        /// <summary>Where packaged worlds' maps are extracted while they're open.</summary>
        public static State.PackageWorkspace PackageWorkspace { get; } =
            new State.PackageWorkspace(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Platosphere", "Packages"));

        /// <summary>
        /// Where the app keeps its own files, such as the recent worlds list: %LOCALAPPDATA%\Platosphere, or the
        /// folder the PLATOSPHERE_DATA_FOLDER environment variable names (the tests use it to keep their own).
        /// </summary>
        public static string DataFolder
        {
            get
            {
                string folder = Environment.GetEnvironmentVariable("PLATOSPHERE_DATA_FOLDER");
                if (!string.IsNullOrEmpty(folder))
                    return folder;
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                folder = System.IO.Path.Combine(local, "Platosphere");
                // The most recent name first: once the folder exists, the second copy does nothing.
                CopyDataFolder(System.IO.Path.Combine(local, "Tellurion"), folder);
                CopyDataFolder(System.IO.Path.Combine(local, "PlateCarree"), folder);
                return folder;
            }
        }

        /// <summary>
        /// The app was called Plate Carrée, then Tellurion, before it was Platosphere, and kept its files in a folder
        /// of each name. The first time Platosphere looks for its own folder and there isn't one, an old folder's
        /// files are copied into it, so the recent worlds and preferences carry over. They're copied, not moved, so
        /// nothing is lost if the copy fails partway; a file that can't be copied is left behind.
        /// </summary>
        public static void CopyDataFolder(string oldFolder, string newFolder)
        {
            if (System.IO.Directory.Exists(newFolder) || !System.IO.Directory.Exists(oldFolder))
                return;
            try
            {
                System.IO.Directory.CreateDirectory(newFolder);
                foreach (string file in System.IO.Directory.GetFiles(oldFolder))
                {
                    try
                    {
                        System.IO.File.Copy(file, System.IO.Path.Combine(newFolder, System.IO.Path.GetFileName(file)));
                    }
                    catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
            }
        }

        private static State.RecentWorlds recentWorlds;
        /// <summary>The worlds opened or saved most recently, kept between runs.</summary>
        public static State.RecentWorlds RecentWorlds
            => recentWorlds ??= new State.RecentWorlds(System.IO.Path.Combine(DataFolder, "recent.txt"));

        private static State.Preferences preferences;
        /// <summary>The app's own settings, such as its icon, kept between runs.</summary>
        public static State.Preferences Preferences
            => preferences ??= new State.Preferences(System.IO.Path.Combine(DataFolder, "preferences.txt"));

        /// <summary>
        /// The icon file for one of <see cref="State.Preferences.AppIcons"/>: the logo's (Latitudes), or a globe's from
        /// Assets\Globes.
        /// </summary>
        public static string AppIconFile(string name) => name == State.Preferences.DefaultAppIcon
            ? System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Platosphere.ico")
            : System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Globes", name + ".ico");

        /// <summary>
        /// Invoked when the application is launched.
        /// </summary>
        /// <param name="args">Details about the launch request and process.</param>
        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            PackageWorkspace.RemoveUnused(); // Left behind by copies of the app that crashed.
            MainWindow = new MainWindow();
            MainWindow.Closed += (sender, e) => PackageWorkspace.Dispose();
            // A setup file passed on the command line (or by double-clicking an associated file) opens directly.
            // Unpackaged apps don't get it in args.Arguments, so read the process's own command line.
            string[] commandLine = Environment.GetCommandLineArgs();
            if (commandLine.Length > 1 && System.IO.File.Exists(commandLine[1]))
                MainWindow.MainPage.OpenAtStartup(System.IO.Path.GetFullPath(commandLine[1]));
            MainWindow.Activate();
        }

        private static bool isShowingError;

        /// <summary>
        /// Tells the user an operation failed. Only one dialog can be open at a time in a window,
        /// so errors raised while one is showing are dropped (the first is usually the cause).
        /// </summary>
        public static Task ShowErrorAsync(string title, Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"{title}: {exception}");
            return ShowMessageAsync(title, exception.Message);
        }

        /// <summary>Shows a message in a dialog. See <see cref="ShowErrorAsync"/> for when it's dropped.</summary>
        public static async Task ShowMessageAsync(string title, string message)
        {
            if (isShowingError || MainWindow?.Content?.XamlRoot == null)
                return;

            isShowingError = true;
            try
            {
                ContentDialog dialog = new ContentDialog()
                {
                    Title = title,
                    Content = new TextBlock() { Text = message,TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
                    CloseButtonText = "OK",
                    XamlRoot = MainWindow.Content.XamlRoot,
                };
                await dialog.ShowAsync();
            }
            finally
            {
                isShowingError = false;
            }
        }

        /// <summary>
        /// Asks whether to save a tab's changes before they're lost. Escape, or closing the dialog, cancels.
        /// </summary>
        public static async Task<ViewModel.SaveChoice> AskToSaveAsync(string title)
        {
            if (MainWindow?.Content?.XamlRoot == null)
                return ViewModel.SaveChoice.Cancel;
            ContentDialog dialog = new ContentDialog()
            {
                Title = $"Save changes to “{title}”?",
                Content = new TextBlock() { Text = "Your changes will be lost if you don't save them.", TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = "Save",
                SecondaryButtonText = "Don't save",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = MainWindow.Content.XamlRoot,
            };
            return await dialog.ShowAsync() switch
            {
                ContentDialogResult.Primary => ViewModel.SaveChoice.Save,
                ContentDialogResult.Secondary => ViewModel.SaveChoice.DontSave,
                _ => ViewModel.SaveChoice.Cancel,
            };
        }

        /// <summary>File > Export...'s dialog: the format and its options. Returns false if cancelled.</summary>
        public static async Task<bool> AskExportSettingsAsync(ViewModel.ExportSettings settings)
        {
            if (MainWindow?.Content?.XamlRoot == null)
                return false;
            View.ExportDialog dialog = new View.ExportDialog(settings) { XamlRoot = MainWindow.Content.XamlRoot };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }

    }
}
