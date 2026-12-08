using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model;
using PlateCarree.Model.Procedural;
using PlateCarree.Model.World;
using PlateCarree.Rendering;
using PlateCarree.ViewModel;

namespace PlateCarree.ViewModelTests
{
    /// <summary>A procedural world's tab: its settings, generating it, and what it saves and exports.</summary>
    [TestClass]
    public class ProceduralTabTests : FileTests
    {
        private static WorldTab NewProcedural(ProceduralSettings settings = null, int resolution = 3)
            => new WorldTab(Geometry.Octahedron, settings ?? new ProceduralSettings { Seed = 4, ErosionPasses = 3 }) { Resolution = resolution };

        [TestMethod]
        public void FromTheStartPanel_AProceduralWorldIsReadyToGenerate()
        {
            Main main = new Main();

            main.Home.NewProcedural.Execute();

            WorldTab tab = (WorldTab)main.OpenTabs.Single();
            Assert.IsTrue(tab.IsProcedural);
            Assert.IsFalse(tab.IsFromMaps);
            Assert.AreEqual(Geometry.Octahedron, tab.Geometry);
            Assert.AreEqual(WorldTab.EarthTilt, tab.Tilt, "a climate needs seasons");
            Assert.AreEqual(WorldTab.ProceduralResolution, tab.Resolution);
            Assert.IsTrue(tab.GenerateWorld.CanExecute(null), "no maps needed");
            Assert.IsFalse(tab.IsDirty);
            Assert.IsTrue(tab.RunsNoise && tab.RunsPlates && tab.RunsClimate && tab.RunsErosion && tab.RunsBake, "every stage runs to start with");
        }

        [TestMethod]
        public void TheBaseList_LeavesOutTheGrid()
        {
            WorldTab tab = NewProcedural();
            CollectionAssert.AreEqual(new[] { "Tetrahedron", "Stacked tetrahedron", "Cube", "Octahedron", "Dodecahedron", "Icosahedron" }, tab.BaseGeometries);

            tab.GeometryName = "Latitude-longitude grid";
            Assert.AreEqual(Geometry.Octahedron, tab.Geometry, "ignored");
            Assert.AreEqual(Geometry.Octahedron, new WorldTab(Geometry.Projection, new ProceduralSettings()).Geometry, "put on the default solid");
            Assert.IsNull(new WorldTab(Geometry.Cube).Procedural, "a world from maps");
        }

        [TestMethod]
        public void Settings_AreKeptInRange_AndChangeTheWorld()
        {
            WorldTab tab = NewProcedural();
            List<string> changed = new List<string>();
            tab.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);

            tab.LandSharePercent = 200;
            tab.PlateCount = 1;
            tab.Roughness = double.NaN; // An empty box.
            tab.ErosionPasses = -5;
            tab.RunsClimate = false;

            Assert.AreEqual(ProceduralSettings.MaxLandShare, tab.Procedural.LandShare);
            Assert.AreEqual(95, tab.LandSharePercent);
            Assert.AreEqual(ProceduralSettings.MinPlates, tab.PlateCount);
            Assert.AreEqual(0.5, tab.Roughness);
            Assert.AreEqual(0, tab.ErosionPasses);
            Assert.IsFalse(tab.Procedural.Climate);
            Assert.IsTrue(tab.IsDirty);
            CollectionAssert.Contains(changed, nameof(WorldTab.RunsClimate));
        }

        [TestMethod]
        public void RandomSeed_ChoosesANewSeed_AndUndoPutsItBack()
        {
            DateTime time = new DateTime(2026, 1, 1);
            WorldTab tab = NewProcedural();
            tab.Now = () => time;
            int seed = tab.Seed;

            tab.RandomSeed.Execute();
            if (tab.Seed == seed)
                tab.RandomSeed.Execute(); // One chance in four billion.
            Assert.AreNotEqual(seed, tab.Seed);

            time += TimeSpan.FromSeconds(2);
            tab.RunsBake = false;
            tab.Undo.Execute();
            Assert.IsTrue(tab.RunsBake);
            tab.Undo.Execute();
            Assert.AreEqual(seed, tab.Seed);
            Assert.IsFalse(tab.IsDirty);
        }

        [TestMethod]
        public void WithoutBaking_ThereIsNoTextureOrRelief()
        {
            WorldTab tab = NewProcedural();
            Assert.IsTrue(tab.CanShowTexture && tab.CanShadeRelief);

            tab.RunsBake = false;

            Assert.IsFalse(tab.CanShowTexture);
            Assert.IsFalse(tab.CanShadeRelief);
            Assert.IsTrue(new WorldTab(Geometry.Cube).CanShadeRelief, "from maps, relief comes from the maps");
        }

        [TestMethod]
        public async Task SavingAndOpening_KeepsTheSettings()
        {
            WorldTab tab = NewProcedural(new ProceduralSettings { Seed = 77, LandShare = 0.4f, PlateCount = 9, Erosion = false });
            await tab.SaveAsync(PathOf("made.xtw"));

            (WorldTab opened, List<string> problems) = await WorldTab.OpenAsync(PathOf("made.xtw"));

            Assert.IsEmpty(problems);
            Assert.AreEqual(tab.Procedural, opened.Procedural);
            Assert.AreEqual(tab.Tilt, opened.Tilt);
            Assert.IsFalse(opened.IsDirty);
        }

