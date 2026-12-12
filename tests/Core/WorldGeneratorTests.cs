using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Export;
using Platosphere.Core.Model.Procedural;
using Platosphere.Core.Model.Projection;
using Platosphere.Core.Model.World;

namespace Platosphere.Core.Tests
{
    [TestClass]
    public class WorldGeneratorTests
    {
        private static readonly WorldOptions Small = new() { Geometry = Geometry.Octahedron, Resolution = 4, Highest = 5, Deepest = 8 };

        private static readonly ProceduralSettings Quick = new() { Seed = 7, ErosionPasses = 3 };

        /// <summary>A plate carrée map whose grey level is given by longitude and latitude at each pixel centre.</summary>
        private static MapImage Grey(int width, int height, Func<float, float, byte> level)
        {
            byte[] pixels = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    byte v = level(-180 + (x + 0.5f) * 360f / width, 90 - (y + 0.5f) * 180f / height);
                    int i = 4 * (y * width + x);
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = v;
                    pixels[i + 3] = 255;
                }
            return new MapImage(width, height, pixels, Projections.PlateCarree);
        }

        /// <summary>White in the western hemisphere, black in the eastern.</summary>
        private static readonly MapImage WestWhite = Grey(16, 8, (longitude, _) => longitude < 0 ? (byte)255 : (byte)0);

        private sealed class Recorder : IProgress<GenerationProgress>
        {
            public List<GenerationProgress> Steps { get; } = new();
            public void Report(GenerationProgress value) => Steps.Add(value);
        }

        [TestMethod]
        public void FromSeed_TheSameSeed_MakesTheSameWorld()
        {
            GeneratedWorld first = WorldGenerator.FromSeed(Quick, Small), second = WorldGenerator.FromSeed(Quick, Small);
            CollectionAssert.AreEqual(first.Mesh.GetElevations(), second.Mesh.GetElevations());
            CollectionAssert.AreNotEqual(first.Mesh.GetElevations(), WorldGenerator.FromSeed(Quick with { Seed = 8 }, Small).Mesh.GetElevations());
        }

        [TestMethod]
        public void FromSeed_HasHeightsBetweenTheVertices_AndEveryLayerAsATexture()
        {
            GeneratedWorld world = WorldGenerator.FromSeed(Quick, Small);
            Assert.IsNotNull(world.Procedural);
            Assert.IsNotNull(world.Elevation);
            Assert.AreEqual(world.Procedural.Maps.Width, world.HeightDetail);
            Assert.AreEqual(8f, world.HeightRange);
            CollectionAssert.Contains(world.Layers.ToList(), MapLayer.Terrain);
            foreach (MapLayer layer in world.Layers)
            {
                var texture = world.Texture(layer).Value;
                Assert.AreEqual(world.Procedural.Maps.Width, texture.Width);
                Assert.AreEqual(4 * texture.Width * texture.Height, texture.Pixels.Length);
            }
            float[] elevations = world.Mesh.GetElevations();
            Assert.IsTrue(elevations.Any(h => h > 0) && elevations.Any(h => h < 0), "Land and sea.");
            Assert.IsTrue(elevations.All(h => h <= 5.001f && h >= -8.001f), "Within the highest and deepest.");
            ushort[] grid = world.SampleHeights(32, 16);
            Assert.HasCount(32 * 16, grid);
        }

        [TestMethod]
        public void FromSeed_WithoutBaking_HasNoTexturesOrHeightsBetweenVertices()
        {
            GeneratedWorld world = WorldGenerator.FromSeed(Quick with { Bake = false }, Small);
            Assert.IsNull(world.Elevation);
            Assert.IsEmpty(world.Layers);
            Assert.IsNull(world.Texture(MapLayer.Terrain));
            Assert.IsNull(world.SampleHeights(8, 4));
        }

        [TestMethod]
        public void FromSeed_ReportsEachStage()
        {
            Recorder progress = new();
            WorldGenerator.FromSeed(Quick, Small, progress);
            Assert.IsGreaterThan(3, progress.Steps.Count);
            Assert.IsTrue(progress.Steps.Zip(progress.Steps.Skip(1)).All(p => p.First.Fraction <= p.Second.Fraction), "In order.");
        }

