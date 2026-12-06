using System;
using System.IO;
using System.IO.Compression;

namespace PlateCarree.Model
{
    /// <summary>
    /// A packaged world (.ptw): a zip holding the setup and copies of its map images, so it can be moved or shared
    /// as a single file. Layout:
    /// <code>
    /// world.xtw                the setup, as WorldSetup writes it, with map paths relative to the package root
    /// maps/topography.png      each map that's set, byte for byte, keeping its original extension
    /// maps/bathymetry.jpg
    /// maps/vegetation.tif
    /// </code>
    /// The generated mesh isn't included: it's rebuilt from the maps, and Export covers saving it.
    /// </summary>
    public static class WorldPackage
    {
        public const string FileExtension = ".ptw";
        private const string SetupEntry = "world" + WorldSetup.FileExtension;
        private const string MapsFolder = "maps/";

        /// <summary>
        /// Writes a package of <paramref name="setup"/>, copying in each map from its full path. The setup itself
        /// isn't changed.
        /// </summary>
        /// <exception cref="IOException">A map file can't be read.</exception>
        public static void Save(Stream output, WorldSetup setup)
        {
            ArgumentNullException.ThrowIfNull(setup);

            using ZipArchive archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);

            // Point the stored setup at the copies inside the package.
            WorldSetup packaged = setup.Clone();
            packaged.TopographyPath = EntryName("topography", setup.TopographyPath);
            packaged.BathymetryPath = EntryName("bathymetry", setup.BathymetryPath);
            packaged.VegetationPath = EntryName("vegetation", setup.VegetationPath);

            // The setup goes first, so a reader finds it without scanning past large images.
            using (Stream entry = archive.CreateEntry(SetupEntry, CompressionLevel.Optimal).Open())
                packaged.Save(entry, baseDirectory: null);

            AddMap(archive, packaged.TopographyPath, setup.TopographyPath);
            AddMap(archive, packaged.BathymetryPath, setup.BathymetryPath);
            AddMap(archive, packaged.VegetationPath, setup.VegetationPath);
        }

        /// <summary>
        /// Reads a package, extracting its maps into <paramref name="extractDirectory"/> (created if needed). The
        /// returned setup's map paths are the full paths of the extracted files.
        /// </summary>
        /// <exception cref="InvalidDataException">The file isn't a packaged world, or it's damaged.</exception>
        public static WorldSetup Load(Stream input, string extractDirectory)
        {
            ArgumentNullException.ThrowIfNull(extractDirectory);

            // ZipArchive itself throws InvalidDataException for data that isn't a zip.
            using ZipArchive archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);

            ZipArchiveEntry setupEntry = archive.GetEntry(SetupEntry)
                ?? throw new InvalidDataException("The file isn't a packaged world: it has no " + SetupEntry + ".");
            WorldSetup setup;
            using (Stream entry = setupEntry.Open())
                setup = WorldSetup.Load(entry, baseDirectory: null);

            Directory.CreateDirectory(extractDirectory);
            setup.TopographyPath = ExtractMap(archive, setup.TopographyPath, "topography", extractDirectory);
            setup.BathymetryPath = ExtractMap(archive, setup.BathymetryPath, "bathymetry", extractDirectory);
            setup.VegetationPath = ExtractMap(archive, setup.VegetationPath, "vegetation", extractDirectory);
            return setup;
        }

        /// <summary>The entry a map is stored under: maps/kind plus the source file's extension.</summary>
        private static string EntryName(string kind, string sourcePath)
            => string.IsNullOrEmpty(sourcePath) ? null : MapsFolder + kind + SafeExtension(sourcePath);

        private static void AddMap(ZipArchive archive, string entryName, string sourcePath)
        {
            if (entryName == null)
                return;

            // PNG, JPEG and most TIFFs are already compressed; deflating them again costs time and saves nothing.
            using FileStream source = File.OpenRead(sourcePath);
            using Stream entry = archive.CreateEntry(entryName, CompressionLevel.NoCompression).Open();
            source.CopyTo(entry);
        }

        /// <summary>
        /// Extracts the map the setup names. The name comes from the file, so it isn't trusted: it must be in the
        /// maps folder, and the file is written under a fixed name (the map's kind) so nothing can be written outside
        /// <paramref name="extractDirectory"/>.
        /// </summary>
        private static string ExtractMap(ZipArchive archive, string entryName, string kind, string extractDirectory)
        {
            if (entryName == null)
                return null;

            if (!entryName.StartsWith(MapsFolder, StringComparison.Ordinal) || entryName.Contains("..", StringComparison.Ordinal)
                || entryName.IndexOfAny(new[] { '\\', ':' }) >= 0)
                throw new InvalidDataException($"The package's {kind} map \"{entryName}\" isn't in its maps folder.");

            ZipArchiveEntry entry = archive.GetEntry(entryName)
                ?? throw new InvalidDataException($"The package is missing its {kind} map \"{entryName}\".");

            string target = Path.Combine(extractDirectory, kind + SafeExtension(entryName));
            entry.ExtractToFile(target, overwrite: true);
            return target;
        }

        /// <summary>The file's extension, lower-cased, if it's a plain one (letters and digits); otherwise none.</summary>
        private static string SafeExtension(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            for (int i = 1; i < extension.Length; i++)
                if (!char.IsAsciiLetterOrDigit(extension[i]))
                    return "";
            return extension;
        }
    }
}
