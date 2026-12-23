using System.Collections.Generic;
using Microsoft.UI.Xaml.Controls;
using Platosphere.ViewModel;

namespace Platosphere.View
{
    /// <summary>Help > Keyboard shortcuts: every menu's shortcuts, and the view's mouse actions.</summary>
    public sealed partial class KeyboardShortcutsDialog : ContentDialog
    {
        public KeyboardShortcutsDialog(IReadOnlyList<ShortcutGroup> groups)
        {
            Groups = groups;
            InitializeComponent();
        }

        public IReadOnlyList<ShortcutGroup> Groups { get; }
    }
}