        [TestMethod]
        public void FromSeed_OnTheLatitudeLongitudeGrid_IsRefused()
            => Assert.ThrowsExactly<ArgumentException>(() => WorldGenerator.FromSeed(Quick, Small with { Geometry = Geometry.Projection }));

        [TestMethod]
        public void Cancelled_FromSeedAndFromMaps_Stop()
        {
            using CancellationTokenSource cancel = new();
            cancel.Cancel();
            Assert.Throws<OperationCanceledException>(() => WorldGenerator.FromSeed(Quick, Small, cancellationToken: cancel.Token));
            Assert.Throws<OperationCanceledException>(() => WorldGenerator.FromMaps(new WorldMaps(WestWhite), Small, cancellationToken: cancel.Token));
        }

        /// <summary>Cancels when a stage whose name starts with its text begins.</summary>
        private sealed class CancelAt(string stage, CancellationTokenSource cancel) : IProgress<GenerationProgress>
        {
            public List<string> Stages { get; } = new();
            public void Report(GenerationProgress value)
            {
                Stages.Add(value.Stage);
                if (value.Stage.StartsWith(stage, StringComparison.Ordinal))
                    cancel.Cancel();
            }
        }

        [TestMethod]
        [DataRow("Tectonic plates")]
        [DataRow("Climate")]
        [DataRow("Erosion")]
        [DataRow("Baking")]
        public void CancelledDuringAStage_FromSeed_StopsBeforeTheNext(string stage)
        {
            using CancellationTokenSource cancel = new();
            CancelAt progress = new(stage, cancel);

            Assert.Throws<OperationCanceledException>(() => WorldGenerator.FromSeed(Quick, Small, progress, cancel.Token));

            Assert.IsTrue(progress.Stages[^1].StartsWith(stage, StringComparison.Ordinal), $"nothing started after it, but {progress.Stages[^1]} did");
        }

        [TestMethod]
        public void FromMaps_BrightTopography_IsHigh()
        {
            GeneratedWorld world = WorldGenerator.FromMaps(new WorldMaps(WestWhite), Small);
            Assert.AreEqual(5f, world.Elevation(-90, 0), 1e-4f);
            Assert.AreEqual(0f, world.Elevation(90, 0), 1e-4f);
            float[] elevations = world.Mesh.GetElevations();
            Assert.AreEqual(5f, elevations.Max(), 1e-4f);
            Assert.AreEqual(0f, elevations.Min(), 1e-4f);
            Assert.AreEqual(16, world.HeightDetail);
            Assert.IsNull(world.Procedural);
        }

        [TestMethod]
        public void FromMaps_DarkTopography_IsHigh_WhenSaid()
        {
            GeneratedWorld world = WorldGenerator.FromMaps(new WorldMaps(WestWhite) { IsTopographyBrightHigh = false }, Small);
            Assert.AreEqual(0f, world.Elevation(-90, 0), 1e-4f);
            Assert.AreEqual(5f, world.Elevation(90, 0), 1e-4f);
        }

        [TestMethod]
        public void FromMaps_Bathymetry_LowersTheSeaFloor()
        {
            MapImage black = Grey(8, 4, (_, _) => 0);
            GeneratedWorld deep = WorldGenerator.FromMaps(new WorldMaps(black, WestWhite) { IsBathymetryBrightDeep = true }, Small);
            Assert.AreEqual(-8f, deep.Elevation(-90, 0), 1e-4f);
            Assert.AreEqual(0f, deep.Elevation(90, 0), 1e-4f);
            // By default dark is deep, and the topography here is black, which is sea level.
            GeneratedWorld shallow = WorldGenerator.FromMaps(new WorldMaps(black, WestWhite), Small);
            Assert.AreEqual(0f, shallow.Elevation(-90, 0), 1e-4f);
            Assert.AreEqual(-8f, shallow.Elevation(90, 0), 1e-4f);
        }

