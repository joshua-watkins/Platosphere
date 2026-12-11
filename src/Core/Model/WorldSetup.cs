using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Platosphere.Core.Model.World;

using MapLayer = Platosphere.Core.Model.Procedural.MapLayer;

namespace Platosphere.Core.Model
{
    /// <summary>
    /// Everything needed to regenerate a world: its geometry, settings and source map files. This is what an
    /// .xwd file stores. The generated mesh isn't stored; it's rebuilt from the maps.
    /// </summary>
    public sealed class WorldSetup
    {
        /// <summary>A saved world's file extension: an Extensible World.</summary>
        public const string FileExtension = ".xwd";

        /// <summary>The extension worlds were saved with before <see cref="FileExtension"/>. Their contents are the same.</summary>
        public const string OldFileExtension = ".xtw";
        private const int FormatVersion = 1;

        /// <summary>The world's name.</summary>
        public string Name { get; set; } = "";
        /// <summary>What the mesh is subdivided from.</summary>
        public Geometry Geometry { get; set; } = Geometry.Tetrahedron;
        /// <summary>How many times the mesh is subdivided (see <see cref="World.World.MeshSize"/>).</summary>
        public int Resolution { get; set; } = 6;
        /// <summary>True when the app picks <see cref="Resolution"/> to suit the maps (see <see cref="World.World.AutoResolution"/>).</summary>
        public bool IsAutoResolution { get; set; }
        /// <summary>Axial tilt in degrees: how far the view leans the axis, and a procedural world's seasons.</summary>
        public float Tilt { get; set; }
        /// <summary>True when bright topography pixels are high ground and black is sea level; false for the reverse.</summary>
        public bool IsTopographyBrightHigh { get; set; } = true;
        /// <summary>True when bright bathymetry pixels are deep water and black is sea level; false for the reverse.</summary>
        public bool IsBathymetryBrightDeep { get; set; }

        /// <summary>
        /// The name of the world's ellipsoid: one of <see cref="ReferenceEllipsoids.All"/>, or
        /// <see cref="ReferenceEllipsoids.Custom"/> for <see cref="Axes"/> set by hand.
        /// </summary>
        public string Ellipsoid { get; set; } = ReferenceEllipsoids.WGS84.Name;
        /// <summary>The ellipsoid's semi-axes in kilometres; a preset's own when <see cref="Ellipsoid"/> names one.</summary>
        public Geoid Axes { get; set; } = ReferenceEllipsoids.WGS84.Axes;
        /// <summary>Kilometres above sea level that the topography map's top value stands for.</summary>
        public float Highest { get; set; } = ReferenceEllipsoids.WGS84.Highest;
        /// <summary>Kilometres below sea level that the bathymetry map's bottom value stands for.</summary>
        public float Deepest { get; set; } = ReferenceEllipsoids.WGS84.Deepest;

        /// <summary>Full paths of the map images, or null for maps that aren't set.</summary>
        public string TopographyPath { get; set; }
        /// <inheritdoc cref="TopographyPath"/>
        public string BathymetryPath { get; set; }
        /// <inheritdoc cref="TopographyPath"/>
        public string VegetationPath { get; set; }

        /// <summary>The projections the maps are drawn in, by <see cref="Projection.Projection.Name"/>.</summary>
        public string TopographyProjection { get; set; } = Projection.Projections.PlateCarree.Name;
        /// <inheritdoc cref="TopographyProjection"/>
        public string BathymetryProjection { get; set; } = Projection.Projections.PlateCarree.Name;
        /// <inheritdoc cref="TopographyProjection"/>
        public string VegetationProjection { get; set; } = Projection.Projections.PlateCarree.Name;

        /// <summary>True for a map that's used as its tiles rather than its single image.</summary>
        public bool IsTopographySplit { get; set; }
        /// <inheritdoc cref="IsTopographySplit"/>
        public bool IsBathymetrySplit { get; set; }
        /// <inheritdoc cref="IsTopographySplit"/>
        public bool IsVegetationSplit { get; set; }

        /// <summary>
        /// Full paths of each map's tiles, in <see cref="MapTiles.Names"/>' order, with null for a tile that isn't
        /// set. A map keeps both its image and its tiles, whichever is in use.
        /// </summary>
        public string[] TopographyTiles { get; set; } = new string[MapTiles.Names.Count];
        /// <inheritdoc cref="TopographyTiles"/>
        public string[] BathymetryTiles { get; set; } = new string[MapTiles.Names.Count];
        /// <inheritdoc cref="TopographyTiles"/>
        public string[] VegetationTiles { get; set; } = new string[MapTiles.Names.Count];

