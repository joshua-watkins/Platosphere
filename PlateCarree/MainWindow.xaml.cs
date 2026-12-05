using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PlateCarree
{
    /// <summary>
    /// The application window. Hosts a frame; pages supply their own title bar content.
    /// </summary>
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            ExtendsContentIntoTitleBar = true;
        }

        public Frame RootFrame => ContentFrame;
    }
}