        [TestMethod]
        public void FromMaps_TheVegetationMap_ColoursTheWorld_AndIsItsTexture()
        {
            GeneratedWorld plain = WorldGenerator.FromMaps(new WorldMaps(WestWhite), Small);
            Assert.IsEmpty(plain.Layers);
            Assert.IsNull(plain.Texture());
            Assert.IsTrue(plain.Mesh.GetColorBuffer().All(c => c == 1f), "White without a vegetation map.");

            GeneratedWorld coloured = WorldGenerator.FromMaps(new WorldMaps(WestWhite, Vegetation: WestWhite), Small);
            CollectionAssert.AreEqual(new[] { MapLayer.Terrain }, coloured.Layers.ToArray());
            var texture = coloured.Texture(MapLayer.Terrain, 8).Value;
            Assert.AreEqual(8, texture.Width);
            Assert.IsTrue(coloured.Mesh.GetColorBuffer().Any(c => c < 1f), "Dark where the map is.");
            Assert.IsEmpty(coloured.Legend(MapLayer.Terrain));
        }

        [TestMethod]
        public void FromMaps_ReportsSampling()
        {
            Recorder progress = new();
            WorldGenerator.FromMaps(new WorldMaps(WestWhite), Small, progress);
            Assert.AreEqual("Sampling the maps", progress.Steps.Single().Stage);
        }

        [TestMethod]
        public void FromMaps_WithoutTopography_IsRefused()
            => Assert.ThrowsExactly<ArgumentException>(() => WorldGenerator.FromMaps(new WorldMaps(null, WestWhite), Small));

        [TestMethod]
        public void Generate_FollowsTheSetup()
        {
            WorldSetup procedural = new() { Geometry = Geometry.Octahedron, Resolution = 4, Procedural = Quick };
            Assert.IsNotNull(WorldGenerator.Generate(procedural).Procedural);

            WorldSetup fromMaps = new() { Geometry = Geometry.Cube, Resolution = 4, Highest = 3, IsTopographyBrightHigh = false };
            Assert.ThrowsExactly<ArgumentException>(() => WorldGenerator.Generate(fromMaps), "No topography map is named.");
            GeneratedWorld world = WorldGenerator.Generate(fromMaps, new WorldMaps(WestWhite));
            Assert.AreEqual(3f, world.Elevation(90, 0), 1e-4f);
            Assert.AreEqual(Geometry.Cube, world.Options.Geometry);
        }

        /// <summary>Writes a map as a 16-bit grey PNG, its grey given by longitude and latitude.</summary>
        private static void WriteGrey(string path, int width, int height, Func<float, float, ushort> level)
        {
            ushort[] values = new ushort[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    values[y * width + x] = level(-180 + (x + 0.5f) * 360f / width, 90 - (y + 0.5f) * 180f / height);
            using FileStream file = File.Create(path);
            PngWriter.WriteGrey16(file, values, width, height);
        }

        [TestMethod]
        public void Generate_ReadsTheMapsTheSetupNames()
        {
            string folder = Path.Combine(Path.GetTempPath(), "WorldGeneratorTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string topography = Path.Combine(folder, "topography.png");
                WriteGrey(topography, 16, 8, (longitude, _) => longitude < 0 ? (ushort)65535 : (ushort)0);
                // The bathymetry in eight 90° tiles, each its own grey: tile A1 (north-west) is the deepest.
                string[] tiles = MapTiles.Names.Select(name => Path.Combine(folder, $"bathymetry {name}.png")).ToArray();
                for (int i = 0; i < tiles.Length; i++)
                {
                    ushort level = i == 0 ? (ushort)65535 : (ushort)0;
                    WriteGrey(tiles[i], 4, 4, (_, _) => level);
                }
                WorldSetup setup = new()
                {
                    Geometry = Geometry.Octahedron, Resolution = 4, Highest = 5, Deepest = 8,
                    TopographyPath = topography, IsBathymetrySplit = true, BathymetryTiles = tiles, IsBathymetryBrightDeep = true,
                };

                GeneratedWorld world = WorldGenerator.Generate(setup);
                Assert.AreEqual(5f, world.Elevation(-90, -45), 1e-3f);
                Assert.AreEqual(0f, world.Elevation(90, -45), 1e-3f);
                Assert.AreEqual(5f - 8f, world.Elevation(-135, 45), 1e-3f, "Tile A1 is deep.");
                Assert.IsInstanceOfType<TiledMap>(WorldMaps.Load(setup).Bathymetry);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
