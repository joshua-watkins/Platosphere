using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Microsoft.UI.Xaml.Media.Imaging;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Import;

namespace Platosphere.ViewModel
{
    /// <summary>
    /// One of a world's maps: a single image, or (split) the eight tiles A1 to D2 of a map too large for one. Each
    /// is kept, so turning split off and on again doesn't lose either.
    /// </summary>
    public class ProjectionPicker : INotifyPropertyChanged
    {
        /// <param name="isGreyscale">
        /// True for a map read only by brightness (topography, bathymetry): it's stored as grey, in a quarter of the
        /// memory, or half for a 16-bit image, which keeps its full precision.
        /// </param>
        public ProjectionPicker(bool isGreyscale = false)
        {
            IsGreyscale = isGreyscale;
            PickSingleImage = new AsyncRelayCommand(LoadImage, "Couldn't load the image");
            PickTile = new AsyncRelayCommand<string>(LoadTileImage, null, "Couldn't load the tile");
            RemoveMap = new RelayCommand(Remove, () => HasAnything);
            ShowMapInFolder = new RelayCommand(() => ShowFileInFolder(ShownFilePath), () => ShownFilePath != null);
        }

        #region Right-click menu

        /// <summary>A map's own menu: Remove. Takes away the single image, or every tile when split. Undo brings it back.</summary>
        public RelayCommand RemoveMap { get; }

        /// <summary>A map's own menu: Open containing folder, for the single image's file or, split, the first tile's.</summary>
        public RelayCommand ShowMapInFolder { get; }

        /// <summary>Shows a file in File Explorer. Tests replace it.</summary>
        public Action<string> ShowFileInFolder { get; set; } = Shell.ShowInFolder;

        /// <summary>True when there's something to remove: what's shown, the single image or any tile.</summary>
        private bool HasAnything => IsSplit ? tiles.Any(tile => tile != null) : singleMap != null || FilePath != null;

        /// <summary>The file of what's shown: the single image's, or the first loaded tile's when split.</summary>
        private string ShownFilePath => IsSplit ? tilePaths.FirstOrDefault(path => path != null) : FilePath;

        private void Remove()
        {
            if (IsSplit)
            {
                for (int i = 0; i < tiles.Length; i++)
                    (tiles[i], tilePaths[i], tilePreviews[i]) = (null, null, null);
                foreach (string name in MapTiles.Names)
                    OnPropertyChanged(name);
                OnPropertyChanged(nameof(TilePaths));
                OnTilesChanged();
            }
            else
            {
                singleMap = null;
                FilePath = null;
                Single = null;
            }
            UpdateMap();
        }

        /// <summary>What the menu offers changes with what's loaded, and with Split.</summary>
        private void OnMenuChanged()
        {
            RemoveMap?.OnCanExecuteChanged();
            ShowMapInFolder?.OnCanExecuteChanged();
        }

        #endregion

        public bool IsGreyscale { get; }

        /// <summary>True once the map can be used: the single image is loaded, or, split, all eight tiles are.</summary>
        public bool IsComplete => Map != null;

        private Map map;
        /// <summary>The map to generate from, or null until it's complete. Immutable, so safe to sample from a background thread.</summary>
        public Map Map
        {
            get => map;
            private set
            {
                if (value != map)
                {
                    map = value;
                    OnPropertyChanged(nameof(Map));
                    OnPropertyChanged(nameof(IsComplete));
                }
            }
        }

        private void UpdateMap()
        {
            Map = IsSplit ? (tiles.All(tile => tile != null) ? new TiledMap(MapTiles.Columns, MapTiles.Rows, tiles) : null) : singleMap;
            OnMenuChanged();
        }

        #region The single image

        private Map singleMap;

        private BitmapImage single = null;
        /// <summary>The preview of the loaded map, for display only.</summary>
        public BitmapImage Single
        {
            get => single;
            set
            {
                if (value != single)
                {
                    single = value;
                    OnPropertyChanged(nameof(Single));
                    OnPropertyChanged(nameof(HasPreview));
                    OnPropertyChanged(nameof(HasNoPreview));
                }
            }
        }

        /// <summary>True when there's a preview to show, so the picker's button lets it show through.</summary>
        public bool HasPreview => Single != null;
        public bool HasNoPreview => Single == null;