        /// <summary>True to draw the vegetation map over the world as a texture, rather than a colour per vertex.</summary>
        public bool IsTextured { get; set; }
        /// <summary>True to shade the relief between the vertices.</summary>
        public bool IsReliefShaded { get; set; } = true;

        /// <summary>Which layer of a procedural world's baked map is shown as its texture.</summary>
        public MapLayer MapLayer { get; set; }

        /// <summary>The range of <see cref="ReliefExaggeration"/>.</summary>
        public const float MinReliefExaggeration = 1, MaxReliefExaggeration = 50;
        /// <summary>How many times steeper than real the relief is shaded.</summary>
        public float ReliefExaggeration { get; set; } = 10;

        /// <summary>The latitude and longitude at the centre of the view, in degrees.</summary>
        public float ViewLatitude { get; set; }
        /// <inheritdoc cref="ViewLatitude"/>
        public float ViewLongitude { get; set; }
        /// <summary>
        /// The camera's distance from the world's centre, in the world's units, or null for fully zoomed out. It
        /// only means something for a generated world, so it's applied when the world is next generated.
        /// </summary>
        public float? ViewDistance { get; set; }

        /// <summary>
        /// For a procedural world, its seed, settings and stages (it has no maps); null for a world from maps.
        /// </summary>
        public Procedural.ProceduralSettings Procedural { get; set; }

        /// <summary>A copy that can be changed without affecting this one (every property is a value, a string or an immutable record).</summary>
        public WorldSetup Clone()
        {
            WorldSetup copy = (WorldSetup)MemberwiseClone();
            copy.TopographyTiles = (string[])TopographyTiles.Clone();
            copy.BathymetryTiles = (string[])BathymetryTiles.Clone();
            copy.VegetationTiles = (string[])VegetationTiles.Clone();
            return copy;
        }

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
                new XElement("Ellipsoid", new XAttribute("name", Ellipsoid ?? ReferenceEllipsoids.Custom),
                    new XAttribute("a", Axes.A), new XAttribute("b", Axes.B), new XAttribute("c", Axes.C)),
                new XElement("Heights", new XAttribute("highest", Highest), new XAttribute("deepest", Deepest)),
                ViewElement(),
                ProceduralElement(),
                new XElement("Maps",
                    MapElement("Topography", TopographyPath, TopographyProjection, IsTopographySplit, TopographyTiles, baseDirectory, new XAttribute("brightIsHigh", IsTopographyBrightHigh)),
                    MapElement("Bathymetry", BathymetryPath, BathymetryProjection, IsBathymetrySplit, BathymetryTiles, baseDirectory, new XAttribute("brightIsDeep", IsBathymetryBrightDeep)),
                    MapElement("Vegetation", VegetationPath, VegetationProjection, IsVegetationSplit, VegetationTiles, baseDirectory)));

