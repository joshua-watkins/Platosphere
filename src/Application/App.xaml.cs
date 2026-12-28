using System;
using System.Linq;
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
                return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Platosphere");
            }
        }

        /// <summary>The worlds the app comes with, in the Worlds folder beside it once installed.</summary>
        public static State.DefaultWorlds DefaultWorlds { get; } = new State.DefaultWorlds(System.IO.Path.Combine(AppContext.BaseDirectory, "Worlds"));

        private static State.RecentWorlds recentWorlds;
        /// <summary>The worlds opened or saved most recently, kept between runs. The first run starts it with the default worlds.</summary>
        public static State.RecentWorlds RecentWorlds
            => recentWorlds ??= new State.RecentWorlds(System.IO.Path.Combine(DataFolder, "recent.txt"), DefaultWorlds.Paths);

        private static State.WorldPreviews worldPreviews;
        /// <summary>
        /// The pictures of worlds as last seen, for the recent list, in the data folder's Previews. The first time
        /// it's used in a run, the default worlds get the pictures that come with them, and the pictures of worlds no
        /// longer on the list are deleted.
        /// </summary>
        public static State.WorldPreviews WorldPreviews
        {
            get
            {
                if (worldPreviews == null)
                {
                    worldPreviews = new State.WorldPreviews(System.IO.Path.Combine(DataFolder, "Previews"));
                    worldPreviews.AddDefaults(DefaultWorlds);
                    worldPreviews.RemoveAllBut(RecentWorlds.Paths.Concat(DefaultWorlds.Paths));
                }
                return worldPreviews;
            }
        }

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
            // Unpackaged apps don't get the command line in args.Arguments, so read the process's own.
            string[] commandLine = Environment.GetCommandLineArgs();
            if (commandLine.Length == 4 && commandLine[1] == "--preview")
            {
                MakePreviewAndExit(commandLine[2], commandLine[3]);
                return;
            }
            MainWindow = new MainWindow();
            MainWindow.Closed += (sender, e) => PackageWorkspace.Dispose();
            // A setup file passed on the command line (or by double-clicking an associated file) opens directly.
            if (commandLine.Length > 1 && System.IO.File.Exists(commandLine[1]))
                MainWindow.MainPage.OpenAtStartup(System.IO.Path.GetFullPath(commandLine[1]));
            MainWindow.Activate();
        }

        /// <summary>
        /// Platosphere.exe --preview &lt;world&gt; &lt;picture.png&gt;: opens the world, generates it and saves its
        /// picture as the recent list shows it, with no window, then exits: 0 if the picture was saved, 1 if not.
        /// tools\Make-WorldPreviews.ps1 uses it for the default worlds' pictures. It runs here, on the UI thread,
        /// because reading maps needs it.
        /// </summary>
        private static async void MakePreviewAndExit(string worldPath, string picturePath)
        {
            int exitCode = 1;
            try
            {
                (ViewModel.WorldTab tab, var problems) = await ViewModel.WorldTab.OpenAsync(System.IO.Path.GetFullPath(worldPath));
                foreach (string problem in problems)
                    Console.Error.WriteLine(problem);
                using Rendering.MeshRenderer renderer = new Rendering.MeshRenderer();
                // What the view gives the renderer (View\WorldTab.xaml.cs): the saved camera, the tilt and the relief.
                tab.Camera = renderer.Camera;
                renderer.ModelTransform = System.Numerics.Matrix4x4.CreateRotationX(MathF.PI * tab.Tilt / 180f);
                renderer.ReliefExaggeration = tab.ReliefExaggeration;
                tab.Renderer = renderer; // An opened world starts generating once it has a renderer.
                await tab.GeneratingOnOpen;
                byte[] pixels = problems.Count == 0 ? tab.CapturePreview(State.WorldPreviews.Size) : null;
                if (pixels != null)
                {
                    using (System.IO.FileStream stream = System.IO.File.Create(picturePath))
                        Core.Model.Export.PngWriter.WriteRgbaFromBgra(stream, pixels, State.WorldPreviews.Size, State.WorldPreviews.Size);
                    exitCode = 0;
                }
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
            }
            finally
            {
                PackageWorkspace.Dispose();
            }
            Environment.Exit(exitCode);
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
                    RequestedTheme = MainWindow.MainPage.ActualTheme, // A dialog doesn't take the window's theme by itself.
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
                    RequestedTheme = MainWindow.MainPage.ActualTheme, // A dialog doesn't take the window's theme by itself.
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
            View.ExportDialog dialog = new View.ExportDialog(settings) { XamlRoot = MainWindow.Content.XamlRoot, RequestedTheme = MainWindow.MainPage.ActualTheme };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }

    }
}