        /// <summary>
        /// Uses a map that's already decoded, without a preview image. <paramref name="filePath"/> is the file it came
        /// from, saved with the setup; it may be null for a map that has no file.
        /// </summary>
        public void UseMap(MapImage decodedMap, string filePath)
        {
            ArgumentNullException.ThrowIfNull(decodedMap);
            Projection = decodedMap.Projection;
            singleMap = decodedMap;
            FilePath = filePath;
            Single = null;
            UpdateMap();
        }

        private Core.Model.Projection.Projection projection = Core.Model.Projection.Projections.PlateCarree;
        /// <summary>
        /// The projection the single image is drawn in. Changing it rereads a loaded map in the new one, without
        /// decoding it again; a map loaded later is read in it too. Tiles are always plate carrée.
        /// </summary>
        public Core.Model.Projection.Projection Projection
        {
            get => projection;
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                if (value != projection)
                {
                    projection = value;
                    singleMap = singleMap?.WithProjection(value);
                    UpdateMap();
                    OnPropertyChanged(nameof(Projection));
                    OnPropertyChanged(nameof(ProjectionName));
                }
            }
        }

        /// <summary>The choices of <see cref="ProjectionName"/>, as shown.</summary>
        public List<string> ProjectionNames { get; } = Core.Model.Projection.Projections.All.Select(p => p.DisplayName).ToList();

        /// <summary>
        /// <see cref="Projection"/> by its shown name, for the picker's list (WinUI 3 can't show arbitrary objects
        /// in a ComboBox reliably). An unknown name is ignored.
        /// </summary>
        public string ProjectionName
        {
            get => Projection.DisplayName;
            set
            {
                if (Core.Model.Projection.Projections.All.FirstOrDefault(p => p.DisplayName == value) is Core.Model.Projection.Projection chosen)
                    Projection = chosen;
            }
        }

        public AsyncRelayCommand PickSingleImage { get; private set; }

        private async Task LoadImage()
        {
            if (await PickImageFileAsync() is string path)
                await LoadFromPathAsync(path);
        }

        private string filePath;
        /// <summary>The full path of the loaded image, or null. It's what a saved world records.</summary>
        public string FilePath
        {
            get => filePath;
            private set
            {
                if (value != filePath)
                {
                    filePath = value;
                    OnPropertyChanged(nameof(FilePath));
                }
            }
        }

        /// <summary>Records that the loaded image's file is now at <paramref name="path"/> (a copy of the same file).</summary>
        public void Relocate(string path) => FilePath = path;

        /// <summary>Loads a map image from a file. Throws if it can't be read or decoded.</summary>
        public async Task LoadFromPathAsync(string path)
        {
            MapImage decoded = await DecodeAsync(path, IsGreyscale, Projection);
            BitmapImage preview = await PreviewAsync(path, SinglePreviewWidth);
            // Commit only once everything has decoded, so a failure leaves the previous map in place.
            singleMap = decoded.WithProjection(Projection); // In case it was changed while the map decoded.
            FilePath = path;
            Single = preview;
            UpdateMap();
        }

        #endregion

        #region Split into tiles

        private bool isSplit;
        /// <summary>True to use the eight tiles rather than the single image.</summary>
        public bool IsSplit
        {
            get => isSplit;
            set
            {
                if (value != isSplit)
                {
                    isSplit = value;
                    OnPropertyChanged(nameof(IsSplit));
                    OnPropertyChanged(nameof(IsSingle));
                    OnTilesChanged();
                    UpdateMap();
                }
            }
        }
        public bool IsSingle => !IsSplit;

        // By tile, in MapTiles.Names' order.
        private readonly MapImage[] tiles = new MapImage[MapTiles.Names.Count];
        private readonly string[] tilePaths = new string[MapTiles.Names.Count];
        private readonly BitmapImage[] tilePreviews = new BitmapImage[MapTiles.Names.Count];

        /// <summary>Each tile's file, in <see cref="MapTiles.Names"/>' order; null for a tile not loaded.</summary>
        public IReadOnlyList<string> TilePaths => tilePaths.ToArray();

