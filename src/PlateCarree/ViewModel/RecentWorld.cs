using System.IO;

namespace PlateCarree.ViewModel
{
    /// <summary>One world on the start panel's recent list.</summary>
    public sealed class RecentWorld
    {
        public RecentWorld(string path)
        {
            Path = path;
        }

        /// <summary>The world file's full path.</summary>
        public string Path { get; }

        /// <summary>The file name without its extension, as a tab shows it.</summary>
        public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

        /// <summary>The folder it's in, to tell apart worlds with the same name.</summary>
        public string Folder => System.IO.Path.GetDirectoryName(Path);

        /// <summary>"Packaged world" or "World", from the extension.</summary>
        public string Kind => WorldTab.IsPackage(Path) ? "Packaged world" : "World";

        // The list's accessible name for each item.
        public override string ToString() => Name;
    }
}
