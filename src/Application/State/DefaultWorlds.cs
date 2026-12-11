using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Platosphere.State
{
    /// <summary>
    /// The worlds the app comes with, which the installer puts in the Worlds folder beside it (from pub\Worlds). They
    /// start the recent list, and they can be opened, changed and saved elsewhere, but never saved over.
    /// </summary>
    public sealed class DefaultWorlds
    {
        /// <summary>The worlds, in the order the recent list first shows them.</summary>
        public static readonly IReadOnlyList<string> FileNames = new[] { "Earth.ppw", "Beauty.pxw", "Northern.pxw", "Balanced.pxw", "Southern.pxw" };

        /// <param name="folder">The folder they're in. It needn't exist: a build that isn't installed has none.</param>
        public DefaultWorlds(string folder)
        {
            Folder = Path.GetFullPath(folder ?? throw new ArgumentNullException(nameof(folder)));
        }

        /// <summary>The folder the default worlds are in.</summary>
        public string Folder { get; }

        /// <summary>The full paths of the default worlds that are there, in <see cref="FileNames"/>' order.</summary>
        public IReadOnlyList<string> Paths
            => FileNames.Select(name => Path.Combine(Folder, name)).Where(File.Exists).ToList();

        /// <summary>
        /// True if <paramref name="path"/> is in the default worlds' folder, so saving there would replace one (or add
        /// to the app's own files).
        /// </summary>
        public bool Contains(string path)
            => path != null && string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Folder, StringComparison.OrdinalIgnoreCase);
    }
}
