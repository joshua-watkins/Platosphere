using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Data.Xml.Dom;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

using PlateCarree.Model;
using PlateCarree.Model.Projection;
using PlateCarree.Model.World;
using Geometry = PlateCarree.Model.World.Geometry;

namespace PlateCarree.ViewModel
{
    public class WorldTab : Tab
    {
        private static int newCount = 0;

        private WorldTab()
        {
            CalculateResolution = new RelayCommand(() =>
            {
                //if(IsAutoResolution)
                //    Resolution = (int)MathF.Floor((MathF.Log(topographyData.GetLength(0)) + MathF.Log(MathF.Cos(MathF.Asin(-1f / 3)) / 3)) / MathF.Log(2));
            }, () => IsTopographyLoaded); // TODO: should be the minimum of topo, bath and veg.
            GenerateWorld = new AsyncRelayCommand<Rendering.MeshRenderer>(Generate, _ => IsTopographyLoaded, "Couldn't generate the world");

            // Generate (and the auto-resolution check) become available once a topography map is loaded.
            TopographyPicker.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(ProjectionPicker.IsComplete))
                {
                    OnPropertyChanged(nameof(IsTopographyLoaded));
                    GenerateWorld.OnCanExecuteChanged();
                    CalculateResolution.OnCanExecuteChanged();
                }
            };
        }

        /// <summary>
        /// Builds the mesh on a background thread, so the window stays responsive, then hands it to the renderer.
        /// Topography is required; bathymetry defaults to sea level and vegetation to white when not loaded.
        /// </summary>
        private async Task Generate(Rendering.MeshRenderer renderer)
        {
            // Snapshot everything the worker reads, so changes made in the UI while it runs can't affect it.
            Geometry geometry = Geometry;
            int resolution = Resolution;
            MapImage topography = TopographyPicker.Map, bathymetry = BathymetryPicker.Map, vegetation = VegetationPicker.Map;
            bool brightIsDeep = IsBathymetryBrightDeep;
            if (topography == null)
                return;

            Rendering.Mesh mesh;
            IsGenerating = true;
            try
            {
                mesh = await Task.Run(() =>
                {
                    World world = World.Create(geometry, resolution);
                    world.ApplyMaps(Geoids.WGS84,
                        (lon, lat) => topography.GetBrightness(lon, lat) * MaxElevation,
                        (lon, lat) => bathymetry == null ? 0f : -MaxOceanDepth * BathymetryDepth(bathymetry, brightIsDeep, lon, lat),
                        (lon, lat, channel) => vegetation == null ? 1f : vegetation.GetChannel(lon, lat, channel));
                    return Rendering.Mesh.FromColors(world.GetVertexBuffer(), world.GetColorBuffer(), world.GetIndexBuffer());
                });
            }
            finally
            {
                IsGenerating = false;
            }

            // Back on the UI thread.
            renderer.Mesh = mesh;
            renderer.Camera.MinRadius = 6400;
            renderer.Camera.Radius = 15000;
        }

        public WorldTab(Geometry geometry) : this()
        {
            SaveFile = null;
            Title = "World" + ++newCount;
            Geometry = geometry;
        }

        public WorldTab(StorageFile file) : this()
        {
            SaveFile = file;
            Title = "loading...";
            Geometry = Geometry.Unknown;
        }

        public StorageFile SaveFile { get; set; }
        public string Name { get; set; } // TODO: either set by loadfromsave or set to title
        private Geometry geometry;
        public Geometry Geometry
        {
            get => geometry;
            set
            {
                if (value != geometry)
                {
                    geometry = value;
                    OnPropertyChanged(nameof(Geometry));
                    OnPropertyChanged(nameof(GeometryName));
                    OnPropertyChanged(nameof(IsPlatonicGeometry));
                }
            }
        }
        public bool IsPlatonicGeometry => Geometry != Geometry.Unknown && Geometry != Geometry.Projection;

        // WinUI 3 can't display boxed .NET enums in a ComboBox (items render blank), so the picker binds to names.
        public List<string> PlatonicGeometries { get; } = Enum.GetNames<Geometry>().Skip(2).ToList();
        public string GeometryName
        {
            get => Geometry.ToString();
            set
            {
                if (Enum.TryParse(value, out Geometry parsed))
                    Geometry = parsed;
            }
        }

        public async Task LoadFromSaveFile() // TODO: should be static.
        {
            if (SaveFile == null)
                throw new ArgumentNullException("SaveFile", "A save file must be set before it can be loaded from.");

            IRandomAccessStream stream = await SaveFile.OpenAsync(FileAccessMode.Read);

            XmlDocument document = await XmlDocument.LoadFromFileAsync(SaveFile);


        }

        public async Task StoreToSaveFile()
        {
            if (SaveFile == null)
                throw new ArgumentNullException("SaveFile", "A save file must be set before it can be stored to.");

            IRandomAccessStream stream = await SaveFile.OpenAsync(FileAccessMode.ReadWrite);
        }

        public async Task ExportToObjFile(StorageFile file)
        {
            if (file == null)
                throw new ArgumentNullException("file", "An output file must be set before it can be exported to.");

            IRandomAccessStream stream = await file.OpenAsync(FileAccessMode.ReadWrite);
        }

        // Each tab owns its pickers for its lifetime; the views bind to them once.
        public ProjectionPicker TopographyPicker { get; } = new ProjectionPicker();
        public ProjectionPicker BathymetryPicker { get; } = new ProjectionPicker();
        public ProjectionPicker VegetationPicker { get; } = new ProjectionPicker();

        private const float MaxElevation = 8.848f; // km, the height of the brightest topography pixel (Mount Everest).
        private const float MaxOceanDepth = 8f; // km, deepest value a bathymetry map can express.

        private bool isBathymetryBrightDeep = true;
        /// <summary>True when bright bathymetry pixels mean deep water; false when bright means shallow.</summary>
        public bool IsBathymetryBrightDeep
        {
            get => isBathymetryBrightDeep;
            set
            {
                if (value != isBathymetryBrightDeep)
                {
                    isBathymetryBrightDeep = value;
                    OnPropertyChanged(nameof(IsBathymetryBrightDeep));
                }
            }
        }

        /// <summary>Normalized depth at a coordinate, 0 (sea level) to 1 (MaxOceanDepth).</summary>
        private static float BathymetryDepth(MapImage bathymetry, bool brightIsDeep, float longitude, float latitude)
        {
            float brightness = bathymetry.GetBrightness(longitude, latitude);
            return brightIsDeep ? brightness : 1f - brightness;
        }

        public bool IsTopographyLoaded => TopographyPicker.IsComplete;
        public bool IsBathymetryLoaded => BathymetryPicker.IsComplete;
        public bool IsVegetationLoaded => VegetationPicker.IsComplete;

        private int resolution = 6;
        public int Resolution
        {
            get => resolution;
            set
            {
                resolution = value;
                OnPropertyChanged(nameof(Resolution));
            }
        }
        private bool isAutoResolution = false;
        public bool IsAutoResolution
        {
            get => isAutoResolution;
            set
            {
                isAutoResolution = value;
                OnPropertyChanged(nameof(IsAutoResolution));
                OnPropertyChanged(nameof(IsManualResolution));
            }
        }
        public bool IsManualResolution => !IsAutoResolution;
        public RelayCommand CalculateResolution { get; private set; }

        private bool isSplitMap = false;
        public bool IsSplitMap
        {
            get => isSplitMap;
            set
            {
                isSplitMap = value;
                OnPropertyChanged(nameof(IsSplitMap));
                OnPropertyChanged(nameof(IsSingleMap));
            }
        }
        public bool IsSingleMap => !IsSplitMap;

        private float tilt;
        /// <summary>Axial tilt of the world in the view, in degrees.</summary>
        public float Tilt
        {
            get => tilt;
            set
            {
                if (value != tilt)
                {
                    tilt = value;
                    OnPropertyChanged(nameof(Tilt));
                }
            }
        }

        public AsyncRelayCommand<Rendering.MeshRenderer> GenerateWorld { get; private set; }

        private bool isGenerating;
        public bool IsGenerating
        {
            get => isGenerating;
            private set
            {
                isGenerating = value;
                OnPropertyChanged(nameof(IsGenerating));
            }
        }
    }
}