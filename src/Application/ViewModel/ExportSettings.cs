using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Platosphere.Core.Model.Export;

namespace Platosphere.ViewModel
{
    /// <summary>The formats File > Export... writes. Saving a world is separate: it keeps the settings, not the mesh.</summary>
    public enum ExportFormat
    {
        Glb,
        Gltf,
        Obj,
        Svg,
        UnrealPng,
        UnrealRaw,
        Maps,
        Image,
    }

    /// <summary>
    /// What File > Export... writes, chosen in its dialog: the format, and the format's own options. Each world tab
    /// keeps its own, so exporting again starts from the last choice.
    /// </summary>
    public sealed class ExportSettings : INotifyPropertyChanged
    {
        /// <summary>Each format's shown name, its file type's name and its extension, in the order the dialog lists them.</summary>
        public static IReadOnlyList<(ExportFormat Format, string Name, string FileType, string Extension)> Formats { get; } = new[]
        {
            (ExportFormat.Glb, "glTF binary (.glb)", "glTF binary", ".glb"),
            (ExportFormat.Gltf, "glTF (.gltf, with its .bin and texture beside it)", "glTF", ".gltf"),
            (ExportFormat.Obj, "Wavefront OBJ (.obj)", "Wavefront Object", ".obj"),
            (ExportFormat.Svg, "SVG map (.svg)", "SVG map", ".svg"),
            (ExportFormat.Image, "Image of the view (.png)", "PNG image", ".png"),
            (ExportFormat.UnrealPng, "Unreal heightmap, 16-bit PNG (.png)", "Unreal heightmap (16-bit PNG)", ".png"),
            (ExportFormat.UnrealRaw, "Unreal heightmap, raw 16-bit (.r16)", "Unreal heightmap (raw 16-bit)", ".r16"),
            (ExportFormat.Maps, "Maps (.pxw with its topography, bathymetry and vegetation PNGs, and the other map layers)", "World from maps", ".pxw"),
        };

        /// <param name="includeMaps">
        /// True to offer <see cref="ExportFormat.Maps"/>: only a procedural world has maps of its own to write.
        /// </param>
        public ExportSettings(bool includeMaps = false)
            => FormatNames = Formats.Where(f => includeMaps || f.Format != ExportFormat.Maps).Select(f => f.Name).ToList();

        /// <summary>The formats offered, by their shown names.</summary>
        public List<string> FormatNames { get; }

        private ExportFormat format = ExportFormat.Glb;
        public ExportFormat Format
        {
            get => format;
            set
            {
                if (value != format && Enum.IsDefined(value))
                {
                    format = value;
                    OnPropertyChanged(nameof(Format));
                    OnPropertyChanged(nameof(FormatName));
                    OnPropertyChanged(nameof(IsSvg));
                    OnPropertyChanged(nameof(IsUnreal));
                    OnPropertyChanged(nameof(IsImage));
                }
            }
        }

        /// <summary>The format by its shown name, for the dialog's list. A name that isn't one of <see cref="FormatNames"/> is ignored.</summary>
        public string FormatName
        {
            get => Formats.First(f => f.Format == Format).Name;
            set
            {
                foreach (var f in Formats)
                    if (f.Name == value && FormatNames.Contains(value))
                        Format = f.Format;
            }
        }

        /// <summary>The file type the save dialog offers for <see cref="Format"/>: its name and extension.</summary>
        public (string Name, string Extension) FileType
        {
            get
            {
                var f = Formats.First(f => f.Format == Format);
                return (f.FileType, f.Extension);
            }
        }

        public bool IsSvg => Format == ExportFormat.Svg;
        public bool IsUnreal => Format is ExportFormat.UnrealPng or ExportFormat.UnrealRaw;
        public bool IsImage => Format == ExportFormat.Image;

        #region Image

        /// <summary>
        /// The image's least and greatest width and height in pixels. Graphics cards draw up to 16,384, but at that
        /// size the picture alone takes 1 GB; 8,192 is a large poster.
        /// </summary>
        public const int MinImageSide = 16, MaxImageSide = 8192;
        public double MinImageSize => MinImageSide;
        public double MaxImageSize => MaxImageSide;

        private double imageWidth = 1920;
        /// <summary>The image's width in pixels. The view's camera sees more to the sides in a wider image.</summary>
        public double ImageWidth
        {
            get => imageWidth;
            set => Set(ref imageWidth, Math.Round(Clamp(value, MinImageSide, MaxImageSide, imageWidth)), nameof(ImageWidth));
        }

        private double imageHeight = 1080;
        /// <summary>The image's height in pixels.</summary>
        public double ImageHeight
        {
            get => imageHeight;
            set => Set(ref imageHeight, Math.Round(Clamp(value, MinImageSide, MaxImageSide, imageHeight)), nameof(ImageHeight));
        }

