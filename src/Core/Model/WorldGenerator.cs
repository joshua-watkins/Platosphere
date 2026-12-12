using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Platosphere.Core.Model.Import;
using Platosphere.Core.Model.Procedural;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Model
{
    /// <summary>
    /// The shape of a world to generate: the solid its mesh is built on and how finely, the ellipsoid it's wrapped
    /// around, how high and deep its heights reach, and its axial tilt. The defaults are an Earth-like world on the
    /// octahedron at resolution 8.
    /// </summary>
    public sealed record WorldOptions
    {
        /// <summary>The solid the mesh is subdivided from. A procedural world can't use <see cref="Geometry.Projection"/>.</summary>
        public Geometry Geometry { get; init; } = Geometry.Octahedron;

        /// <summary>How many times the solid is subdivided; each step has four times the triangles. See <see cref="World.World.MeshSize"/>.</summary>
        public int Resolution { get; init; } = 8;

        /// <summary>The ellipsoid's semi-axes, in kilometres.</summary>
        public Geoid Axes { get; init; } = ReferenceEllipsoids.WGS84.Axes;

        /// <summary>Kilometres above sea level of the highest ground: a topography map's top value, or a procedural world's highest peak.</summary>
        public float Highest { get; init; } = ReferenceEllipsoids.WGS84.Highest;

        /// <summary>Kilometres below sea level of the deepest sea floor.</summary>
        public float Deepest { get; init; } = ReferenceEllipsoids.WGS84.Deepest;

        /// <summary>Axial tilt in degrees, which gives a procedural world its seasons.</summary>
        public float Tilt { get; init; } = EarthTilt;

        /// <summary>Earth's axial tilt, in degrees.</summary>
        public const float EarthTilt = 23.44f;

        /// <summary>The options a saved world was set up with.</summary>
        public static WorldOptions From(WorldSetup setup)
        {
            ArgumentNullException.ThrowIfNull(setup);
            return new WorldOptions
            {
                Geometry = setup.Geometry,
                Resolution = setup.Resolution,
                Axes = setup.Axes,
                Highest = setup.Highest,
                Deepest = setup.Deepest,
                Tilt = setup.Tilt,
            };
        }

        /// <summary>The world's mean radius in kilometres.</summary>
        internal float Radius => (Axes.A + Axes.B + Axes.C) / 3;
    }

    /// <summary>
    /// The maps a world is made from: a topography map (required), and optionally a bathymetry map and a vegetation
    /// map for its colours. Each height map's brightness runs from sea level to its highest or deepest value.
    /// </summary>
    public sealed record WorldMaps(Map Topography, Map Bathymetry = null, Map Vegetation = null)
    {
        /// <summary>True when bright topography is high ground and black is sea level; false for the reverse.</summary>
        public bool IsTopographyBrightHigh { get; init; } = true;

        /// <summary>True when bright bathymetry is deep water and black is sea level; false for the reverse.</summary>
        public bool IsBathymetryBrightDeep { get; init; }

        /// <summary>
        /// Height in kilometres at a longitude and latitude in degrees: the topography's height above sea level,
        /// less the bathymetry's depth below it.
        /// </summary>
        internal Func<float, float, float> Elevation(float highest, float deepest)
        {
            Map topography = Topography, bathymetry = Bathymetry;
            bool brightIsHigh = IsTopographyBrightHigh, brightIsDeep = IsBathymetryBrightDeep;
            return (longitude, latitude) => highest * Level(topography, brightIsHigh, longitude, latitude)
                - (bathymetry == null ? 0 : deepest * Level(bathymetry, brightIsDeep, longitude, latitude));
        }

        /// <summary>A height or depth map's level, from 0 (sea level) to 1 (the highest or deepest it shows).</summary>
        private static float Level(Map map, bool brightIsFar, float longitude, float latitude)
        {
            float brightness = map.GetBrightness(longitude, latitude);
            return brightIsFar ? brightness : 1f - brightness;
        }

        /// <summary>The most detailed height map's width in pixels.</summary>
        internal int HeightDetail => Math.Max(Topography.Width, Bathymetry?.Width ?? 0);

        /// <summary>
        /// Reads the maps a setup from maps names, from PNG files (see <see cref="PngReader"/>): each whole or as its
        /// tiles, in its projection, and with the setup's brightness directions. A map the setup doesn't name, or
        /// names only some tiles of, is left out. For other image formats, decode them yourself into
        /// <see cref="MapImage"/>s.
        /// </summary>
        /// <exception cref="ArgumentException">The setup names no topography map.</exception>
        /// <exception cref="InvalidDataException">A file isn't a PNG image, or is damaged.</exception>
        public static WorldMaps Load(WorldSetup setup)
        {
            ArgumentNullException.ThrowIfNull(setup);
            Map topography = LoadMap(setup.TopographyPath, setup.IsTopographySplit, setup.TopographyTiles, setup.TopographyProjection, greyscale: true)
                ?? throw new ArgumentException("The setup names no topography map.", nameof(setup));
            return new WorldMaps(topography,
                LoadMap(setup.BathymetryPath, setup.IsBathymetrySplit, setup.BathymetryTiles, setup.BathymetryProjection, greyscale: true),
                LoadMap(setup.VegetationPath, setup.IsVegetationSplit, setup.VegetationTiles, setup.VegetationProjection, greyscale: false))
            {
                IsTopographyBrightHigh = setup.IsTopographyBrightHigh,
                IsBathymetryBrightDeep = setup.IsBathymetryBrightDeep,
            };
        }

        private static Map LoadMap(string path, bool split, string[] tiles, string projection, bool greyscale)
        {
            if (split)
                return tiles == null || tiles.Length != MapTiles.Columns * MapTiles.Rows || tiles.Any(string.IsNullOrEmpty) ? null
                    : new TiledMap(MapTiles.Columns, MapTiles.Rows, tiles.Select(tile => PngReader.Read(tile, greyscale)).ToList());
            return string.IsNullOrEmpty(path) ? null
                : PngReader.Read(path, greyscale, Projection.Projections.Find(projection) ?? Projection.Projections.PlateCarree);
        }
    }

    /// <summary>
    /// A generated world: its mesh, the heights between its vertices, and its maps as textures. Everything here is
    /// safe to read from any thread; the textures and height grids are CPU-bound, so make them off a UI thread.
    /// </summary>
    public sealed class GeneratedWorld
    {
        private readonly Func<MapLayer, int, (byte[] Pixels, int Width, int Height)?> texture;

        internal GeneratedWorld(World.World mesh, WorldOptions options, Func<float, float, float> elevation, int heightDetail,
            IReadOnlyList<MapLayer> layers, Func<MapLayer, int, (byte[] Pixels, int Width, int Height)?> texture, ProceduralWorld procedural)
        {
            (Mesh, Options, Elevation, HeightDetail, Layers, this.texture, Procedural) = (mesh, options, elevation, heightDetail, layers, texture, procedural);
        }

        /// <summary>The mesh, its vertices on the ellipsoid at their heights and coloured.</summary>
        public World.World Mesh { get; }

        /// <summary>The options it was generated with.</summary>
        public WorldOptions Options { get; }

        /// <summary>
        /// Height in kilometres (negative below sea level) at a longitude and latitude in degrees, with all the detail
        /// between the vertices: from the maps, or a procedural world's baked maps. Null for a procedural world that
        /// wasn't baked.
        /// </summary>
        public Func<float, float, float> Elevation { get; }

        /// <summary>How many pixels wide the most detailed source of <see cref="Elevation"/> is: the widest height map, or the baked maps.</summary>
        public int HeightDetail { get; }

        /// <summary>How far the heights can reach from sea level, up or down, in kilometres.</summary>
        public float HeightRange => Math.Max(Options.Highest, Options.Deepest);

        /// <summary>
        /// The layers <see cref="Texture"/> can draw: a procedural world's (see <see cref="ProceduralWorld.Layers"/>),
        /// or, from maps, the terrain if there's a vegetation map. Empty when there's nothing to draw.
        /// </summary>
        public IReadOnlyList<MapLayer> Layers { get; }

        /// <summary>The procedural world's details (its baked maps, legends and timings), or null for a world from maps.</summary>
        public ProceduralWorld Procedural { get; }

        /// <summary>
        /// A layer as a plate carrée texture, BGRA, top row first: a procedural world's baked layer at its full size,
        /// or the vegetation map redrawn in plate carrée and shrunk to fit <paramref name="maxSize"/>. Null for a layer
        /// not in <see cref="Layers"/>.
        /// </summary>
        public (byte[] Pixels, int Width, int Height)? Texture(MapLayer layer = MapLayer.Terrain, int maxSize = 16384)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxSize, 1);
            return Layers.Contains(layer) ? texture(layer, maxSize) : null;
        }

        /// <summary>What a layer's colours stand for; empty for a world from maps.</summary>
        public IReadOnlyList<LegendEntry> Legend(MapLayer layer) => Procedural?.Legend(layer) ?? Array.Empty<LegendEntry>();

        /// <summary>
        /// <see cref="Elevation"/> on a plate carrée grid, row by row from the north, 16 bits each: 0 is the deepest
        /// and 65535 the highest (see <see cref="HeightGrid.Sample"/>). Null without <see cref="Elevation"/>.
        /// </summary>
        public ushort[] SampleHeights(int width, int height)
            => Elevation == null ? null : HeightGrid.Sample(Elevation, width, height, -Options.Deepest, Options.Highest);
    }

    /// <summary>Generates worlds: from a seed, by running the procedural stages, or from maps.</summary>
    public static class WorldGenerator
    {
        /// <summary>
        /// A world made from scratch by every stage <paramref name="settings"/> turns on, which are all of them by
        /// default. The same settings and options always make the same world. <paramref name="progress"/> is told each
        /// stage as it starts. Cancelling <paramref name="cancellationToken"/> stops it between steps of the stages
        /// with an <see cref="OperationCanceledException"/>.
        /// </summary>
        public static GeneratedWorld FromSeed(ProceduralSettings settings, WorldOptions options = null, IProgress<GenerationProgress> progress = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(settings);
            options ??= new WorldOptions();
            if (options.Geometry == Geometry.Projection)
                throw new ArgumentException("A procedural world is built on a solid, not the latitude-longitude grid.", nameof(options));
            cancellationToken.ThrowIfCancellationRequested();
            World.World mesh = World.World.Create(options.Geometry, options.Resolution);
            ProceduralWorld made = Generator.Generate(mesh, settings, options.Radius, options.Highest, options.Deepest, options.Tilt, progress, cancellationToken);
            mesh.ApplyHeights(options.Axes, made.Elevations, made.Colours, cancellationToken);
            BakedMaps maps = made.Maps;
            return new GeneratedWorld(mesh, options, maps == null ? null : (Func<float, float, float>)maps.Elevation, maps?.Width ?? 0,
                maps == null ? Array.Empty<MapLayer>() : made.Layers,
                (layer, _) => (made.Bake(layer), maps.Width, maps.Height), made);
        }

        /// <summary>
        /// A world made from maps: each vertex raised by the topography and lowered by the bathymetry, and coloured
        /// by the vegetation map (white without one). Cancelling <paramref name="cancellationToken"/> stops it with an
        /// <see cref="OperationCanceledException"/>.
        /// </summary>
        public static GeneratedWorld FromMaps(WorldMaps maps, WorldOptions options = null, IProgress<GenerationProgress> progress = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(maps);
            if (maps.Topography == null)
                throw new ArgumentException("A world from maps needs a topography map.", nameof(maps));
            options ??= new WorldOptions();
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new GenerationProgress("Sampling the maps", 0));
            World.World mesh = World.World.Create(options.Geometry, options.Resolution);
            cancellationToken.ThrowIfCancellationRequested();
            Func<float, float, float> elevation = maps.Elevation(options.Highest, options.Deepest);
            Map vegetation = maps.Vegetation;
            // The vertices are sampled from the maps at their full detail.
            mesh.ApplyMaps(options.Axes, elevation, (_, _) => 0f, (longitude, latitude, channel) => vegetation == null ? 1f : vegetation.GetChannel(longitude, latitude, channel), cancellationToken);
            return new GeneratedWorld(mesh, options, elevation, maps.HeightDetail,
                vegetation == null ? Array.Empty<MapLayer>() : new[] { MapLayer.Terrain },
                (_, maxSize) => vegetation.ToPlateCarreeTexture(maxSize), procedural: null);
        }

        /// <summary>
        /// The world a saved setup describes (see <see cref="WorldSetup.Load"/>): from its procedural settings, or from
        /// its maps. The maps are read from the PNG files the setup names (see <see cref="WorldMaps.Load"/>) unless
        /// <paramref name="maps"/> gives them already decoded; the setup's brightness directions apply either way.
        /// </summary>
        public static GeneratedWorld Generate(WorldSetup setup, WorldMaps maps = null, IProgress<GenerationProgress> progress = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(setup);
            WorldOptions options = WorldOptions.From(setup);
            if (setup.Procedural != null)
                return FromSeed(setup.Procedural, options, progress, cancellationToken);
            maps ??= WorldMaps.Load(setup);
            return FromMaps(maps with { IsTopographyBrightHigh = setup.IsTopographyBrightHigh, IsBathymetryBrightDeep = setup.IsBathymetryBrightDeep }, options, progress, cancellationToken);
        }
    }
}
