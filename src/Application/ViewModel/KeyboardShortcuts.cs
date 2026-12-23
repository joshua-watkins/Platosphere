using System.Collections.Generic;
using System.Linq;
using Windows.System;

namespace Platosphere.ViewModel
{
    /// <summary>One line of Help > Keyboard shortcuts: what it does, and the keys (or mouse action) that do it.</summary>
    public sealed record Shortcut(string Command, string Keys);

    /// <summary>The shortcuts of one menu, under its name; or those of the view, which has no menu.</summary>
    public sealed record ShortcutGroup(string Name, IReadOnlyList<Shortcut> Shortcuts);

    /// <summary>
    /// Help > Keyboard shortcuts. The view reads them from the menu bar itself, so the list can't drift from the
    /// menus; this names the keys as the menus show them, and adds what no menu shows.
    /// </summary>
    public static class KeyboardShortcuts
    {
        /// <summary>A key with its modifiers as Windows writes them: "Ctrl+Shift+S", "F5", "Esc".</summary>
        public static string Format(VirtualKeyModifiers modifiers, VirtualKey key)
        {
            List<string> parts = new List<string>();
            if (modifiers.HasFlag(VirtualKeyModifiers.Control))
                parts.Add("Ctrl");
            if (modifiers.HasFlag(VirtualKeyModifiers.Menu))
                parts.Add("Alt");
            if (modifiers.HasFlag(VirtualKeyModifiers.Shift))
                parts.Add("Shift");
            if (modifiers.HasFlag(VirtualKeyModifiers.Windows))
                parts.Add("Win");
            parts.Add(KeyName(key));
            return string.Join("+", parts);
        }

        private static string KeyName(VirtualKey key) => key switch
        {
            >= VirtualKey.Number0 and <= VirtualKey.Number9 => ((char)('0' + (key - VirtualKey.Number0))).ToString(),
            >= VirtualKey.NumberPad0 and <= VirtualKey.NumberPad9 => "Num " + (char)('0' + (key - VirtualKey.NumberPad0)),
            VirtualKey.Escape => "Esc",
            VirtualKey.Delete => "Del",
            VirtualKey.Add => "Num +",
            VirtualKey.Subtract => "Num -",
            VirtualKey.PageUp => "PgUp",
            VirtualKey.PageDown => "PgDn",
            (VirtualKey)186 => ";",
            (VirtualKey)187 => "=", // No names in VirtualKey: the keys beside Backspace and the slash key, on a US layout.
            (VirtualKey)188 => ",",
            (VirtualKey)189 => "-",
            (VirtualKey)190 => ".",
            (VirtualKey)191 => "/",
            _ => key.ToString(), // Letters, F1 to F24, Tab, Enter, Space, Home, End and so on.
        };

        /// <summary>A menu item's name in the list: as the menu shows it, without the "..." that says it asks more.</summary>
        public static string CommandName(string menuText) => menuText.TrimEnd('.', '…').Trim();

        /// <summary>
        /// The groups the dialog shows: each menu that has shortcuts, in the menu bar's order, its items in the
        /// menu's order; then the view's mouse actions. A menu with none is left out.
        /// </summary>
        public static IReadOnlyList<ShortcutGroup> Groups(IEnumerable<(string Menu, string Command, string Keys)> menuItems)
        {
            List<ShortcutGroup> groups = menuItems
                .Where(item => !string.IsNullOrEmpty(item.Keys))
                .GroupBy(item => item.Menu)
                .Select(group => new ShortcutGroup(group.Key, group.Select(item => new Shortcut(CommandName(item.Command), item.Keys)).ToList()))
                .ToList();
            groups.Add(new ShortcutGroup("The view and tabs", Others));
            return groups;
        }

        /// <summary>What isn't in a menu: turning and zooming the view, and the right-click menus.</summary>
        public static IReadOnlyList<Shortcut> Others { get; } = new[]
        {
            new Shortcut("Turn the world", "Drag"),
            new Shortcut("Zoom in or out", "Mouse wheel"),
            new Shortcut("A tab's or a map's own menu", "Right-click"),
            new Shortcut("Next box or button", "Tab"),
        };
    }
}
