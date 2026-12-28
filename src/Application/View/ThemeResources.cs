using Microsoft.UI.Xaml;

namespace Platosphere.View
{
    /// <summary>
    /// The app's theme resources for the theme an element shows. View > Theme sets the window's content to light or
    /// dark, but <c>Application.Current.Resources[key]</c> still gives the app's own theme, which follows Windows: so
    /// code that takes a colour for itself, rather than through <c>{ThemeResource}</c>, looks it up here.
    /// </summary>
    public static class ThemeResources
    {
        /// <summary>A resource from the Solarized theme <paramref name="element"/> shows, or the app's if it's in neither.</summary>
        public static object Get(FrameworkElement element, string key)
        {
            string theme = element.ActualTheme == ElementTheme.Light ? "Light" : "Dark";
            var merged = Application.Current.Resources.MergedDictionaries;
            for (int i = merged.Count - 1; i >= 0; i--) // The app's own come after the controls'.
                if (merged[i] is not Microsoft.UI.Xaml.Controls.XamlControlsResources
                    && merged[i].ThemeDictionaries.TryGetValue(theme, out object found)
                    && found is ResourceDictionary dictionary && dictionary.TryGetValue(key, out object value))
                    return value;
            return Application.Current.Resources[key];
        }

        /// <summary>The colour of a theme's solid colour brush.</summary>
        public static Windows.UI.Color Color(FrameworkElement element, string key)
            => ((Microsoft.UI.Xaml.Media.SolidColorBrush)Get(element, key)).Color;

        /// <summary>What <see cref="FrameworkElement.RequestedTheme"/> is for a <see cref="State.AppTheme"/>.</summary>
        public static ElementTheme ToElementTheme(State.AppTheme theme) => theme switch
        {
            State.AppTheme.Light => ElementTheme.Light,
            State.AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
    }
}
