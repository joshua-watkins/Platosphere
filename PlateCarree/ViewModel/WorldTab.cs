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
            }, () => IsTopographyLoaded); // TODO: does not get called when topo image changes. Also, should be the minimum of topo, bath and veg.
            GenerateWorld = new RelayCommand<Rendering.MeshRenderer>(async (renderer) =>
            {
                // Topography is required; bathymetry defaults to 0 and vegetation to white when not loaded.
                if (!IsTopographyLoaded)
                    return;
                bool hasBathymetry = IsBathymetryLoaded, hasVegetation = IsVegetationLoaded;

                // TODO: ProjectionWorld's face indexing is broken, so projection tabs use a subdivided tetrahedron for now.
                World world = new PlatonicSolidWorld(Resolution, IsPlatonicGeometry ? Geometry : Geometry.Tetrahedron);
                await world.ApplyMaps(Geoids.WGS84,
                    (lon, lat) => TopographyPicker.GetElevation(lon, lat, 8.848f),
                    (lon, lat) => hasBathymetry ? -MaxOceanDepth * BathymetryDepth(lon, lat) : 0f,
                    (lon, lat, channel) => hasVegetation ? VegetationPicker.GetChannel(lon, lat, channel) : 1f
                    );

                renderer.Mesh = Rendering.Mesh.FromColors(world.GetVertexBuffer().ToArray(), world.GetColorBuffer().ToArray(), world.GetIndexBuffer().ToArray());
                renderer.Camera.MinRadius = 6400;
                renderer.Camera.Radius = 15000;
            });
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

        private ProjectionPicker topographyPicker = new ProjectionPicker();
        public ProjectionPicker TopographyPicker
        {
            get => topographyPicker;
            set
            {
                if(value != topographyPicker)
                {
                    topographyPicker = value;
                    OnPropertyChanged(nameof(TopographyPicker));
                }
            }
        }

        private ProjectionPicker bathymetryPicker = new ProjectionPicker();
        public ProjectionPicker BathymetryPicker
        {
            get => bathymetryPicker;
            set
            {
                if (value != bathymetryPicker)
                {
                    bathymetryPicker = value;
                    OnPropertyChanged(nameof(BathymetryPicker));
                }
            }
        }

        private ProjectionPicker vegetationPicker = new ProjectionPicker();
        public ProjectionPicker VegetationPicker
        {
            get => vegetationPicker;
            set
            {
                if (value != vegetationPicker)
                {
                    vegetationPicker = value;
                    OnPropertyChanged(nameof(VegetationPicker));
                }
            }
        }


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
        private float BathymetryDepth(float longitude, float latitude)
        {
            float brightness = BathymetryPicker.GetElevation(longitude, latitude, 1f);
            return IsBathymetryBrightDeep ? brightness : 1f - brightness;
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

        public RelayCommand<Rendering.MeshRenderer> GenerateWorld { get; private set; }
    }
}