        [TestMethod]
        public async Task Generate_MakesLandAndSea()
        {
            WorldTab tab = NewProcedural();
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);

            await tab.GenerateWorld.ExecuteAsync(renderer);

            float[] elevations = tab.GeneratedWorld.GetElevations();
            Assert.AreEqual(World.MeshSize(Geometry.Octahedron, 3).Vertices, elevations.Length);
            Assert.IsTrue(elevations.Any(h => h > 0) && elevations.Any(h => h < 0));
            Assert.IsNotNull(renderer.Mesh);
        }

        [TestMethod]
        public async Task TheMapLayer_ChangesTheTextureAndTheLegend()
        {
            WorldTab tab = NewProcedural();
            Assert.IsFalse(tab.HasLegend, "nothing generated yet");
            Assert.IsTrue(tab.CanChooseMapLayer, "a new procedural world is shown as a texture");
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            await tab.GenerateWorld.ExecuteAsync(renderer);
            Assert.IsTrue(tab.HasLegend);
            Assert.IsTrue(tab.Legend.Any(item => item.Label.StartsWith("Ocean", StringComparison.Ordinal)), "the terrain's legend names its biomes");
            Mesh terrain = renderer.Mesh;

            tab.MapLayerIndex = tab.MapLayerNames.ToList().IndexOf("Rainfall");
            await tab.Redrawing;

            Assert.AreEqual(MapLayer.Rainfall, tab.MapLayer);
            Assert.AreNotSame(terrain, renderer.Mesh, "redrawn with the rainfall map");
            Assert.IsTrue(tab.Legend.Any(item => item.Label.Contains("mm", StringComparison.Ordinal)));
            Assert.IsTrue(tab.IsDirty, "the layer is saved with the world");

            tab.IsTextured = false;
            Assert.IsFalse(tab.CanChooseMapLayer, "only the texture has layers");
            Assert.IsTrue(tab.Legend.Any(item => item.Label.StartsWith("Ocean", StringComparison.Ordinal)), "a colour per vertex shows the terrain");
            Assert.IsFalse(new WorldTab(Geometry.Cube).CanChooseMapLayer, "a world from maps has its own vegetation map");
        }

        [TestMethod]
        public async Task TheMapLayer_IsSavedWithTheWorld()
        {
            WorldTab tab = NewProcedural();
            tab.MapLayer = MapLayer.Biomes;
            await tab.SaveAsync(PathOf("biomes.xtw"));

            (WorldTab opened, _) = await WorldTab.OpenAsync(PathOf("biomes.xtw"));

            Assert.AreEqual(MapLayer.Biomes, opened.MapLayer);
            Assert.AreEqual((int)MapLayer.Biomes, opened.MapLayerIndex);
            Assert.HasCount(Enum.GetValues<MapLayer>().Length, opened.MapLayerNames);
        }

        [TestMethod]
        public void OnlyAProceduralWorld_OffersToExportMaps()
        {
            string maps = ExportSettings.Formats.Single(f => f.Format == ExportFormat.Maps).Name;
            CollectionAssert.Contains(NewProcedural().ExportSettings.FormatNames, maps);
            ExportSettings fromMaps = new WorldTab(Geometry.Cube).ExportSettings;
            CollectionAssert.DoesNotContain(fromMaps.FormatNames, maps);
            fromMaps.FormatName = maps;
            Assert.AreNotEqual(ExportFormat.Maps, fromMaps.Format, "not offered, so not chosen");
        }

        [TestMethod]
        public async Task ExportMaps_WritesAWorldThatOpensFromMaps()
        {
            WorldTab tab = NewProcedural();
            tab.Name = "Made";
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            await tab.GenerateWorld.ExecuteAsync(renderer);

            List<string> written = await tab.ExportAsync(new ExportSettings(includeMaps: true) { Format = ExportFormat.Maps }, PathOf("baked.xtw"));

            CollectionAssert.AreEquivalent(new[] { "baked.xtw", "baked topography.png", "baked bathymetry.png", "baked vegetation.png" }.Select(PathOf).ToArray(), written);
            using FileStream stream = File.OpenRead(PathOf("baked.xtw"));
            WorldSetup setup = WorldSetup.Load(stream, Folder);
            Assert.IsNull(setup.Procedural);
            Assert.AreEqual("Made", setup.Name);
            Assert.AreEqual(PathOf("baked topography.png"), setup.TopographyPath);
        }

        [TestMethod]
        public async Task WithoutBaking_AHeightmapOrMapsExportSaysWhy()
        {
            WorldTab tab = NewProcedural(new ProceduralSettings { Seed = 2, Erosion = false, Bake = false });
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            await tab.GenerateWorld.ExecuteAsync(renderer);

            foreach (ExportFormat format in new[] { ExportFormat.UnrealPng, ExportFormat.Maps })
            {
                InvalidOperationException e = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
                    () => tab.ExportAsync(new ExportSettings(includeMaps: true) { Format = format }, PathOf("x" + format)));
                StringAssert.Contains(e.Message, "stage e");
            }
            List<string> glb = await tab.ExportAsync(new ExportSettings { Format = ExportFormat.Glb }, PathOf("world.glb"));
            Assert.IsTrue(File.Exists(glb.Single()), "the mesh itself exports without baking");
        }
    }
}
