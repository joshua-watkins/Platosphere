using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.ViewModel;
using Windows.System;

namespace Platosphere.Application.Tests
{
    /// <summary>Help > Keyboard shortcuts: naming the keys, and grouping the menus' items.</summary>
    [TestClass]
    public class KeyboardShortcutsTests
    {
        [TestMethod]
        [DataRow(VirtualKeyModifiers.Control, VirtualKey.N, "Ctrl+N")]
        [DataRow(VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, VirtualKey.S, "Ctrl+Shift+S")]
        [DataRow(VirtualKeyModifiers.Control | VirtualKeyModifiers.Menu, VirtualKey.S, "Ctrl+Alt+S")]
        [DataRow(VirtualKeyModifiers.None, VirtualKey.F5, "F5")]
        [DataRow(VirtualKeyModifiers.None, VirtualKey.Escape, "Esc")]
        [DataRow(VirtualKeyModifiers.Control, VirtualKey.Number0, "Ctrl+0")]
        [DataRow(VirtualKeyModifiers.Control, (VirtualKey)187, "Ctrl+=")]
        [DataRow(VirtualKeyModifiers.Control, (VirtualKey)189, "Ctrl+-")]
        [DataRow(VirtualKeyModifiers.Control, VirtualKey.Add, "Ctrl+Num +")]
        [DataRow(VirtualKeyModifiers.Windows | VirtualKeyModifiers.Shift, VirtualKey.NumberPad7, "Shift+Win+Num 7")]
        public void Format_NamesTheKeysAsTheMenusShowThem(VirtualKeyModifiers modifiers, VirtualKey key, string expected)
            => Assert.AreEqual(expected, KeyboardShortcuts.Format(modifiers, key));

        [TestMethod]
        public void CommandName_DropsTheEllipsis()
        {
            Assert.AreEqual("Save as", KeyboardShortcuts.CommandName("Save as..."));
            Assert.AreEqual("Export", KeyboardShortcuts.CommandName("Export…"));
            Assert.AreEqual("Undo", KeyboardShortcuts.CommandName("Undo"));
        }

        [TestMethod]
        public void Groups_ListEachMenusShortcutsInOrder_ThenTheView()
        {
            (string, string, string)[] items =
            {
                ("File", "New", "Ctrl+N"),
                ("File", "Open recent", null),
                ("File", "Save as...", "Ctrl+Shift+S"),
                ("View > Look at", "North pole", null),
                ("World", "Generate", "F5"),
                ("Help", "About Platosphere", ""),
            };

            IReadOnlyList<ShortcutGroup> groups = KeyboardShortcuts.Groups(items);

            CollectionAssert.AreEqual(new[] { "File", "World", "The view and tabs" }, groups.Select(g => g.Name).ToArray(), "menus with no shortcuts are left out");
            CollectionAssert.AreEqual(new[] { new Shortcut("New", "Ctrl+N"), new Shortcut("Save as", "Ctrl+Shift+S") }, groups[0].Shortcuts.ToArray());
            CollectionAssert.AreEqual(KeyboardShortcuts.Others.ToArray(), groups[^1].Shortcuts.ToArray());
            CollectionAssert.Contains(KeyboardShortcuts.Others.Select(s => s.Command).ToArray(), "Turn the world");
        }
    }
}
