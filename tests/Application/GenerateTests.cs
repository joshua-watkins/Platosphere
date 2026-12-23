using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;
using Platosphere.Core.Model.World;
using Platosphere.Rendering;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    /// <summary>Generate and Export, with maps decoded in memory (decoding files needs the UI thread) and WARP rendering.</summary>
    [TestClass]
    public class GenerateTests : FileTests
    {
        /// <summary>A 4 × 2 map, every pixel the same BGR colour.</summary>
        private static MapImage Flat(byte b, byte g, byte r)
        {
            byte[] pixels = new byte[4 * 2 * 4];
            for (int i = 0; i < pixels.Length; i += 4)
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (b, g, r, 255);
            return new MapImage(4, 2, pixels, Projections.PlateCarree);
        }

        private static WorldTab TabWithTopography(Geometry geometry, int resolution)
        {
            WorldTab tab = new WorldTab(geometry) { Resolution = resolution };
            tab.TopographyPicker.UseMap(Flat(128, 128, 128), null);
            return tab;
        }

        [TestMethod]
        public void LoadingTopographyEnablesGenerate()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            List<string> changed = new List<string>();
            tab.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);
            int canExecuteChanges = 0;
            tab.GenerateWorld.CanExecuteChanged += (sender, e) => canExecuteChanges++;

            tab.TopographyPicker.UseMap(Flat(0, 0, 0), null);

            Assert.IsTrue(tab.IsTopographyLoaded);
            Assert.IsTrue(tab.GenerateWorld.CanExecute(null));
            CollectionAssert.Contains(changed, nameof(WorldTab.IsTopographyLoaded));
            Assert.AreEqual(1, canExecuteChanges);
        }

        [TestMethod]
        public void GenerateIsDisabledForSizesThatCantBeBuilt()
        {
            WorldTab tab = TabWithTopography(Geometry.Dodecahedron, 12);
            Assert.IsFalse(tab.GenerateWorld.CanExecute(null));

            int canExecuteChanges = 0;
            tab.GenerateWorld.CanExecuteChanged += (sender, e) => canExecuteChanges++;
            tab.Resolution = 11;
            Assert.IsTrue(tab.GenerateWorld.CanExecute(null));
            Assert.AreEqual(1, canExecuteChanges);
        }

        [TestMethod]
        public async Task Generate_BuildsTheWorldAndGivesTheRendererItsMesh()
        {
            WorldTab tab = TabWithTopography(Geometry.Icosahedron, 3);
            tab.VegetationPicker.UseMap(Flat(0, 255, 0), null);
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            List<bool> generating = new List<bool>();
            tab.PropertyChanged += (sender, e) => { if (e.PropertyName == nameof(WorldTab.IsGenerating)) generating.Add(tab.IsGenerating); };

            await tab.GenerateWorld.ExecuteAsync(renderer);

            CollectionAssert.AreEqual(new[] { true, false }, generating, "the progress bar shows only while generating");
            Assert.IsNotNull(tab.GeneratedWorld);
            Assert.AreEqual(Geometry.Icosahedron, tab.GeneratedWorld.Geometry);
            (long vertices, long triangles) = World.MeshSize(Geometry.Icosahedron, 3);
            Assert.AreEqual(vertices, renderer.Mesh.VertexCount);
            Assert.AreEqual(triangles * 3, renderer.Mesh.IndexCount);
            Assert.AreEqual(ReferenceEllipsoids.WGS84.Axes, tab.GeneratedWorld.Geoid);
            Assert.AreEqual(renderer.Camera.MaxRadius, renderer.Camera.Radius, "the camera starts fully zoomed out");
            Assert.AreEqual(30000f, renderer.Camera.MaxRadius, 100f, "about 30,000 km for an Earth-sized world");

            // No bathymetry map: sea level. Vegetation green everywhere.
            float[] colours = tab.GeneratedWorld.GetColorBuffer();
            Assert.IsTrue(Enumerable.Range(0, colours.Length / 3).All(i => colours[3 * i] == 0 && colours[3 * i + 1] == 1 && colours[3 * i + 2] == 0));
        }

        [TestMethod]
        [DataRow(true, 6378.137f + 8.848f)]
        [DataRow(false, 6378.137f)]
        public async Task Generate_ReadsTopographyBrightAsHigh_OrReversed(bool brightIsHigh, float equatorialRadius)
        {
            WorldTab tab = new WorldTab(Geometry.Octahedron) { Resolution = 2, IsTopographyBrightHigh = brightIsHigh };
            Assert.IsTrue(new WorldTab(Geometry.Octahedron).IsTopographyBrightHigh, "bright is high unless changed");
            tab.TopographyPicker.UseMap(Flat(255, 255, 255), null); // White: the highest ground, or sea level reversed.
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);

            await tab.GenerateWorld.ExecuteAsync(renderer);

            float[] vertices = tab.GeneratedWorld.GetVertexBuffer();
            float widest = Enumerable.Range(0, vertices.Length / 3).Max(i => System.MathF.Sqrt(vertices[3 * i] * vertices[3 * i] + vertices[3 * i + 1] * vertices[3 * i + 1]));
            Assert.AreEqual(equatorialRadius, widest, 0.01f);
        }

        [TestMethod]
        public void Ellipsoid_APresetSetsTheAxesAndHeights_AndOnlyCustomAxesCanBeTyped()
        {
            WorldTab tab = new WorldTab(Geometry.Octahedron);
            Assert.AreEqual("WGS84", tab.EllipsoidName);
            Assert.IsFalse(tab.IsCustomEllipsoid);

            tab.EllipsoidName = "Mars";
            Assert.AreEqual(3376.2f, tab.AxisC);
            Assert.AreEqual(21.9f, tab.Highest);
            tab.AxisA = 1; // Not Custom: the preset's axes stay.
            Assert.AreEqual(3396.19f, tab.AxisA);

            tab.EllipsoidName = "Custom";
            Assert.IsTrue(tab.IsCustomEllipsoid);
            Assert.AreEqual(3396.19f, tab.AxisA, "Custom starts from the shape it was");
            tab.AxisA = 4000;
            tab.AxisB = 0; // Invalid: ignored.
            Assert.AreEqual(Geoid.FromAxes(4000, 3396.19f, 3376.2f), tab.Axes);
            tab.Highest = 0; // Invalid: the map would have no range.
            Assert.AreEqual(21.9f, tab.Highest);

            tab.EllipsoidName = "Pluto"; // Not a choice: ignored.
            Assert.AreEqual("Custom", tab.EllipsoidName);
        }

        [TestMethod]
        public async Task Generate_BuildsOnTheChosenEllipsoid_WithItsHeights()
        {
            WorldTab tab = new WorldTab(Geometry.Octahedron) { Resolution = 2, EllipsoidName = "Moon", Highest = 2 };
            tab.TopographyPicker.UseMap(Flat(255, 255, 255), null); // White: the highest ground everywhere.
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);

            await tab.GenerateWorld.ExecuteAsync(renderer);

            Assert.AreEqual(Geoid.FromAxes(1737.4f, 1737.4f, 1737.4f), tab.GeneratedWorld.Geoid);
            float[] vertices = tab.GeneratedWorld.GetVertexBuffer();
            for (int i = 0; i < vertices.Length; i += 3)
                Assert.AreEqual(1737.4f + 2, System.MathF.Sqrt(vertices[i] * vertices[i] + vertices[i + 1] * vertices[i + 1] + vertices[i + 2] * vertices[i + 2]), 0.01f);
        }

        [TestMethod]
        public async Task Generate_UsesTheSettingsAtTheMomentItStarted()
        {
            WorldTab tab = TabWithTopography(Geometry.Tetrahedron, 2);
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);

            Task generating = tab.GenerateWorld.ExecuteAsync(renderer);
            tab.Geometry = Geometry.Cube; // Changed in the UI while it runs.
            tab.Resolution = 4;
            await generating;

            Assert.AreEqual(Geometry.Tetrahedron, tab.GeneratedWorld.Geometry);
            Assert.AreEqual(World.MeshSize(Geometry.Tetrahedron, 2).Vertices, renderer.Mesh.VertexCount);
        }

        [TestMethod]
        public async Task Textured_DrawsTheVegetationMapAsATexture_AndTogglingRedrawsWithoutGenerating()
        {
            WorldTab tab = TabWithTopography(Geometry.Icosahedron, 3);
            tab.VegetationPicker.UseMap(Flat(0, 255, 0), null);
            tab.IsTextured = true;
            await tab.Redrawing; // Nothing generated yet: nothing to redraw.
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);

            await tab.GenerateWorld.ExecuteAsync(renderer);

            Assert.AreEqual(MeshType.Textured, renderer.Mesh.Type);
            Assert.IsGreaterThan(World.MeshSize(Geometry.Icosahedron, 3).Vertices, (long)renderer.Mesh.VertexCount, "plus the seam and pole copies");
            World world = tab.GeneratedWorld;

            List<bool> generating = new List<bool>();
            tab.PropertyChanged += (sender, e) => { if (e.PropertyName == nameof(WorldTab.IsGenerating)) generating.Add(tab.IsGenerating); };
            tab.IsTextured = false;
            await tab.Redrawing;

            Assert.AreEqual(MeshType.Colored, renderer.Mesh.Type);
            Assert.AreSame(world, tab.GeneratedWorld, "the same world, drawn another way");
            CollectionAssert.AreEqual(new[] { true, false }, generating, "the progress bar shows while it redraws");

            tab.IsTextured = true;
            await tab.Redrawing;
            Assert.AreEqual(MeshType.Textured, renderer.Mesh.Type);
        }

        [TestMethod]
        public async Task Textured_WithoutAVegetationMap_DrawsVertexColours()
        {
            WorldTab tab = TabWithTopography(Geometry.Octahedron, 2);
            tab.IsTextured = true;
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);

            await tab.GenerateWorld.ExecuteAsync(renderer);

            Assert.AreEqual(MeshType.Colored, renderer.Mesh.Type);
            Assert.IsFalse(tab.IsVegetationLoaded);
        }

        [TestMethod]
        public async Task Relief_IsOnByDefault_FromTheTopographyAndBathymetry()
        {
            WorldTab tab = TabWithTopography(Geometry.Icosahedron, 2);
            tab.IsBathymetryBrightDeep = true;
            byte[] pixels = new byte[16 * 8 * 4];
            tab.BathymetryPicker.UseMap(new MapImage(16, 8, pixels, Projections.PlateCarree), null);
            Assert.IsTrue(tab.IsReliefShaded);
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);

            await tab.GenerateWorld.ExecuteAsync(renderer);

            Relief relief = renderer.Mesh.Relief;
            Assert.IsNotNull(relief);
            Assert.AreEqual((16, 8), (relief.Width, relief.Height), "as detailed as the more detailed map");
            Assert.AreEqual((-8f, 8.848f), (relief.Minimum, relief.Maximum), "from the deepest to the highest a world can be");
            Assert.AreEqual(new System.Numerics.Vector3(ReferenceEllipsoids.WGS84.Axes.A, ReferenceEllipsoids.WGS84.Axes.B, ReferenceEllipsoids.WGS84.Axes.C), relief.Radii);
            // Grey topography (half of 8.848 km) and black bathymetry (bright is deep, so sea level).
            ushort expected = (ushort)System.MathF.Round((8.848f / 2 * 128 / 127.5f + 8) / 16.848f * 65535);
            Assert.AreEqual(expected, relief.Heights[0], 2.0);
        }

        [TestMethod]
        public async Task Relief_TogglingRedrawsWithoutGenerating_AndSamplesTheHeightsOnce()
        {
            WorldTab tab = TabWithTopography(Geometry.Icosahedron, 2);
            tab.IsReliefShaded = false;
            await tab.Redrawing; // Nothing generated yet: nothing to redraw.
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);

            await tab.GenerateWorld.ExecuteAsync(renderer);
            Assert.IsNull(renderer.Mesh.Relief);
            World world = tab.GeneratedWorld;

            tab.IsReliefShaded = true;
            await tab.Redrawing;
            Relief relief = renderer.Mesh.Relief;
            Assert.IsNotNull(relief);
            Assert.AreSame(world, tab.GeneratedWorld, "the same world, drawn another way");

            tab.IsReliefShaded = false;
            await tab.Redrawing;
            Assert.IsNull(renderer.Mesh.Relief);

            tab.IsTextured = true; // No vegetation map, so still vertex colours.
            tab.IsReliefShaded = true;
            await tab.Redrawing;
            Assert.AreSame(relief, renderer.Mesh.Relief, "sampled once per world");
        }

        [TestMethod]
        public void ReliefExaggeration_StartsAt10_WithinItsRange()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            Assert.AreEqual(10f, tab.ReliefExaggeration);
            Assert.AreEqual((1f, 50f), (tab.MinimumReliefExaggeration, tab.MaximumReliefExaggeration));

            tab.ReliefExaggeration = 0;
            Assert.AreEqual(1f, tab.ReliefExaggeration);
            tab.ReliefExaggeration = 500;
            Assert.AreEqual(50f, tab.ReliefExaggeration);
        }

        [TestMethod]
        public void LoadingVegetation_IsReported_SoTheTextureOptionCanBeEnabled()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            List<string> changed = new List<string>();
            tab.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);

            tab.VegetationPicker.UseMap(Flat(0, 255, 0), null);

            CollectionAssert.Contains(changed, nameof(WorldTab.IsVegetationLoaded));
        }

        [TestMethod]
        public async Task Export_WritesTheGeneratedWorld()
        {
            WorldTab tab = TabWithTopography(Geometry.Octahedron, 2);
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            await tab.GenerateWorld.ExecuteAsync(renderer);

            await tab.ExportObjAsync(PathOf("world.obj"));

            string[] lines = File.ReadAllLines(PathOf("world.obj"));
            Assert.AreEqual(World.MeshSize(Geometry.Octahedron, 2).Vertices, lines.Count(l => l.StartsWith("v ", System.StringComparison.Ordinal)));
            Assert.AreEqual(World.MeshSize(Geometry.Octahedron, 2).Triangles, lines.Count(l => l.StartsWith("f ", System.StringComparison.Ordinal)));
        }

        [TestMethod]
        [DataRow(ExportFormat.Glb, new[] { "world.glb" })]
        [DataRow(ExportFormat.Gltf, new[] { "world.gltf", "world.bin", "world.png" })]
        [DataRow(ExportFormat.Obj, new[] { "world.obj" })]
        [DataRow(ExportFormat.Svg, new[] { "world.svg" })]
        [DataRow(ExportFormat.UnrealPng, new[] { "world.png", "world.txt" })]
        [DataRow(ExportFormat.UnrealRaw, new[] { "world.r16", "world.txt" })]
        public async Task ExportAsync_WritesEachFormatsFiles(ExportFormat format, string[] files)
        {
            WorldTab tab = TabWithTopography(Geometry.Octahedron, 2);
            tab.VegetationPicker.UseMap(Flat(0, 255, 0), null); // So glTF has a texture.
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            await tab.GenerateWorld.ExecuteAsync(renderer);
            ExportSettings settings = new ExportSettings { Format = format, HeightmapSize = "1017 × 509" };
            string path = PathOf(files[0]);

            List<string> written = await tab.ExportAsync(settings, path);

            CollectionAssert.AreEquivalent(files.Select(PathOf).ToArray(), written);
            foreach (string file in written)
                Assert.IsGreaterThan(0L, new FileInfo(file).Length, file);
            Assert.AreEqual(format, tab.ExportSettings.Format, "the next export starts from this format");
            if (format == ExportFormat.UnrealRaw)
                Assert.AreEqual(1017L * 509 * 2, new FileInfo(path).Length);
            if (format == ExportFormat.Gltf)
                StringAssert.Contains(File.ReadAllText(path), "\"uri\": \"world.bin\"");
        }

        /// <summary>A PNG's width, height and colour type (2 RGB, 6 RGBA), from its header.</summary>
        private static (int Width, int Height, int ColourType) PngHeader(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            return (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(System.MemoryExtensions.AsSpan(data, 16)),
                System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(System.MemoryExtensions.AsSpan(data, 20)), data[25]);
        }

        [TestMethod]
        [DataRow(false, 2)]
        [DataRow(true, 6)]
        public async Task ExportAsync_Image_DrawsTheViewAtTheChosenSize(bool transparent, int colourType)
        {
            WorldTab tab = TabWithTopography(Geometry.Octahedron, 2);
            tab.ViewBackground = new Vortice.Mathematics.Color4(0, 0, 1, 1);
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            tab.Camera = renderer.Camera;
            tab.Renderer = renderer;
            await tab.GenerateWorld.ExecuteAsync(renderer);
            ExportSettings settings = new ExportSettings { Format = ExportFormat.Image, ImageWidth = 120, ImageHeight = 80, IsTransparent = transparent };

            List<string> written = await tab.ExportAsync(settings, PathOf("world.png"));

            CollectionAssert.AreEqual(new[] { PathOf("world.png") }, written);
            Assert.AreEqual((120, 80, colourType), PngHeader(PathOf("world.png")));
            MapImage image = Core.Model.Import.PngReader.Read(PathOf("world.png"), greyscale: false);
            // The corner is the background: the view's blue, or nothing (transparent black, with RGBA above). The
            // middle is the world, white without a vegetation map: it has red, which neither background has.
            Assert.AreEqual(transparent ? 0 : 1, image.GetChannel(-179.9f, 89.9f, Map.Blue), 1e-6f);
            Assert.AreEqual(0, image.GetChannel(-179.9f, 89.9f, Map.Red), 1e-6f);
            Assert.IsGreaterThan(0.2f, image.GetChannel(0, 0, Map.Red), "the world, not the background");
            Assert.AreEqual(ExportFormat.Image, tab.ExportSettings.Format);
        }

        [TestMethod]
        public void ExportSettings_ImageSize_StaysInRange()
        {
            ExportSettings settings = new ExportSettings { ImageWidth = 1, ImageHeight = 100000 };
            Assert.AreEqual((ExportSettings.MinImageSide, ExportSettings.MaxImageSide), settings.ImageSize);
            settings.ImageWidth = double.NaN; // An empty box.
            Assert.AreEqual(ExportSettings.MinImageSide, settings.ImageSize.Width);
            settings.ImageWidth = 640.4;
            Assert.AreEqual(640, settings.ImageSize.Width);
            Assert.AreEqual(("PNG image", ".png"), new ExportSettings { Format = ExportFormat.Image }.FileType);
        }

        [TestMethod]
        public async Task Main_Export_AsksForTheFormat_ThenWhere()
        {
            Main main = new Main();
            WorldTab tab = TabWithTopography(Geometry.Cube, 1);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            await tab.GenerateWorld.ExecuteAsync(renderer);
            List<string> asked = new List<string>();
            main.AskExportSettings = worldTab => { asked.Add("settings"); worldTab.ExportSettings.Format = ExportFormat.Svg; return Task.FromResult(true); };
            main.PickExportPath = worldTab => { asked.Add("path " + worldTab.ExportSettings.FileType.Extension); return Task.FromResult(PathOf("map.svg")); };

            await main.ExportTab.ExecuteAsync(null);

            CollectionAssert.AreEqual(new[] { "settings", "path .svg" }, asked);
            Assert.IsTrue(File.Exists(PathOf("map.svg")));

            main.AskExportSettings = worldTab => Task.FromResult(false); // Cancelled: no file dialog.
            main.PickExportPath = worldTab => throw new AssertFailedException("not asked");
            await main.ExportTab.ExecuteAsync(null);
        }

        [TestMethod]
        public async Task Main_ExportBecomesAvailableOnceTheActiveTabHasGenerated()
        {
            Main main = new Main();
            WorldTab tab = TabWithTopography(Geometry.Cube, 1);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            Assert.IsFalse(main.ExportTab.CanExecute(null));

            int changes = 0;
            main.ExportTab.CanExecuteChanged += (sender, e) => changes++;
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            await tab.GenerateWorld.ExecuteAsync(renderer);

            Assert.IsTrue(main.ExportTab.CanExecute(null));
            Assert.IsGreaterThanOrEqualTo(1, changes);
        }

        /// <summary>A blank map of the given width (and half the height), to give automatic resolution its detail.</summary>
        private static MapImage Blank(int width)
            => new MapImage(width, width / 2, new byte[width * (width / 2) * 4], Projections.PlateCarree);

        [TestMethod]
        public void AutoResolution_FollowsTheMostDetailedMap()
        {
            WorldTab tab = new WorldTab(Geometry.Icosahedron) { Resolution = 4 };
            tab.IsAutoResolution = true;
            Assert.AreEqual(4, tab.Resolution, "no maps yet: left as it was");
            Assert.IsFalse(tab.IsManualResolution);

            tab.TopographyPicker.UseMap(Blank(1024), null);
            Assert.AreEqual(World.AutoResolution(Geometry.Icosahedron, 1024), tab.Resolution);
            Assert.AreEqual(7, tab.Resolution);

            tab.VegetationPicker.UseMap(Blank(4096), null); // More colour detail: a finer mesh shows it.
            Assert.AreEqual(World.AutoResolution(Geometry.Icosahedron, 4096), tab.Resolution);

            tab.BathymetryPicker.UseMap(Blank(256), null); // Less detailed than the others: no change.
            Assert.AreEqual(World.AutoResolution(Geometry.Icosahedron, 4096), tab.Resolution);

            tab.Geometry = Geometry.Tetrahedron; // A level is fewer triangles on a tetrahedron, so it may need another.
            Assert.AreEqual(World.AutoResolution(Geometry.Tetrahedron, 4096), tab.Resolution);
        }

        [TestMethod]
        public void AutoResolution_AppliesWhenTurnedOn_AndTurningItOffKeepsTheLevel()
        {
            WorldTab tab = new WorldTab(Geometry.Cube) { Resolution = 3 };
            tab.TopographyPicker.UseMap(Blank(1024), null);
            Assert.AreEqual(3, tab.Resolution, "manual: maps don't change it");

            List<string> changed = new List<string>();
            tab.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);
            tab.IsAutoResolution = true;
            int auto = World.AutoResolution(Geometry.Cube, 1024);
            Assert.AreEqual(auto, tab.Resolution);
            CollectionAssert.IsSubsetOf(new[] { nameof(WorldTab.IsAutoResolution), nameof(WorldTab.IsManualResolution), nameof(WorldTab.Resolution) }, changed);

            tab.IsAutoResolution = false;
            Assert.AreEqual(auto, tab.Resolution);
            tab.VegetationPicker.UseMap(Blank(4096), null);
            Assert.AreEqual(auto, tab.Resolution, "manual again");

            changed.Clear();
            tab.IsAutoResolution = false;
            Assert.IsEmpty(changed, "setting the same value reports nothing");
        }

        [TestMethod]
        public void SavedSetupRecordsTheMapsFile()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            tab.BathymetryPicker.UseMap(Flat(0, 0, 0), PathOf("deep.png"));

            Assert.AreEqual(PathOf("deep.png"), tab.ToSetup().BathymetryPath);
            Assert.IsTrue(tab.IsBathymetryLoaded);
            Assert.IsFalse(tab.IsVegetationLoaded);
        }
    }
}
