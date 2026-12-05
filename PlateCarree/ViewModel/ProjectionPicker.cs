using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace PlateCarree.ViewModel
{
    public class ProjectionPicker : INotifyPropertyChanged
    {
        public ProjectionPicker()
        {
            PickSingleImage = new RelayCommand(async () => await LoadImage());
            //OnPropertyChanged(nameof(IsComplete));
        }

        public bool IsComplete => Single != null || A1 != null && A2 != null && B1 != null && B2 != null && C1 != null && C2 != null && D1 != null && D2 != null;

        private BitmapImage single = null;
        public BitmapImage Single
        {
            get => single;
            set
            {
                if (value != single)
                {
                    single = value;
                    OnPropertyChanged(nameof(Single));
                }
            }
        }
        // [x, y, channel] with channels in BGR order, matching the Bgra8 decode.
        private byte[,,] SingleCache { get; set; }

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

        public RelayCommand PickSingleImage { get; private set; }
        public RelayCommand PickPartImage { get; private set; }

        private async Task<IRandomAccessStream> ImagePicker()
        {
            FileOpenPicker filePicker = new FileOpenPicker();
            //filePicker.SuggestedStartLocation = PickerLocationId.Desktop;
            filePicker.FileTypeFilter.Add(".png");
            filePicker.FileTypeFilter.Add(".jpg"); // TODO: check WIC formats, know DDS is in it.
            filePicker.FileTypeFilter.Add(".jpeg");
            filePicker.FileTypeFilter.Add(".tif");
            filePicker.FileTypeFilter.Add(".tiff");
            StorageFile file = await filePicker.PickSingleFileAsync();
            if (file == null)
                return null;
            return await file.OpenAsync(FileAccessMode.Read);
        }

        [ComImport]
        [Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private unsafe interface IMemoryBufferByteAccess
        {
            void GetBuffer(out byte *buffer, out uint capacity);
        }

        private async Task LoadImage()
        {
            using (IRandomAccessStream file = await ImagePicker())
            {
                if (file == null)
                    return;

                // Force BGRA8 so the 4-bytes-per-pixel indexing below holds for greyscale and 16-bit images too.
                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(file);
                using (SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore))
                using (BitmapBuffer buffer = bitmap.LockBuffer(BitmapBufferAccessMode.Read))
                using (IMemoryBufferReference reference = buffer.CreateReference())
                    unsafe
                    {
                        ((IMemoryBufferByteAccess)reference).GetBuffer(out byte *imageData, out uint capacity);
                        BitmapPlaneDescription layout = buffer.GetPlaneDescription(0);
                        byte[,,] cache = new byte[layout.Width, layout.Height, 3];
                        for (int h = 0; h < layout.Height; h++)
                        {
                            int row = layout.StartIndex + layout.Stride * h;
                            for (int w = 0; w < layout.Width; w++)
                            {
                                cache[w, h, 0] = imageData[row + 4 * w + 0]; // B
                                cache[w, h, 1] = imageData[row + 4 * w + 1]; // G
                                cache[w, h, 2] = imageData[row + 4 * w + 2]; // R
                            }
                        }
                        SingleCache = cache;
                    }

                // The decoder has consumed the stream; rewind it for the preview image.
                file.Seek(0);
                BitmapImage image = new BitmapImage();
                await image.SetSourceAsync(file);
                Single = image;
            }
        }

        private void CoordToPixel(float longitude, float latitude, out int x, out int y)
        {
            Model.Projection.Projection projection = Model.Projection.Projections.PlateCarree;
            projection.CoordToImage(longitude, latitude, out float u, out float v);

            // Image row 0 is north (+90), so v = +1 maps to the top row.
            x = (int)MathF.Round((u + 1f) / 2f * (SingleCache.GetLength(0) - 1));
            y = (int)MathF.Round((1f - v) / 2f * (SingleCache.GetLength(1) - 1));
        }

        /// <summary>Samples one colour channel (0 = B, 1 = G, 2 = R) as 0..1.</summary>
        public float GetChannel(float longitude, float latitude, int channel)
        {
            CoordToPixel(longitude, latitude, out int x, out int y);
            return SingleCache[x, y, channel] / 255f;
        }

        /// <summary>Samples brightness (mean of R, G, B) scaled to 0..limit.</summary>
        public float GetElevation(float longitude, float latitude, float limit) // 8.848 for Earth Mt Everest. -8 for NASA bathymetry data
        {
            CoordToPixel(longitude, latitude, out int x, out int y);

            //int minX = (int)Math.Floor(x), maxX = (int)Math.Ceiling(x), minY = (int)Math.Floor(y), maxY = (int)Math.Ceiling(y);
            //float minXdata, maxXdata, minYdata, maxYdata;

            //minXdata = (maxX - x) * SingleCache[minX, minY] / 255f;
            //maxXdata = (x - minX) * SingleCache[maxX, minY] / 255f;
            //minYdata = minXdata + maxXdata;

            //minXdata = (maxX - x) * SingleCache[minX, maxY] / 255f;
            //maxXdata = (x - minX) * SingleCache[maxX, maxY] / 255f;
            //maxYdata = minXdata + maxXdata;

            //float data = (maxY - y) * minYdata + (y - minY) * maxYdata;

            float data = (SingleCache[x, y, 0] + SingleCache[x, y, 1] + SingleCache[x, y, 2]) / (3f * 255f);

            return data * limit;
        }

        private readonly float ReciprocalLog2 = 1f / MathF.Log(2f);
        private readonly float BaseResolution = MathF.Log(MathF.Cos(MathF.Asin(-1f / 3f)) / 3f) / MathF.Log(2f);
        public int LoadedResolution => !IsComplete ? 0 : true /* IsSingle */ ? (int)MathF.Floor(MathF.Log(SingleCache.GetLength(0)) * ReciprocalLog2 + BaseResolution) : -1 ;
        
        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}