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
        private float[,] SingleCache { get; set; }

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

                BitmapImage image = new BitmapImage();
                await image.SetSourceAsync(file);
                Single = image;

                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(file);
                using (SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync())
                using (BitmapBuffer buffer = bitmap.LockBuffer(BitmapBufferAccessMode.Read))
                using (IMemoryBufferReference reference = buffer.CreateReference())
                    unsafe
                    {
                        ((IMemoryBufferByteAccess)reference).GetBuffer(out byte *imageData, out uint capacity);
                        BitmapPlaneDescription layout = buffer.GetPlaneDescription(0);
                        SingleCache = new float[layout.Width, layout.Height];
                        for (int w = 0; w < layout.Width; w++)
                            for (int h = 0; h < layout.Height; h++)
                            {
                                float r, g, b, avg;
                                r = imageData[layout.StartIndex + layout.Stride * h + 4 * w + 2];
                                g = imageData[layout.StartIndex + layout.Stride * h + 4 * w + 1];
                                b = imageData[layout.StartIndex + layout.Stride * h + 4 * w + 0];
                                avg = (r + b + g) / 3f; // r g and b should all be the same...
                                SingleCache[w, h] = avg / 255f;
                            }
                    }
            }
        }

        public float GetElevation(float longitude, float latitude, float limit, int offset = 0) // 8.848 for Earth Mt Everest. -8 for NASA bathymetry data
        {
            Model.Projection.Projection projection = Model.Projection.Projections.PlateCarree;
            projection.CoordToImage(longitude, latitude, out float x, out float y);

            x = (x + 1f) / 2f * (SingleCache.GetLength(0) - 1);
            y = (y + 1f) / 2f * (SingleCache.GetLength(1) - 1);

            //int minX = (int)Math.Floor(x), maxX = (int)Math.Ceiling(x), minY = (int)Math.Floor(y), maxY = (int)Math.Ceiling(y);
            //float minXdata, maxXdata, minYdata, maxYdata;

            //minXdata = (maxX - x) * SingleCache[minX, minY] / 255f;
            //maxXdata = (x - minX) * SingleCache[maxX, minY] / 255f;
            //minYdata = minXdata + maxXdata;

            //minXdata = (maxX - x) * SingleCache[minX, maxY] / 255f;
            //maxXdata = (x - minX) * SingleCache[maxX, maxY] / 255f;
            //maxYdata = minXdata + maxXdata;

            //float data = (maxY - y) * minYdata + (y - minY) * maxYdata;

            float data = SingleCache[(int)Math.Round(x), (int)Math.Round(y)];
                    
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