using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PlateCarree.View
{
    /// <summary>
    /// Text outlined in the background colour, to stay readable over a picture: the map previews under the map
    /// pickers' buttons. The text takes the control's Foreground.
    /// </summary>
    public sealed partial class OutlinedText : UserControl
    {
        public OutlinedText()
        {
            InitializeComponent();
        }

        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(OutlinedText), new PropertyMetadata(""));

        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }
    }
}