        public BitmapImage A1 => tilePreviews[0];
        public BitmapImage B1 => tilePreviews[1];
        public BitmapImage C1 => tilePreviews[2];
        public BitmapImage D1 => tilePreviews[3];
        public BitmapImage A2 => tilePreviews[4];
        public BitmapImage B2 => tilePreviews[5];
        public BitmapImage C2 => tilePreviews[6];
        public BitmapImage D2 => tilePreviews[7];

        /// <summary>The tiles not loaded yet, when split, such as "Missing tiles: B2, C1"; otherwise null.</summary>
        public string MissingTilesMessage
        {
            get
            {
                if (!IsSplit)
                    return null;
                string[] missing = MapTiles.Names.Where((name, i) => tiles[i] == null).ToArray();
                return missing.Length == 0 ? null
                    : missing.Length == tiles.Length ? "Pick any tile; the others are found by name."
                    : "Missing tiles: " + string.Join(", ", missing);
            }
        }
        public bool HasMissingTilesMessage => MissingTilesMessage != null;

        /// <summary>Picks a file for one tile (its name is the parameter), then fills any empty tile from its siblings.</summary>
        public AsyncRelayCommand<string> PickTile { get; private set; }

        private async Task LoadTileImage(string tile)
        {
            if (await PickImageFileAsync() is string path)
                await LoadTileFromPathAsync(tile, path, findSiblings: true);
        }

