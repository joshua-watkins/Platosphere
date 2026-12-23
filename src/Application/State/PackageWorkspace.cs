using System;
using System.Collections.Generic;
using System.IO;

namespace Platosphere.State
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
        /// <summary>How many open worlds use each folder: more than one once a world is duplicated.</summary>
        private readonly Dictionary<string, int> users = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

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
            users[folder] = 1;
            return folder;
        }

        /// <summary>
        /// Lets one more world use a folder made by <see cref="CreateFolder"/>, as a duplicate of a packaged world
        /// does: it's deleted once each of them has released it. Returns the folder, or null for a path that isn't one
        /// of this workspace's folders (such as null).
        /// </summary>
        public string Share(string folder)
        {
            if (folder == null || !locks.ContainsKey(Path.GetFullPath(folder)))
                return null;
            users[Path.GetFullPath(folder)]++;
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
        /// Used when a world opened from a package is saved as an .pxw, which needs its maps as real files beside it.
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
        /// closed while the app keeps running; if other worlds still use it (<see cref="Share"/>), it's kept for them.
        /// Does nothing for a path that isn't one of this workspace's folders.
        /// </summary>
        public void Release(string folder)
        {
            if (folder == null)
                return;
            string key = Path.GetFullPath(folder);
            if (users.TryGetValue(key, out int count) && count > 1)
                users[key] = count - 1;
            else if (locks.Remove(key, out FileStream lockFile))
            {
                users.Remove(key);
                Delete(folder, lockFile);
            }
        }

        /// <summary>Releases this process's folders and deletes them (best effort).</summary>
        public void Dispose()
        {
            foreach ((string folder, FileStream lockFile) in locks)
                Delete(folder, lockFile);
            locks.Clear();
            users.Clear();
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
