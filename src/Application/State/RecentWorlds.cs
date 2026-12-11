using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Platosphere.State
{
    /// <summary>
    /// The worlds opened or saved most recently, newest first, kept in a text file (one full path per line) so the
    /// list survives between runs. Every change reads the file again first, so copies of the app running at the same
    /// time add to one list rather than overwriting each other's.
    /// </summary>
    public sealed class RecentWorlds
    {
        /// <summary>How many worlds the list keeps.</summary>
        public const int MaxCount = 10;

        private readonly string file;
        private List<string> paths = new List<string>();

        /// <param name="file">Where the list is kept. It needn't exist yet; its folder is created when it's saved.</param>
        /// <param name="defaults">
        /// What the list starts with when there's no file yet, the first time the app runs: the worlds it comes with,
        /// in order. The worlds opened and saved later push them off the end, and once removed they stay removed.
        /// </param>
        public RecentWorlds(string file, IEnumerable<string> defaults = null)
        {
            this.file = Path.GetFullPath(file ?? throw new ArgumentNullException(nameof(file)));
            Reload();
            if (defaults != null && !File.Exists(this.file))
            {
                foreach (string path in defaults.Select(Path.GetFullPath))
                    if (paths.Count < MaxCount && !paths.Any(p => SamePath(p, path)))
                        paths.Add(path);
                if (paths.Count > 0)
                    SaveAndNotify();
            }
        }

        /// <summary>Full paths, newest first.</summary>
        public IReadOnlyList<string> Paths => paths;

        /// <summary>Raised after the list changes.</summary>
        public event EventHandler Changed;

        /// <summary>Puts a world at the top of the list, moving it there if it was already on it.</summary>
        public void Add(string path)
        {
            string fullPath = Path.GetFullPath(path);
            Reload();
            paths.RemoveAll(p => SamePath(p, fullPath));
            paths.Insert(0, fullPath);
            if (paths.Count > MaxCount)
                paths.RemoveRange(MaxCount, paths.Count - MaxCount);
            SaveAndNotify();
        }

        /// <summary>Takes a world off the list, such as one that's been moved or deleted.</summary>
        public void Remove(string path)
        {
            string fullPath = Path.GetFullPath(path);
            Reload();
            if (paths.RemoveAll(p => SamePath(p, fullPath)) > 0)
                SaveAndNotify();
        }

        /// <summary>Empties the list: File > Open recent > Clear recent list.</summary>
        public void Clear()
        {
            paths.Clear();
            SaveAndNotify();
        }

        // Windows paths aren't case-sensitive.
        private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Reads the list. A missing, unreadable or damaged file gives an empty or shorter list: it's a convenience,
        /// never a reason to stop the app.
        /// </summary>
        private void Reload()
        {
            List<string> read = new List<string>();
            try
            {
                if (File.Exists(file))
                    foreach (string line in File.ReadAllLines(file))
                    {
                        string path = line.Trim();
                        if (path.Length > 0 && Path.IsPathFullyQualified(path) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0
                            && !read.Any(p => SamePath(p, path)))
                            read.Add(path);
                    }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
            paths = read.Take(MaxCount).ToList();
        }

        /// <summary>Writes the list (through a temporary file, so it's never left half-written), then raises <see cref="Changed"/>.</summary>
        private void SaveAndNotify()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string temporary = file + ".tmp";
                File.WriteAllLines(temporary, paths);
                File.Move(temporary, file, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The list still works for this run.
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