        /// <summary>The image's size in pixels.</summary>
        public (int Width, int Height) ImageSize => ((int)ImageWidth, (int)ImageHeight);

        private bool isTransparent;
        /// <summary>True to leave the space around the world transparent, for putting it over something else; false for the view's background.</summary>
        public bool IsTransparent
        {
            get => isTransparent;
            set
            {
                if (value != isTransparent)
                {
                    isTransparent = value;
                    OnPropertyChanged(nameof(IsTransparent));
                }
            }
        }

        #endregion

        #region SVG

        public IReadOnlyList<string> ProjectionNames => SvgMap.ProjectionNames;

        private string projectionName = SvgMap.ProjectionNames[0];
        /// <summary>The SVG map's projection, one of <see cref="ProjectionNames"/>; others are ignored.</summary>
        public string ProjectionName
        {
            get => projectionName;
            set
            {
                if (value != projectionName && ProjectionNames.Contains(value))
                {
                    projectionName = value;
                    OnPropertyChanged(nameof(ProjectionName));
                    OnPropertyChanged(nameof(IsOrthographic));
                }
            }
        }

        /// <summary>True when the SVG map is orthographic, which is centred on a latitude as well.</summary>
        public bool IsOrthographic => ProjectionName == SvgMap.OrthographicName;

        private double centreLongitude;
        /// <summary>The longitude at the map's centre, −180° to 180°.</summary>
        public double CentreLongitude
        {
            get => centreLongitude;
            set => Set(ref centreLongitude, Clamp(value, -180, 180, centreLongitude), nameof(CentreLongitude));
        }

        private double centreLatitude;
        /// <summary>The latitude at an orthographic map's centre, −90° to 90°.</summary>
        public double CentreLatitude
        {
            get => centreLatitude;
            set => Set(ref centreLatitude, Clamp(value, -90, 90, centreLatitude), nameof(CentreLatitude));
        }

        private double width = 2048;
        /// <summary>The map's width in pixels.</summary>
        public double Width
        {
            get => width;
            set => Set(ref width, Math.Round(Clamp(value, SvgMapOptions.MinWidth, SvgMapOptions.MaxWidth, width)), nameof(Width));
        }
        public double MinWidth => SvgMapOptions.MinWidth;
        public double MaxWidth => SvgMapOptions.MaxWidth;

        private double contourInterval = 500;
        /// <summary>Metres between contour lines, from 10 m to 10 km.</summary>
        public double ContourInterval
        {
            get => contourInterval;
            set => Set(ref contourInterval, Clamp(value, 10, 10000, contourInterval), nameof(ContourInterval));
        }

        private double graticuleSpacing = 15;
        /// <summary>Degrees between graticule lines, from 1° to 90°, or 0 for none.</summary>
        public double GraticuleSpacing
        {
            get => graticuleSpacing;
            set => Set(ref graticuleSpacing, value == 0 ? 0 : Clamp(value, 1, 90, graticuleSpacing), nameof(GraticuleSpacing));
        }

        /// <summary>The SVG options as the map writer takes them.</summary>
        public SvgMapOptions SvgOptions => new SvgMapOptions
        {
            Projection = ProjectionName,
            CentreLongitude = (float)CentreLongitude,
            CentreLatitude = IsOrthographic ? (float)CentreLatitude : 0,
            Width = (int)Width,
            ContourInterval = (float)(ContourInterval / 1000),
            GraticuleSpacing = (float)GraticuleSpacing,
        };

        #endregion

        #region Unreal heightmap

        public List<string> SizeNames { get; } = UnrealHeightmap.Sizes.Select(SizeName).ToList();

        private static string SizeName((int Width, int Height) size) => string.Create(CultureInfo.CurrentCulture, $"{size.Width} × {size.Height}");

        private (int Width, int Height) size = UnrealHeightmap.Sizes[1];
        /// <summary>The heightmap's size, one of <see cref="UnrealHeightmap.Sizes"/>.</summary>
        public (int Width, int Height) Size => size;

        /// <summary>The size by its shown name, for the dialog's list.</summary>
        public string HeightmapSize
        {
            get => SizeName(size);
            set
            {
                foreach ((int, int) s in UnrealHeightmap.Sizes)
                    if (SizeName(s) == value && s != size)
                    {
                        size = s;
                        OnPropertyChanged(nameof(HeightmapSize));
                    }
            }
        }

        #endregion

        /// <summary>A number box's value kept in range; an empty box (NaN) keeps the old value.</summary>
        private static double Clamp(double value, double min, double max, double old) => double.IsNaN(value) ? old : Math.Clamp(value, min, max);

        private void Set(ref double field, double value, string name)
        {
            if (value != field)
            {
                field = value;
                OnPropertyChanged(name);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