            new XDocument(root).Save(stream);
        }

        /// <summary>A procedural world's settings, or nothing for a world from maps.</summary>
        private XElement ProceduralElement()
        {
            if (Procedural is not Procedural.ProceduralSettings p)
                return null;
            return new XElement("Procedural",
                new XAttribute("seed", p.Seed),
                new XAttribute("landShare", p.LandShare), new XAttribute("plates", p.PlateCount),
                new XAttribute("roughness", p.Roughness), new XAttribute("erosionPasses", p.ErosionPasses),
                new XElement("Stages",
                    new XAttribute("noise", p.Noise), new XAttribute("plates", p.Plates), new XAttribute("climate", p.Climate),
                    new XAttribute("erosion", p.Erosion), new XAttribute("bake", p.Bake)));
        }

        /// <summary>Reads a procedural world's settings; a value that's missing takes the default.</summary>
        private static Procedural.ProceduralSettings ParseProcedural(XElement element)
        {
            if (element == null)
                return null;
            Procedural.ProceduralSettings defaults = new Procedural.ProceduralSettings();
            XElement stages = element.Element("Stages");
            Procedural.ProceduralSettings p = new Procedural.ProceduralSettings
            {
                Seed = element.Attribute("seed") is XAttribute seed ? ParseInt(seed.Value, "seed") : defaults.Seed,
                LandShare = element.Attribute("landShare") != null ? ParseFloat(element, "landShare") : defaults.LandShare,
                PlateCount = element.Attribute("plates") is XAttribute plates ? ParseInt(plates.Value, "plate count") : defaults.PlateCount,
                Roughness = element.Attribute("roughness") != null ? ParseFloat(element, "roughness") : defaults.Roughness,
                ErosionPasses = element.Attribute("erosionPasses") is XAttribute passes ? ParseInt(passes.Value, "erosion passes") : defaults.ErosionPasses,
                Noise = (bool?)stages?.Attribute("noise") ?? defaults.Noise,
                Plates = (bool?)stages?.Attribute("plates") ?? defaults.Plates,
                Climate = (bool?)stages?.Attribute("climate") ?? defaults.Climate,
                Erosion = (bool?)stages?.Attribute("erosion") ?? defaults.Erosion,
                Bake = (bool?)stages?.Attribute("bake") ?? defaults.Bake,
            };
            if (p.Validate() is string error)
                throw new InvalidDataException(error);
            return p;
        }

        private XElement ViewElement()
        {
            XElement view = new XElement("View",
                new XAttribute("latitude", ViewLatitude), new XAttribute("longitude", ViewLongitude),
                new XAttribute("textured", IsTextured), new XAttribute("relief", IsReliefShaded),
                new XAttribute("exaggeration", ReliefExaggeration));
            if (MapLayer != MapLayer.Terrain)
                view.Add(new XAttribute("layer", MapLayer));
            if (ViewDistance is float distance)
                view.Add(new XAttribute("distance", distance));
            return view;
        }

        /// <summary>The view settings. Files from before they were saved take the app's defaults.</summary>
        private static void ParseView(XElement view, WorldSetup setup)
        {
            if (view == null)
                return;
            setup.IsTextured = (bool?)view.Attribute("textured") ?? false;
            setup.IsReliefShaded = (bool?)view.Attribute("relief") ?? true;
            if (view.Attribute("exaggeration") != null)
                setup.ReliefExaggeration = ParseFloat(view, "exaggeration");
            if (view.Attribute("latitude") != null)
                setup.ViewLatitude = ParseFloat(view, "latitude");
            if (view.Attribute("longitude") != null)
                setup.ViewLongitude = ParseFloat(view, "longitude");
            if (view.Attribute("distance") != null)
                setup.ViewDistance = ParseFloat(view, "distance");
            if (view.Attribute("layer") is XAttribute layer)
                setup.MapLayer = Enum.TryParse(layer.Value, out MapLayer value) && Enum.IsDefined(value)
                    ? value : throw new InvalidDataException($"There's no map layer called \"{layer.Value}\".");

            if (setup.ReliefExaggeration < MinReliefExaggeration || setup.ReliefExaggeration > MaxReliefExaggeration)
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The relief exaggeration must be from {MinReliefExaggeration} to {MaxReliefExaggeration}."));
            if (Math.Abs(setup.ViewLatitude) > 90 || Math.Abs(setup.ViewLongitude) > 180)
                throw new InvalidDataException("The view's latitude must be within ±90° and its longitude within ±180°.");
            if (setup.ViewDistance <= 0)
                throw new InvalidDataException("The view's distance must be above 0.");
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

            // Files from before these were saved are of Earth, as every world was then.
            if (root.Element("Ellipsoid") is XElement ellipsoid)
            {
                string name = (string)ellipsoid.Attribute("name");
                if (ReferenceEllipsoids.Find(name) is ReferenceEllipsoid preset)
                    (setup.Ellipsoid, setup.Axes) = (preset.Name, preset.Axes);
                else
                {
                    // Custom, or a preset this version doesn't know: the axes are saved either way.
                    Geoid axes = Geoid.FromAxes(ParseFloat(ellipsoid, "a"), ParseFloat(ellipsoid, "b"), ParseFloat(ellipsoid, "c"));
                    if (!ReferenceEllipsoids.AreValidAxes(axes))
                        throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                            $"The ellipsoid's axes must be above 0 and at most {ReferenceEllipsoids.MaxAxis:N0} km."));
                    (setup.Ellipsoid, setup.Axes) = (ReferenceEllipsoids.Custom, axes);
                }
            }
            if (root.Element("Heights") is XElement heights)
            {
                setup.Highest = ParseFloat(heights, "highest");
                setup.Deepest = ParseFloat(heights, "deepest");
                if (!ReferenceEllipsoids.IsValidHighest(setup.Highest) || !ReferenceEllipsoids.IsValidDeepest(setup.Deepest))
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"The highest ground must be above 0 and the deepest point at least 0, both at most {ReferenceEllipsoids.MaxHeight:N0} km."));
            }

            ParseView(root.Element("View"), setup);
            setup.Procedural = ParseProcedural(root.Element("Procedural"));
            if (setup.Procedural != null && setup.Geometry == Geometry.Projection)
                throw new InvalidDataException("A procedural world is built on a solid, not the latitude-longitude grid.");

            XElement maps = root.Element("Maps");

            setup.TopographyPath = MapPath(maps?.Element("Topography"), baseDirectory);
            setup.BathymetryPath = MapPath(maps?.Element("Bathymetry"), baseDirectory);
            setup.VegetationPath = MapPath(maps?.Element("Vegetation"), baseDirectory);
            setup.IsTopographyBrightHigh = (bool?)maps?.Element("Topography")?.Attribute("brightIsHigh") ?? true;
            setup.IsBathymetryBrightDeep = (bool?)maps?.Element("Bathymetry")?.Attribute("brightIsDeep") ?? false;
            setup.TopographyProjection = MapProjection(maps?.Element("Topography"));
            setup.BathymetryProjection = MapProjection(maps?.Element("Bathymetry"));
            setup.VegetationProjection = MapProjection(maps?.Element("Vegetation"));
            (setup.IsTopographySplit, setup.TopographyTiles) = ParseTiles(maps?.Element("Topography"), baseDirectory);
            (setup.IsBathymetrySplit, setup.BathymetryTiles) = ParseTiles(maps?.Element("Bathymetry"), baseDirectory);
            (setup.IsVegetationSplit, setup.VegetationTiles) = ParseTiles(maps?.Element("Vegetation"), baseDirectory);
            return setup;
        }

        private static XElement MapElement(string name, string path, string projection, bool isSplit, string[] tiles, string baseDirectory, params object[] extra)
        {
            XElement element = new XElement(name, extra);
            if (!string.IsNullOrEmpty(path))
                element.Add(new XAttribute("path", RelativeIfPossible(path, baseDirectory)));
            element.Add(new XAttribute("projection", projection ?? Projection.Projections.PlateCarree.Name));
            element.Add(new XAttribute("split", isSplit));
            for (int i = 0; i < Model.MapTiles.Names.Count; i++)
                if (tiles != null && i < tiles.Length && !string.IsNullOrEmpty(tiles[i]))
                    element.Add(new XElement("Tile", new XAttribute("name", Model.MapTiles.Names[i]), new XAttribute("path", RelativeIfPossible(tiles[i], baseDirectory))));
            return element;
        }

        /// <summary>Whether a map is split, and its tiles' paths. Files from before tiles were saved have none.</summary>
        private static (bool IsSplit, string[] Tiles) ParseTiles(XElement element, string baseDirectory)
        {
            string[] tiles = new string[Model.MapTiles.Names.Count];
            foreach (XElement tile in element?.Elements("Tile") ?? Enumerable.Empty<XElement>())
            {
                string name = (string)tile.Attribute("name");
                int index = Model.MapTiles.Names.ToList().IndexOf(name);
                if (index < 0)
                    throw new InvalidDataException($"Unknown tile \"{name}\"; tiles are A1 to D2.");
                tiles[index] = MapPath(tile, baseDirectory);
            }
            return ((bool?)element?.Attribute("split") ?? false, tiles);
        }

        /// <summary>A map's projection. Files from before it was saved had only plate carrée maps.</summary>
        private static string MapProjection(XElement element)
        {
            string name = (string)element?.Attribute("projection");
            if (name == null)
                return Projection.Projections.PlateCarree.Name;
            if (Projection.Projections.Find(name) == null)
                throw new InvalidDataException($"Unknown map projection \"{name}\".");
            return name;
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

        private static float ParseFloat(XElement element, string attribute)
        {
            string text = (string)element.Attribute(attribute) ?? "";
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                throw new InvalidDataException($"Invalid {element.Name.LocalName.ToLowerInvariant()} {attribute} \"{text}\".");
            return value;
        }

        private static int ParseInt(string text, string what)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                throw new InvalidDataException($"Invalid {what} \"{text}\".");
            return value;
        }
    }
}
