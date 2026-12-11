using System.Reflection;
using Microsoft.UI.Xaml.Controls;

namespace Platosphere.View
{
    /// <summary>Help > About Platosphere: the logo, version, licence, what the app is built with, and its GitHub page.</summary>
    public sealed partial class AboutDialog : ContentDialog
    {
        public AboutDialog()
        {
            InitializeComponent();
            VersionText.Text = "Version " + Version;
        }

        /// <summary>
        /// The app's version, with the commit it was built from when the build recorded one: "26.12.9841.10560 (aea5382)".
        /// </summary>
        public static string Version
        {
            get
            {
                string informational = typeof(AboutDialog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                    ?? typeof(AboutDialog).Assembly.GetName().Version?.ToString(3) ?? "unknown";
                int plus = informational.IndexOf('+');
                if (plus < 0)
                    return informational;
                string commit = informational[(plus + 1)..];
                return $"{informational[..plus]} ({(commit.Length > 7 ? commit[..7] : commit)})";
            }
        }
    }
}
