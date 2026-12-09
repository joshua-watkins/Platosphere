using System;
using System.Collections.Generic;
using System.IO;

namespace PlateCarree.Model
{
    /// <summary>
    /// Folders that packaged worlds' maps are extracted into while they're open, one per package, under a root
    /// folder (the app uses one in %TEMP%). Each folder holds a lock file that this process keeps open, so
    /// <see cref="RemoveUnused"/> never deletes a folder another running copy of the app is using. The operating
    /// system closes the lock when a process exits, even if it crashes, so abandoned folders can always be removed.
    /// </summary>
    public sealed class PackageWorkspace : IDisposable
    {
        private const string LockFileName = ".in-use";
        private readonly Dictionary<string, FileStream> locks = new Dictionary<string, FileStream>(StringComparer.OrdinalIgnoreCase);

        public PackageWorkspace(string root)
        {
            Root = Path.GetFullPath(root);
        }

        public string Root { get; }

        /// <summary>Creates a new, empty folder for one package and returns its full path.</summary>
        public string CreateFolder()
        {
            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            locks.Add(folder, new FileStream(Path.Combine(folder, LockFileName), FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 1, FileOptions.DeleteOnClose));
            return folder;
        }

        /// <summary>True if the path is inside one of the workspace's folders, i.e. it's a copy extracted from a package.</summary>
        public bool Contains(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            string relative = Path.GetRelativePath(Root, Path.GetFullPath(path));
            return relative != "." && !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
        }

        /// <summary>
        /// Copies a file to <paramref name="directory"/> as <paramref name="baseName"/> plus the file's extension,
        /// adding " (2)", " (3)" … if that name is taken, so nothing existing is overwritten. Returns the new path.
        /// Used when a world opened from a package is saved as an .xtw, which needs its maps as real files beside it.
        /// </summary>
        public static string CopyBeside(string sourcePath, string directory, string baseName)
        {
            string extension = Path.GetExtension(sourcePath);
            string target = Path.Combine(directory, baseName + extension);
            for (int n = 2; ; n++)
            {
                try
                {
                    File.Copy(sourcePath, target, overwrite: false);
                    return target;
                }
                catch (IOException) when (File.Exists(target))
                {
                    target = Path.Combine(directory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{baseName} ({n}){extension}"));
                }
            }
        }

        /// <summary>
        /// Deletes folders left behind by copies of the app that have exited, skipping any still in use. Best
        /// effort: anything that can't be deleted is left for next time.
        /// </summary>
        public void RemoveUnused()
        {
            if (!Directory.Exists(Root))
                return;
            foreach (string folder in Directory.EnumerateDirectories(Root))
            {
                if (locks.ContainsKey(folder))
                    continue;
                try
                {
                    // Fails while the owning process holds the lock, which leaves the folder untouched.
                    string lockFile = Path.Combine(folder, LockFileName);
                    if (File.Exists(lockFile))
                        File.Delete(lockFile);
                    Directory.Delete(folder, recursive: true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        /// <summary>
        /// Releases one folder made by <see cref="CreateFolder"/> and deletes it (best effort), for a world that's
        /// closed while the app keeps running. Does nothing for a path that isn't one of this workspace's folders.
        /// </summary>
        public void Release(string folder)
        {
            if (folder != null && locks.Remove(Path.GetFullPath(folder), out FileStream lockFile))
                Delete(folder, lockFile);
        }

        /// <summary>Releases this process's folders and deletes them (best effort).</summary>
        public void Dispose()
        {
            foreach ((string folder, FileStream lockFile) in locks)
                Delete(folder, lockFile);
            locks.Clear();
        }

        private static void Delete(string folder, FileStream lockFile)
        {
            lockFile.Dispose();
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