        /// <summary>
        /// Loads <paramref name="tile"/> from <paramref name="path"/>, replacing what was there. With
        /// <paramref name="findSiblings"/>, each tile still empty is then loaded from the file that has its name in
        /// place of this one's (see <see cref="MapTiles.SiblingPath"/>), if there is one. Tiles already loaded are
        /// left alone, so a tile chosen by hand stays. Throws if <paramref name="path"/> can't be loaded, or isn't the
        /// size of the other tiles; a sibling that can't be loaded is skipped, and reported once the rest are in.
        /// </summary>
        public async Task LoadTileFromPathAsync(string tile, string path, bool findSiblings = false)
        {
            int index = TileIndex(tile);
            MapImage decoded = await DecodeAsync(path, IsGreyscale, Core.Model.Projection.Projections.PlateCarree);
            CheckTileSize(index, decoded);
            BitmapImage preview = await PreviewAsync(path, TilePreviewWidth);
            SetTile(index, decoded, path, preview);
            if (!findSiblings)
                return;

            List<string> problems = new List<string>();
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] != null || MapTiles.SiblingPath(path, MapTiles.Names[i]) is not string sibling || !File.Exists(sibling))
                    continue;
                try
                {
                    await LoadTileFromPathAsync(MapTiles.Names[i], sibling);
                }
                catch (Exception e)
                {
                    problems.Add($"{MapTiles.Names[i]} ({Path.GetFileName(sibling)}): {e.Message}");
                }
            }
            if (problems.Count > 0)
                throw new InvalidDataException("Some of the other tiles couldn't be loaded.\n" + string.Join("\n", problems));
        }

        /// <summary>Uses an already decoded tile, without a preview image; for tests, like <see cref="UseMap"/>.</summary>
        public void UseTile(string tile, MapImage decoded, string path)
        {
            ArgumentNullException.ThrowIfNull(decoded);
            int index = TileIndex(tile);
            CheckTileSize(index, decoded);
            SetTile(index, decoded.WithProjection(Core.Model.Projection.Projections.PlateCarree), path, null);
        }

        /// <summary>Records that a tile's file is now at <paramref name="path"/> (a copy of the same file).</summary>
        public void RelocateTile(string tile, string path)
        {
            tilePaths[TileIndex(tile)] = path;
            OnPropertyChanged(nameof(TilePaths));
        }

        private void SetTile(int index, MapImage decoded, string path, BitmapImage preview)
        {
            tiles[index] = decoded;
            tilePaths[index] = path;
            tilePreviews[index] = preview;
            OnPropertyChanged(MapTiles.Names[index]);
            OnPropertyChanged(nameof(TilePaths));
            OnTilesChanged();
            UpdateMap();
        }

        private void OnTilesChanged()
        {
            OnPropertyChanged(nameof(MissingTilesMessage));
            OnPropertyChanged(nameof(HasMissingTilesMessage));
        }

        private static int TileIndex(string tile)
        {
            int index = MapTiles.Names.ToList().FindIndex(name => string.Equals(name, tile, StringComparison.OrdinalIgnoreCase));
            return index >= 0 ? index : throw new ArgumentException($"\"{tile}\" isn't a tile.", nameof(tile));
        }

        /// <summary>Every tile must be the same size, so the eight line up into one map.</summary>
        private void CheckTileSize(int index, MapImage tile)
        {
            for (int i = 0; i < tiles.Length; i++)
                if (i != index && tiles[i] is MapImage other && (other.Width != tile.Width || other.Height != tile.Height))
                    throw new InvalidDataException(string.Create(CultureInfo.CurrentCulture,
                        $"Tile {MapTiles.Names[index]} is {tile.Width:N0} × {tile.Height:N0} pixels, but {MapTiles.Names[i]} is {other.Width:N0} × {other.Height:N0}. The tiles must all be the same size."));
        }

        #endregion

        #region Undo

        /// <summary>
        /// Everything the picker holds, for undo: the decoded maps and previews are kept by reference (they're never
        /// changed), so going back to a state needs no decoding.
        /// </summary>
        public sealed record State(Map SingleMap, BitmapImage Single, string FilePath, Core.Model.Projection.Projection Projection,
            bool IsSplit, MapImage[] Tiles, string[] TilePaths, BitmapImage[] TilePreviews);

        public State Capture() => new State(singleMap, Single, FilePath, Projection, IsSplit,
            (MapImage[])tiles.Clone(), (string[])tilePaths.Clone(), (BitmapImage[])tilePreviews.Clone());

        /// <summary>Puts the picker back as it was when <paramref name="state"/> was captured.</summary>
        public void Restore(State state)
        {
            ArgumentNullException.ThrowIfNull(state);
            Projection = state.Projection;
            singleMap = state.SingleMap;
            FilePath = state.FilePath;
            Single = state.Single;
            state.Tiles.CopyTo(tiles, 0);
            state.TilePaths.CopyTo(tilePaths, 0);
            state.TilePreviews.CopyTo(tilePreviews, 0);
            foreach (string name in MapTiles.Names)
                OnPropertyChanged(name);
            OnPropertyChanged(nameof(TilePaths));
            if (IsSplit == state.IsSplit)
                OnTilesChanged();
            IsSplit = state.IsSplit;
            UpdateMap();
        }

        #endregion

        #region Decoding

        /// <summary>Previews are decoded small: a 21,600-pixel tile shown at full size would take 1.9 GB.</summary>
        private const int SinglePreviewWidth = 512, TilePreviewWidth = 160;

        private static async Task<string> PickImageFileAsync()
        {
            FileOpenPicker filePicker = new FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(filePicker, App.MainWindowHandle);
            foreach (string extension in ImageFileExtensions())
                filePicker.FileTypeFilter.Add(extension);
            StorageFile file = await filePicker.PickSingleFileAsync();
            return file?.Path;
        }

        /// <summary>
        /// The file extensions of every image format Windows can decode here (".png", ".jpg", ".tif", ".dds" and
        /// so on, plus any codecs the user has installed, such as WebP or HEIF), lower-cased and without repeats.
        /// These are the formats <see cref="DecodeAsync"/> accepts, since it decodes with the same codecs.
        /// </summary>
        public static IReadOnlyList<string> ImageFileExtensions()
        {
            SortedSet<string> extensions = new SortedSet<string>(StringComparer.Ordinal);
            foreach (BitmapCodecInformation codec in BitmapDecoder.GetDecoderInformationEnumerator())
                foreach (string extension in codec.FileExtensions)
                    extensions.Add(extension.ToLowerInvariant());
            return extensions.ToList();
        }

        /// <summary>
        /// Decodes a map image. A greyscale map is stored as 16-bit grey if the image has 16 bits a channel, and as
        /// 8-bit grey otherwise; anything else as BGRA. Colour profiles and orientation tags are ignored: a map's
        /// values are data. Throws if the file can't be read or decoded.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A PNG is read by Core's own reader (<see cref="PngReader"/>), as a program using Core would read it, so a
        /// world from the same maps is the same either way. It's also exact: Windows' decoder rounds about a quarter
        /// of 16-bit grey values by one level, and takes twice as long over them. Interlaced PNGs included.
        /// </para>
        /// <para>
        /// Windows' decoder can't give grey pixels, so a greyscale map in any other format is decoded as colour and
        /// averaged to grey, a strip at a time: a 21,600-pixel 16-bit tile would take 3.7 GB decoded whole, more than
        /// an array can hold. Decoding in strips takes no longer than all at once.
        /// </para>
        /// </remarks>
        public static async Task<MapImage> DecodeAsync(string path, bool greyscale, Core.Model.Projection.Projection projection)
        {
            if (await Task.Run(() => PngReader.IsPng(path)))
                return await Task.Run(() => PngReader.Read(path, greyscale, projection));
            StorageFile storageFile = await StorageFile.GetFileFromPathAsync(path);
            using IRandomAccessStream file = await storageFile.OpenAsync(FileAccessMode.Read);
            BitmapDecoder decoder = await BitmapDecoder.CreateAsync(file);
            int width = (int)decoder.PixelWidth, height = (int)decoder.PixelHeight;
            if (!greyscale)
                return new MapImage(width, height, await PixelsAsync(decoder, BitmapPixelFormat.Bgra8, new BitmapTransform()), MapPixelFormat.Bgra8, projection);

            bool is16Bit = decoder.BitmapPixelFormat is BitmapPixelFormat.Gray16 or BitmapPixelFormat.Rgba16;
            (BitmapPixelFormat stripFormat, MapPixelFormat format, int bytesIn, int bytesOut) = is16Bit
                ? (BitmapPixelFormat.Rgba16, MapPixelFormat.Gray16, 8, 2) : (BitmapPixelFormat.Bgra8, MapPixelFormat.Gray8, 4, 1);
            byte[] grey = new byte[(long)width * height * bytesOut];
            int stripRows = (int)Math.Clamp(StripBytes / ((long)width * bytesIn), 1, height);
            for (int top = 0; top < height; top += stripRows)
            {
                int rows = Math.Min(stripRows, height - top);
                BitmapTransform strip = new BitmapTransform { Bounds = new BitmapBounds { X = 0, Y = (uint)top, Width = (uint)width, Height = (uint)rows } };
                byte[] colour = await PixelsAsync(decoder, stripFormat, strip);
                long offset = (long)top * width * bytesOut;
                await Task.Run(() => ToGrey(colour, grey, checked((int)offset), rows * width * bytesOut, is16Bit));
            }
            return new MapImage(width, height, grey, format, projection);
        }

        /// <summary>How much of a greyscale map is decoded at a time, as colour.</summary>
        private const long StripBytes = 64L << 20;

        private static async Task<byte[]> PixelsAsync(BitmapDecoder decoder, BitmapPixelFormat format, BitmapTransform transform)
        {
            PixelDataProvider pixels = await decoder.GetPixelDataAsync(format, BitmapAlphaMode.Ignore, transform,
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            return pixels.DetachPixelData();
        }

        /// <summary>
        /// Averages red, green and blue (BGRA8, or RGBA16 little-endian) to grey, as <see cref="Map.GetBrightness"/>
        /// does; a grey image's channels are equal, so its own grey comes back exactly.
        /// </summary>
        private static void ToGrey(byte[] colour, byte[] greyMap, int offset, int length, bool is16Bit)
        {
            Span<byte> grey = greyMap.AsSpan(offset, length);
            if (is16Bit)
            {
                ReadOnlySpan<ushort> source = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(colour);
                Span<ushort> target = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(grey);
                for (int i = 0; i < target.Length; i++)
                    target[i] = (ushort)((source[4 * i] + source[4 * i + 1] + source[4 * i + 2] + 1) / 3);
            }
            else
            {
                for (int i = 0; i < grey.Length; i++)
                    grey[i] = (byte)((colour[4 * i] + colour[4 * i + 1] + colour[4 * i + 2] + 1) / 3);
            }
        }
        /// <summary>A small preview of an image, for the picker to show.</summary>
        private static async Task<BitmapImage> PreviewAsync(string path, int width)
        {
            StorageFile storageFile = await StorageFile.GetFileFromPathAsync(path);
            using IRandomAccessStream file = await storageFile.OpenAsync(FileAccessMode.Read);
            BitmapImage image = new BitmapImage() { DecodePixelWidth = width, DecodePixelType = DecodePixelType.Logical };
            await image.SetSourceAsync(file);
            return image;
        }

        #endregion

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
