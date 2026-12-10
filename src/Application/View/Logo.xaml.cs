using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Platosphere.View
{
    /// <summary>The app's logo, a wireframe globe, drawn as vectors in the theme's colours at any size.</summary>
    public sealed partial class Logo : UserControl
    {
        public Logo()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Up to 64 pixels the globe's lines are thinner than a pixel and fade away, so each is outlined 0.4 of a
        /// pixel wider, as tools\Make-AppIcon.ps1 does for the icon's small sizes; more fills the grid in.
        /// </summary>
        private void AdjustStroke(object sender, SizeChangedEventArgs e)
        {
            // In physical pixels: a 20-pixel logo is 30 pixels at 150% display scaling.
            double size = Math.Min(e.NewSize.Width, e.NewSize.Height) * (XamlRoot?.RasterizationScale ?? 1);
            if (size <= 0)
                return;
            double pixels = size <= 64 ? 0.4 : 0;
            double scale = size / Math.Max(Drawing.Width, Drawing.Height); // Physical pixels per unit of the drawing.
            Back.StrokeThickness = Front.StrokeThickness = pixels / scale;
        }
    }
}
