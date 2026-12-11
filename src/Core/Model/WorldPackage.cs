using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Platosphere.Core.Model
{
    /// <summary>
    /// A packaged world (.pwd): a zip holding the setup and copies of its map images, so it can be moved or shared
    /// as a single file. Layout:
    /// <code>
    /// world.xwd                the setup, as WorldSetup writes it, with map paths relative to the package root
    /// maps/topography.png      each map that's set, byte for byte, keeping its original extension
    /// maps/bathymetry.jpg
    /// maps/vegetation.tif
    /// maps/vegetation-A1.png   each tile of a split map that's set, likewise
    /// </code>
    /// The generated mesh isn't included: it's rebuilt from the maps, and Export covers saving it.
    /// </summary>
    public static class WorldPackage
    {
        /// <summary>A packaged world's file extension: a Packaged World.</summary>
        public const string FileExtension = ".pwd";

        /// <summary>
        /// The extension packages were saved with before <see cref="FileExtension"/>. They hold their setup as
        /// world.xtw, which <see cref="Load(Stream, string)"/> also reads.
        /// </summary>
        public const string OldFileExtension = ".ptw";

        private const string SetupEntry = "world" + WorldSetup.FileExtension;
        private const string OldSetupEntry = "world" + WorldSetup.OldFileExtension;
        private const string MapsFolder = "maps/";

        /// <summary>
        /// The most a package may hold once extracted: its setup and maps together, 1 GiB. Opening a package writes
        /// its maps to disk, so a crafted package that expands to far more than its own size (a "zip bomb") could
        /// otherwise fill the disk. Save applies the same limit, so the app never writes a package it won't open.
        /// </summary>
        public const long MaxExtractedSize = 1L << 30;

        /// <summary>For messages: a GB as Windows Explorer counts it (2^30 bytes), so the limit reads "1 GB".</summary>
        private const double BytesPerGB = 1L << 30;

        /// <summary>
        /// Writes a package of <paramref name="setup"/>, copying in each map from its full path. The setup itself
        /// isn't changed.
        /// </summary>
        /// <exception cref="IOException">A map file can't be read.</exception>
        /// <exception cref="InvalidOperationException">The setup and maps total more than <see cref="MaxExtractedSize"/>.</exception>
        public static void Save(Stream output, WorldSetup setup) => Save(output, setup, MaxExtractedSize);

        /// <summary><see cref="Save(Stream, WorldSetup)"/> with a different size limit, so tests needn't write gigabytes.</summary>
        internal static void Save(Stream output, WorldSetup setup, long maxExtractedSize)
        {
            ArgumentNullException.ThrowIfNull(setup);

            // Point the stored setup at the copies inside the package.
            WorldSetup packaged = setup.Clone();
            packaged.TopographyPath = EntryName("topography", setup.TopographyPath);
            packaged.BathymetryPath = EntryName("bathymetry", setup.BathymetryPath);
            packaged.VegetationPath = EntryName("vegetation", setup.VegetationPath);
            for (int i = 0; i < MapTiles.Names.Count; i++)
            {
                packaged.TopographyTiles[i] = EntryName("topography-" + MapTiles.Names[i], setup.TopographyTiles[i]);
                packaged.BathymetryTiles[i] = EntryName("bathymetry-" + MapTiles.Names[i], setup.BathymetryTiles[i]);
                packaged.VegetationTiles[i] = EntryName("vegetation-" + MapTiles.Names[i], setup.VegetationTiles[i]);
            }
            using MemoryStream setupData = new MemoryStream();
            packaged.Save(setupData, baseDirectory: null);

            // Checked before writing anything, counting exactly what Load will: the setup and every map.
            long size = setupData.Length;
            foreach (string path in new[] { setup.TopographyPath, setup.BathymetryPath, setup.VegetationPath }
                .Concat(setup.TopographyTiles).Concat(setup.BathymetryTiles).Concat(setup.VegetationTiles))
                if (!string.IsNullOrEmpty(path))
                    size += new FileInfo(path).Length;
            if (size > maxExtractedSize)
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The maps total {size / BytesPerGB:0.##} GB, but a packaged world can hold at most {maxExtractedSize / BytesPerGB:0.##} GB. Save as an .xwd instead, which refers to the maps where they are."));

            using ZipArchive archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);

            // The setup goes first, so a reader finds it without scanning past large images.
            using (Stream entry = archive.CreateEntry(SetupEntry, CompressionLevel.Optimal).Open())
                setupData.WriteTo(entry);

            AddMap(archive, packaged.TopographyPath, setup.TopographyPath);
            AddMap(archive, packaged.BathymetryPath, setup.BathymetryPath);
            AddMap(archive, packaged.VegetationPath, setup.VegetationPath);
            for (int i = 0; i < MapTiles.Names.Count; i++)
            {
                AddMap(archive, packaged.TopographyTiles[i], setup.TopographyTiles[i]);
                AddMap(archive, packaged.BathymetryTiles[i], setup.BathymetryTiles[i]);
                AddMap(archive, packaged.VegetationTiles[i], setup.VegetationTiles[i]);
            }
        }

        /// <summary>
        /// Reads a package, extracting its maps into <paramref name="extractDirectory"/> (created if needed). The
        /// returned setup's map paths are the full paths of the extracted files.
        /// </summary>
        /// <exception cref="InvalidDataException">
        /// The file isn't a packaged world, it's damaged, or it holds more than <see cref="MaxExtractedSize"/>.
        /// </exception>
        public static WorldSetup Load(Stream input, string extractDirectory) => Load(input, extractDirectory, MaxExtractedSize);

        /// <summary><see cref="Load(Stream, string)"/> with a different size limit, so tests needn't write gigabytes.</summary>
        internal static WorldSetup Load(Stream input, string extractDirectory, long maxExtractedSize)
        {
            ArgumentNullException.ThrowIfNull(extractDirectory);

            // ZipArchive itself throws InvalidDataException for data that isn't a zip.
            using ZipArchive archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);

            // The sizes a zip records for its entries can be forged, so the limit is applied to the bytes actually
            // read, as they're read.
            long remaining = maxExtractedSize;

            ZipArchiveEntry setupEntry = archive.GetEntry(SetupEntry) ?? archive.GetEntry(OldSetupEntry)
                ?? throw new InvalidDataException("The file isn't a packaged world: it has no " + SetupEntry + ".");
            WorldSetup setup;
            using (MemoryStream setupData = new MemoryStream())
            {
                using (Stream entry = setupEntry.Open())
                    CopyWithinLimit(entry, setupData, ref remaining, maxExtractedSize);
                setupData.Position = 0;
                setup = WorldSetup.Load(setupData, baseDirectory: null);
            }

            Directory.CreateDirectory(extractDirectory);
            setup.TopographyPath = ExtractMap(archive, setup.TopographyPath, "topography", extractDirectory, ref remaining, maxExtractedSize);
            setup.BathymetryPath = ExtractMap(archive, setup.BathymetryPath, "bathymetry", extractDirectory, ref remaining, maxExtractedSize);
            setup.VegetationPath = ExtractMap(archive, setup.VegetationPath, "vegetation", extractDirectory, ref remaining, maxExtractedSize);
            for (int i = 0; i < MapTiles.Names.Count; i++)
            {
                string tile = MapTiles.Names[i];
                setup.TopographyTiles[i] = ExtractMap(archive, setup.TopographyTiles[i], "topography-" + tile, extractDirectory, ref remaining, maxExtractedSize);
                setup.BathymetryTiles[i] = ExtractMap(archive, setup.BathymetryTiles[i], "bathymetry-" + tile, extractDirectory, ref remaining, maxExtractedSize);
                setup.VegetationTiles[i] = ExtractMap(archive, setup.VegetationTiles[i], "vegetation-" + tile, extractDirectory, ref remaining, maxExtractedSize);
            }
            return setup;
        }

        /// <summary>Copies a stream, failing as soon as more than <paramref name="remaining"/> bytes have come through.</summary>
        private static void CopyWithinLimit(Stream source, Stream destination, ref long remaining, long limit)
        {
            byte[] buffer = new byte[81920];
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                remaining -= read;
                if (remaining < 0)
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"The package holds more than {limit / BytesPerGB:0.##} GB once extracted, which is more than a packaged world may hold."));
                destination.Write(buffer, 0, read);
            }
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
        private static string ExtractMap(ZipArchive archive, string entryName, string kind, string extractDirectory, ref long remaining, long limit)
        {
            if (entryName == null)
                return null;

            if (!entryName.StartsWith(MapsFolder, StringComparison.Ordinal) || entryName.Contains("..", StringComparison.Ordinal)
                || entryName.IndexOfAny(new[] { '\\', ':' }) >= 0)
                throw new InvalidDataException($"The package's {kind} map \"{entryName}\" isn't in its maps folder.");

            ZipArchiveEntry entry = archive.GetEntry(entryName)
                ?? throw new InvalidDataException($"The package is missing its {kind} map \"{entryName}\".");

            string target = Path.Combine(extractDirectory, kind + SafeExtension(entryName));
            try
            {
                using Stream source = entry.Open();
                using FileStream destination = new FileStream(target, FileMode.Create, FileAccess.Write);
                CopyWithinLimit(source, destination, ref remaining, limit);
            }
            catch
            {
                File.Delete(target); // Don't leave a partial map behind.
                throw;
            }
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
