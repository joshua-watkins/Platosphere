using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace PlateCarree.ViewModel
{
    public class ProjectionPicker : INotifyPropertyChanged
    {
        public ProjectionPicker()
        {
            PickSingleImage = new AsyncRelayCommand(LoadImage, "Couldn't load the image");
        }

        /// <summary>
        /// True once a map is loaded. Only single maps can be loaded so far; the split-map parts (A1 to D2) aren't
        /// implemented (item 16), so they don't count.
        /// </summary>
        public bool IsComplete => Map != null;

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

        private Model.MapImage map;
        /// <summary>The loaded map, or null. Immutable, so safe to sample from a background thread.</summary>
        public Model.MapImage Map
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

        /// <summary>
        /// Uses a map that's already decoded, without a preview image. <paramref name="filePath"/> is the file it came
        /// from, saved with the setup; it may be null for a map that has no file.
        /// </summary>
        public void UseMap(Model.MapImage decodedMap, string filePath)
        {
            Map = decodedMap ?? throw new ArgumentNullException(nameof(decodedMap));
            Projection = decodedMap.Projection;
            FilePath = filePath;
            Single = null;
        }

        private Model.Projection.Projection projection = Model.Projection.Projections.PlateCarree;
        /// <summary>
        /// The projection the map is drawn in. Changing it rereads a loaded map in the new one, without decoding it
        /// again; a map loaded later is read in it too.
        /// </summary>
        public Model.Projection.Projection Projection
        {
            get => projection;
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                if (value != projection)
                {
                    projection = value;
                    Map = Map?.WithProjection(value);
                    OnPropertyChanged(nameof(Projection));
                    OnPropertyChanged(nameof(ProjectionName));
                }
            }
        }

        /// <summary>The choices of <see cref="ProjectionName"/>, as shown.</summary>
        public List<string> ProjectionNames { get; } = Model.Projection.Projections.All.Select(p => p.DisplayName).ToList();

        /// <summary>
        /// <see cref="Projection"/> by its shown name, for the picker's list (WinUI 3 can't show arbitrary objects
        /// in a ComboBox reliably). An unknown name is ignored.
        /// </summary>
        public string ProjectionName
        {
            get => Projection.DisplayName;
            set
            {
                if (Model.Projection.Projections.All.FirstOrDefault(p => p.DisplayName == value) is Model.Projection.Projection chosen)
                    Projection = chosen;
            }
        }

        private BitmapImage a1 = null;
        public BitmapImage A1
        {
            get => a1;
            set
            {
                if (value != a1)
                {
                    a1 = value;
                    OnPropertyChanged(nameof(A1));
                }
            }
        }
        private BitmapImage a2 = null;
        public BitmapImage A2
        {
            get => a2;
            set
            {
                if (value != a2)
                {
                    a2 = value;
                    OnPropertyChanged(nameof(A2));
                }
            }
        }

        private BitmapImage b1 = null;
        public BitmapImage B1
        {
            get => b1;
            set
            {
                if (value != b1)
                {
                    b1 = value;
                    OnPropertyChanged(nameof(B1));
                }
            }
        }
        private BitmapImage b2 = null;
        public BitmapImage B2
        {
            get => b2;
            set
            {
                if (value != b2)
                {
                    b2 = value;
                    OnPropertyChanged(nameof(B2));
                }
            }
        }

        private BitmapImage c1 = null;
        public BitmapImage C1
        {
            get => c1;
            set
            {
                if (value != c1)
                {
                    c1 = value;
                    OnPropertyChanged(nameof(C1));
                }
            }
        }
        private BitmapImage c2 = null;
        public BitmapImage C2
        {
            get => c2;
            set
            {
                if (value != c2)
                {
                    c2 = value;
                    OnPropertyChanged(nameof(C2));
                }
            }
        }

        private BitmapImage d1 = null;
        public BitmapImage D1
        {
            get => d1;
            set
            {
                if (value != d1)
                {
                    d1 = value;
                    OnPropertyChanged(nameof(D1));
                }
            }
        }
        private BitmapImage d2 = null;
        public BitmapImage D2
        {
            get => d2;
            set
            {
                if (value != d2)
                {
                    d2 = value;
                    OnPropertyChanged(nameof(D2));
                }
            }
        }

        public AsyncRelayCommand PickSingleImage { get; private set; }
        public RelayCommand PickPartImage { get; private set; }

        private async Task LoadImage()
        {
            FileOpenPicker filePicker = new FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(filePicker, App.MainWindowHandle);
            foreach (string extension in ImageFileExtensions())
                filePicker.FileTypeFilter.Add(extension);
            StorageFile file = await filePicker.PickSingleFileAsync();
            if (file != null)
                await LoadFromPathAsync(file.Path);
        }

        /// <summary>
        /// The file extensions of every image format Windows can decode here (".png", ".jpg", ".tif", ".dds" and
        /// so on, plus any codecs the user has installed, such as WebP or HEIF), lower-cased and without repeats.
        /// These are the formats <see cref="LoadFromPathAsync"/> accepts, since it decodes with the same codecs.
        /// </summary>
        public static IReadOnlyList<string> ImageFileExtensions()
        {
            SortedSet<string> extensions = new SortedSet<string>(StringComparer.Ordinal);
            foreach (BitmapCodecInformation codec in BitmapDecoder.GetDecoderInformationEnumerator())
                foreach (string extension in codec.FileExtensions)
                    extensions.Add(extension.ToLowerInvariant());
            return extensions.ToList();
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
            StorageFile storageFile = await StorageFile.GetFileFromPathAsync(path);
            using (IRandomAccessStream file = await storageFile.OpenAsync(FileAccessMode.Read))
            {
                // Force BGRA8 so MapImage's 4-bytes-per-pixel layout holds for greyscale and 16-bit images too.
                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(file);
                PixelDataProvider pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                    new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
                Model.MapImage map = new Model.MapImage((int)decoder.PixelWidth, (int)decoder.PixelHeight, pixels.DetachPixelData(),
                    Projection);

                // The decoder has consumed the stream; rewind it for the preview image.
                file.Seek(0);
                BitmapImage image = new BitmapImage();
                await image.SetSourceAsync(file);
                // Commit only once everything has decoded, so a failure leaves the previous map in place.
                Map = map.WithProjection(Projection); // In case it was changed while the map decoded.
                FilePath = path;
                Single = image;
            }
        }

        /// <summary>Samples one colour channel (0 = B, 1 = G, 2 = R) as 0..1, bilinearly interpolated.</summary>
        public float GetChannel(float longitude, float latitude, int channel) => Map.GetChannel(longitude, latitude, channel);

        /// <summary>Samples brightness (mean of R, G, B) scaled to 0..limit, bilinearly interpolated.</summary>
        public float GetElevation(float longitude, float latitude, float limit) // 8.848 for Earth Mt Everest. -8 for NASA bathymetry data
            => Map.GetBrightness(longitude, latitude) * limit;

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}