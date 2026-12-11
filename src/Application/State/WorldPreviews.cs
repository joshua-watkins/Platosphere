using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Platosphere.Core.Model.Export;

namespace Platosphere.State
{
    /// <summary>
    /// Pictures of worlds as last seen, for the start panel's recent list: one PNG per world file, in a cache folder
    /// (%LOCALAPPDATA%\Platosphere\Previews). Each is named from its world's full path, so the world files stay as
    /// they are; a world that's moved loses its picture until it's next seen. A missing or unreadable picture is
    /// never an error: the list shows the world's file name instead.
    /// </summary>
    public sealed class WorldPreviews
    {
        /// <summary>The pictures' width and height in pixels: sharp on a card at up to 250% scaling.</summary>
        public const int Size = 384;

        /// <param name="folder">The cache folder. It needn't exist yet; it's created when a picture is saved.</param>
        public WorldPreviews(string folder)
        {
            Folder = Path.GetFullPath(folder ?? throw new ArgumentNullException(nameof(folder)));
        }

        /// <summary>The cache folder.</summary>
        public string Folder { get; }

        /// <summary>
        /// Where <paramref name="worldPath"/>'s picture is kept: named by a hash of its full path, whatever its case,
        /// as Windows paths aren't case-sensitive.
        /// </summary>
        public string PathFor(string worldPath)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(worldPath).ToUpperInvariant()));
            return Path.Combine(Folder, Convert.ToHexString(hash, 0, 16).ToLowerInvariant() + ".png");
        }

        /// <summary>The world's picture, or null if there's none.</summary>
        public string Find(string worldPath)
        {
            try
            {
                string path = PathFor(worldPath);
                return File.Exists(path) ? path : null;
            }
            catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
            {
                return null;
            }
        }

        /// <summary>
        /// Keeps a picture of the world: 32-bit BGRA pixels, top row first, as the renderer gives them. Written
        /// through a temporary file, so a picture is never left half-written. Failing to write it isn't an error.
        /// </summary>
        public void Save(string worldPath, byte[] bgra, int width, int height)
        {
            try
            {
                string path = PathFor(worldPath), temporary = path + ".tmp";
                Directory.CreateDirectory(Folder);
                using (FileStream stream = File.Create(temporary))
                    PngWriter.WriteRgbaFromBgra(stream, bgra, width, height);
                File.Move(temporary, path, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        /// <summary>
        /// Gives each default world the picture that comes with it (Worlds\Previews\&lt;name&gt;.png beside the app),
        /// unless it has one already, such as one taken since. The installer can't write to every user's own folder,
        /// so the pictures are copied here when the app runs.
        /// </summary>
        public void AddDefaults(DefaultWorlds defaults)
        {
            foreach (string world in defaults.Paths)
            {
                string shipped = Path.Combine(defaults.Folder, "Previews", Path.GetFileNameWithoutExtension(world) + ".png");
                try
                {
                    string path = PathFor(world);
                    if (File.Exists(shipped) && !File.Exists(path))
                    {
                        Directory.CreateDirectory(Folder);
                        File.Copy(shipped, path);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }

        /// <summary>
        /// Deletes the pictures of worlds no longer wanted: every one but those of <paramref name="keep"/> (the recent
        /// list and the default worlds), so the cache doesn't grow without end.
        /// </summary>
        public void RemoveAllBut(IEnumerable<string> keep)
        {
            if (!Directory.Exists(Folder))
                return;
            HashSet<string> wanted = new HashSet<string>(keep.Select(PathFor), StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string file in Directory.EnumerateFiles(Folder))
                    if (!wanted.Contains(file))
                        File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
