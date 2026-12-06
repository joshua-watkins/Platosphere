using System;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using PlateCarree.Model.World;

namespace PlateCarree.Model
{
    /// <summary>
    /// Everything needed to regenerate a world: its geometry, settings and source map files. This is what an
    /// .xtw file stores. The generated mesh isn't stored; it's rebuilt from the maps.
    /// </summary>
    public sealed class WorldSetup
    {
        public const string FileExtension = ".xtw";
        private const int FormatVersion = 1;

        public string Name { get; set; } = "";
        public Geometry Geometry { get; set; } = Geometry.Tetrahedron;
        public int Resolution { get; set; } = 6;
        public bool IsAutoResolution { get; set; }
        public float Tilt { get; set; }
        /// <summary>True when bright topography pixels are high ground and black is sea level; false for the reverse.</summary>
        public bool IsTopographyBrightHigh { get; set; } = true;
        /// <summary>True when bright bathymetry pixels are deep water and black is sea level; false for the reverse.</summary>
        public bool IsBathymetryBrightDeep { get; set; } = true;

        /// <summary>Full paths of the map images, or null for maps that aren't set.</summary>
        public string TopographyPath { get; set; }
        public string BathymetryPath { get; set; }
        public string VegetationPath { get; set; }

        /// <summary>A copy that can be changed without affecting this one (every property is a value or a string).</summary>
        public WorldSetup Clone() => (WorldSetup)MemberwiseClone();

        /// <summary>
        /// Writes the setup as XML. Map paths are stored relative to <paramref name="baseDirectory"/> (the
        /// folder the file is saved in) when they're on the same drive, so a folder holding a setup and its
        /// maps can be moved or shared as a whole.
        /// </summary>
        public void Save(Stream stream, string baseDirectory)
        {
            XElement root = new XElement("World",
                new XAttribute("version", FormatVersion),
                new XElement("Name", Name),
                new XElement("Geometry", Geometry),
                new XElement("Resolution", new XAttribute("auto", IsAutoResolution), Resolution),
                new XElement("Tilt", Tilt.ToString(CultureInfo.InvariantCulture)),
                new XElement("Maps",
                    MapElement("Topography", TopographyPath, baseDirectory, new XAttribute("brightIsHigh", IsTopographyBrightHigh)),
                    MapElement("Bathymetry", BathymetryPath, baseDirectory, new XAttribute("brightIsDeep", IsBathymetryBrightDeep)),
                    MapElement("Vegetation", VegetationPath, baseDirectory)));

            new XDocument(root).Save(stream);
        }

        /// <summary>Reads a setup written by <see cref="Save"/>. Relative map paths are resolved against <paramref name="baseDirectory"/>.</summary>
        /// <exception cref="InvalidDataException">The file isn't a world setup, or a value is invalid.</exception>
        public static WorldSetup Load(Stream stream, string baseDirectory)
        {
            XElement root;
            try
            {
                root = XDocument.Load(stream).Root;
            }
            catch (System.Xml.XmlException e)
            {
                throw new InvalidDataException("The file isn't a valid world setup: " + e.Message, e);
            }
            if (root?.Name != "World")
                throw new InvalidDataException("The file isn't a world setup.");
            int version = ParseInt(root.Attribute("version")?.Value ?? "", "version");
            if (version > FormatVersion)
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"The file was saved by a newer version of the app (format {version})."));

            try
            {
                return Parse(root, baseDirectory);
            }
            catch (FormatException e) // From the (bool) conversions of malformed attributes.
            {
                throw new InvalidDataException("The world setup has an invalid value: " + e.Message, e);
            }
        }

        private static WorldSetup Parse(XElement root, string baseDirectory)
        {
            WorldSetup setup = new WorldSetup();
            setup.Name = (string)root.Element("Name") ?? "";
            if (root.Element("Geometry") is XElement geometry)
            {
                if (!Enum.TryParse(geometry.Value, out Geometry parsed) || parsed == Geometry.Unknown || !Enum.IsDefined(parsed))
                    throw new InvalidDataException($"Unknown geometry \"{geometry.Value}\".");
                setup.Geometry = parsed;
            }
            if (root.Element("Resolution") is XElement resolution)
            {
                setup.Resolution = ParseInt(resolution.Value, "resolution");
                // Only the valid range is enforced here. Levels outside the expected range open (the app warns),
                // and so do levels too large for the geometry: Generate explains that, and the user can lower it.
                if (setup.Resolution < World.World.MinResolution || setup.Resolution > World.World.MaxResolution)
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"Resolution {setup.Resolution} is outside {World.World.MinResolution} to {World.World.MaxResolution}."));
                setup.IsAutoResolution = (bool?)resolution.Attribute("auto") ?? false;
            }
            if (root.Element("Tilt") is XElement tilt)
            {
                if (!float.TryParse(tilt.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                    throw new InvalidDataException($"Invalid tilt \"{tilt.Value}\".");
                setup.Tilt = value;
            }

            XElement maps = root.Element("Maps");
            setup.TopographyPath = MapPath(maps?.Element("Topography"), baseDirectory);
            setup.BathymetryPath = MapPath(maps?.Element("Bathymetry"), baseDirectory);
            setup.VegetationPath = MapPath(maps?.Element("Vegetation"), baseDirectory);
            setup.IsTopographyBrightHigh = (bool?)maps?.Element("Topography")?.Attribute("brightIsHigh") ?? true;
            setup.IsBathymetryBrightDeep = (bool?)maps?.Element("Bathymetry")?.Attribute("brightIsDeep") ?? true;
            return setup;
        }

        private static XElement MapElement(string name, string path, string baseDirectory, params object[] extra)
        {
            XElement element = new XElement(name, extra);
            if (!string.IsNullOrEmpty(path))
                element.Add(new XAttribute("path", RelativeIfPossible(path, baseDirectory)));
            return element;
        }

        private static string MapPath(XElement element, string baseDirectory)
        {
            string path = (string)element?.Attribute("path");
            if (string.IsNullOrEmpty(path))
                return null;
            return baseDirectory == null ? path : Path.GetFullPath(path, baseDirectory);
        }

        private static string RelativeIfPossible(string path, string baseDirectory)
        {
            if (baseDirectory == null)
                return path;
            // Path.GetRelativePath returns the path unchanged when the drives differ.
            return Path.GetRelativePath(baseDirectory, path);
        }

        private static int ParseInt(string text, string what)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                throw new InvalidDataException($"Invalid {what} \"{text}\".");
            return value;
        }
    }
}
