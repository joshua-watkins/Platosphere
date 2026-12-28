using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Platosphere.State
{
    /// <summary>
    /// The app's own settings, kept between runs in a text file of "name=value" lines. Like the recent list, a
    /// missing, unreadable or damaged file just gives the defaults, and lines it doesn't know are kept, so an older
    /// copy of the app doesn't lose a newer one's settings.
    /// </summary>
    public sealed class Preferences
    {
        /// <summary>
        /// The app icons there are: the logo, Latitudes, then six views of the Earth (see Assets\Globes). Names saved by
        /// older copies of the app, such as "Logo" or "LinesMedium", read as the default.
        /// </summary>
        public static IReadOnlyList<string> AppIcons { get; } = new[]
        {
            "Latitudes", "Americas", "Atlantic", "EuropeAfrica", "NorthAmerica", "Asia", "Pacific",
        };

        public const string DefaultAppIcon = "Latitudes";

        private const string AppIconKey = "AppIcon", SettingsPanelKey = "SettingsPanel", ThemeKey = "Theme";

        private readonly string file;
        private readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <param name="file">Where the preferences are kept. It needn't exist; its folder is created when they're saved.</param>
        public Preferences(string file)
        {
            this.file = Path.GetFullPath(file ?? throw new ArgumentNullException(nameof(file)));
            try
            {
                if (File.Exists(this.file))
                    foreach (string line in File.ReadAllLines(this.file))
                    {
                        int equals = line.IndexOf('=');
                        if (equals > 0)
                            values[line[..equals].Trim()] = line[(equals + 1)..].Trim();
                    }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        /// <summary>Raised after a preference changes.</summary>
        public event EventHandler Changed;

        /// <summary>
        /// Which icon the window shows: one of <see cref="AppIcons"/>. An unknown name, such as one from a newer
        /// copy of the app, reads as the default; setting one is ignored.
        /// </summary>
        public string AppIcon
        {
            get => values.TryGetValue(AppIconKey, out string name) && AppIcons.Contains(name, StringComparer.Ordinal) ? name : DefaultAppIcon;
            set
            {
                if (AppIcons.Contains(value, StringComparer.Ordinal))
                    Set(AppIconKey, value, AppIcon);
            }
        }

        /// <summary>
        /// Whether world tabs show their settings panel, at the window's right (View > Settings panel). Shown unless
        /// hidden: anything but "Hidden" reads as shown.
        /// </summary>
        public bool IsSettingsPanelShown
        {
            get => !(values.TryGetValue(SettingsPanelKey, out string shown) && shown.Equals("Hidden", StringComparison.OrdinalIgnoreCase));
            set => Set(SettingsPanelKey, value ? "Shown" : "Hidden", IsSettingsPanelShown ? "Shown" : "Hidden");
        }

        /// <summary>
        /// The app's colours (View > Theme): Windows' choice, or always light or dark. An unknown name reads as
        /// <see cref="AppTheme.System"/>.
        /// </summary>
        public AppTheme Theme
        {
            get => values.TryGetValue(ThemeKey, out string name) && Enum.TryParse(name, ignoreCase: true, out AppTheme theme)
                && Enum.IsDefined(theme) ? theme : AppTheme.System;
            set
            {
                if (Enum.IsDefined(value))
                    Set(ThemeKey, value.ToString(), Theme.ToString());
            }
        }

        /// <summary>Keeps a new value, saves, and says so; nothing happens if it's the same as now.</summary>
        private void Set(string key, string value, string current)
        {
            if (value == current)
                return;
            values[key] = value;
            Save();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Writes the file, through a temporary one so it's never left half-written. A failure keeps them for this run.</summary>
        private void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string temporary = file + ".tmp";
                File.WriteAllLines(temporary, values.Select(pair => $"{pair.Key}={pair.Value}"));
                File.Move(temporary, file, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>The app's colours: Windows' light or dark mode, or one of them always.</summary>
    public enum AppTheme
    {
        System,
        Light,
        Dark,
    }
}
