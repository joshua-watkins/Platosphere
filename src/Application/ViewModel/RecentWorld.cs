using System.IO;

namespace Platosphere.ViewModel
{
    /// <summary>One world on the start panel's recent list: a card with its picture and name.</summary>
    public sealed class RecentWorld
    {
        public RecentWorld(string path, string previewPath = null)
        {
            Path = path;
            PreviewPath = previewPath;
        }

        /// <summary>The world file's full path.</summary>
        public string Path { get; }

        /// <summary>The file name without its extension, as a tab shows it.</summary>
        public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

        /// <summary>The file name with its extension, shown in place of a picture when there's none.</summary>
        public string FileName => System.IO.Path.GetFileName(Path);

        /// <summary>The folder it's in, to tell apart worlds with the same name.</summary>
        public string Folder => System.IO.Path.GetDirectoryName(Path);

        /// <summary>"Packaged world" or "World", from the extension.</summary>
        public string Kind => WorldTab.IsPackage(Path) ? "Packaged world" : "World";

        /// <summary>The picture of the world as last seen (see <see cref="State.WorldPreviews"/>), or null if there's none.</summary>
        public string PreviewPath { get; }

        public bool HasPreview => PreviewPath != null;
        public bool HasNoPreview => PreviewPath == null;

        // The list's accessible name for each item.
        public override string ToString() => Name;
    }
}
