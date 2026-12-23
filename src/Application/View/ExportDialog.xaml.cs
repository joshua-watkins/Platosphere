using Microsoft.UI.Xaml.Controls;
using Platosphere.ViewModel;

namespace Platosphere.View
{
    /// <summary>File > Export...: the format, and its options. The choices go straight into the tab's settings.</summary>
    public sealed partial class ExportDialog : ContentDialog
    {
        public ExportDialog(ExportSettings settings)
        {
            Settings = settings;
            InitializeComponent();
        }

        public ExportSettings Settings { get; }

        /// <summary>What each format holds, and what it's for.</summary>
        private string Description(ExportFormat format) => format switch
        {
            ExportFormat.Glb => "The world's mesh in one file, for game engines (Godot, Unity, Unreal) and Blender: in metres, +Y up, with the vegetation map as its texture, or its vertex colours.",
            ExportFormat.Gltf => "The same as .glb, as a readable .gltf file with its data (.bin) and texture (.png) in files of the same name beside it.",
            ExportFormat.Obj => "The mesh with its vertex colours, in kilometres with +Z north, for most 3D programs.",
            ExportFormat.Svg => "A vector map traced from the world: coastline, contour lines, graticule and outline, each a layer an editor can restyle.",
            ExportFormat.Image => "A picture of the world as the view shows it, through the view's camera, at the size you choose. A wider picture shows more to the sides.",
            ExportFormat.UnrealPng or ExportFormat.UnrealRaw => "The heights as a plate carrée landscape heightmap: sea level is the middle value. A note of the scale to import it at is written beside it.",
            ExportFormat.Maps => "The baked plate carrée maps as 16-bit topography and bathymetry and a colour vegetation map, with an .pxw that opens them as a world from maps, to edit them or to use elsewhere. The biome, temperature, rainfall, ocean current and cloud maps are written beside them as PNGs.",
            _ => "",
        };
    }
}
