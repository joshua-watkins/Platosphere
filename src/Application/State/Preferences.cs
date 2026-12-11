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

        private const string AppIconKey = "AppIcon";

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
                if (!AppIcons.Contains(value, StringComparer.Ordinal) || value == AppIcon)
                    return;
                values[AppIconKey] = value;
                Save();
                Changed?.Invoke(this, EventArgs.Empty);
            }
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
}
