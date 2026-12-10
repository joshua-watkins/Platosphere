using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;
using Platosphere.Core.Model.World;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class UnsavedChangesTests : FileTests
    {
        private static MapImage Blank() => new MapImage(2, 1, new byte[8], Projections.PlateCarree);

        [TestMethod]
        public void ANewWorld_HasNothingToSave_UntilItChanges()
        {
            WorldTab tab = new WorldTab(Geometry.Icosahedron);
            Assert.IsFalse(tab.IsDirty);

            List<string> changed = new List<string>();
            tab.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);
            tab.Tilt = 23;

            Assert.IsTrue(tab.IsDirty);
            CollectionAssert.Contains(changed, nameof(WorldTab.IsDirty));
        }

        [TestMethod]
        public void ChangingSomethingBack_ClearsIt()
        {
            WorldTab tab = new WorldTab(Geometry.Icosahedron) ;
            tab.Resolution = 9;
            Assert.IsTrue(tab.IsDirty);

            tab.Resolution = 6;

            Assert.IsFalse(tab.IsDirty);
        }

        [TestMethod]
        public void EverySavedSettingCounts()
        {
            void IsAChange(System.Action<WorldTab> change, string what)
            {
                WorldTab tab = new WorldTab(Geometry.Icosahedron);
                change(tab);
                Assert.IsTrue(tab.IsDirty, what);
            }

            IsAChange(tab => tab.Name = "Terra", "name");
            IsAChange(tab => tab.Geometry = Geometry.Cube, "geometry");
            IsAChange(tab => tab.Resolution = 8, "resolution");
            IsAChange(tab => tab.IsAutoResolution = true, "auto resolution");
            IsAChange(tab => tab.Tilt = -10, "tilt");
            IsAChange(tab => tab.IsTopographyBrightHigh = false, "bright is high");
            IsAChange(tab => tab.IsBathymetryBrightDeep = true, "bright is deep");
            IsAChange(tab => tab.EllipsoidName = "Mars", "ellipsoid");
            IsAChange(tab => { tab.EllipsoidName = "Custom"; tab.AxisB = 6000; }, "custom axes");
            IsAChange(tab => tab.Highest = 20, "highest");
            IsAChange(tab => tab.Deepest = 11, "deepest");
            IsAChange(tab => tab.TopographyPicker.UseMap(Blank(), PathOf("topo.png")), "topography map");
            IsAChange(tab => tab.BathymetryPicker.UseMap(Blank(), PathOf("deep.png")), "bathymetry map");
            IsAChange(tab => tab.VegetationPicker.UseMap(Blank(), PathOf("veg.png")), "vegetation map");
            IsAChange(tab => tab.TopographyPicker.Projection = Projections.Mollweide, "topography projection");
            IsAChange(tab => tab.BathymetryPicker.ProjectionName = "Hammer", "bathymetry projection");
            IsAChange(tab => tab.VegetationPicker.Projection = Projections.Sinusoidal, "vegetation projection");
            IsAChange(tab => tab.IsTextured = true, "show as texture");
            IsAChange(tab => tab.IsReliefShaded = false, "shade relief");
            IsAChange(tab => tab.ReliefExaggeration = 20, "relief exaggeration");
            IsAChange(tab => tab.VegetationPicker.IsSplit = true, "split vegetation");
            IsAChange(tab => { tab.TopographyPicker.IsSplit = true; tab.TopographyPicker.UseTile("C2", Blank(), PathOf("topo.C2.png")); }, "a tile");
        }

        [TestMethod]
        public async Task MapProjections_AreSavedAndReopened()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            tab.TopographyPicker.Projection = Projections.Mollweide;
            tab.VegetationPicker.Projection = Projections.Sinusoidal;
            await tab.SaveAsync(PathOf("projected.xtw"));

            (WorldTab opened, _) = await WorldTab.OpenAsync(PathOf("projected.xtw"));

            Assert.AreSame(Projections.Mollweide, opened.TopographyPicker.Projection);
            Assert.AreSame(Projections.PlateCarree, opened.BathymetryPicker.Projection);
            Assert.AreSame(Projections.Sinusoidal, opened.VegetationPicker.Projection);
            Assert.AreEqual("Sinusoidal", opened.VegetationPicker.ProjectionName);
            Assert.IsFalse(opened.IsDirty);
        }

        [TestMethod]
        public void ChangingAProjection_RereadsTheLoadedMap_WithoutDecodingItAgain()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            MapImage map = Blank();
            tab.TopographyPicker.UseMap(map, PathOf("topo.png"));

            tab.TopographyPicker.ProjectionName = "Mollweide";

            Assert.AreSame(Projections.Mollweide, tab.TopographyPicker.Map.Projection);
            Assert.AreEqual(map.Width, tab.TopographyPicker.Map.Width);
            tab.TopographyPicker.ProjectionName = "Robinson"; // Not offered: ignored.
            Assert.AreSame(Projections.Mollweide, tab.TopographyPicker.Projection);
        }

        [TestMethod]
        public void TurningTheCamera_IsNotAChange()
        {
            WorldTab tab = new WorldTab(Geometry.Icosahedron) { Camera = new Rendering.OrbitalCamera() };
            tab.Camera.Latitude = 40;
            tab.Camera.Longitude = -70;

            Assert.IsFalse(tab.IsDirty, "it's saved, but looking around isn't worth a prompt on its own");
        }

        [TestMethod]
        public async Task ViewSettingsAndTheCamera_AreSavedAndReopened()
        {
            WorldTab tab = new WorldTab(Geometry.Cube)
            {
                IsTextured = true, IsReliefShaded = false, ReliefExaggeration = 25,
                Camera = new Rendering.OrbitalCamera(),
            };
            tab.Camera.Latitude = 40;
            tab.Camera.Longitude = -70;
            await tab.SaveAsync(PathOf("view.xtw"));

            (WorldTab opened, _) = await WorldTab.OpenAsync(PathOf("view.xtw"));
            Rendering.OrbitalCamera camera = new Rendering.OrbitalCamera();
            opened.Camera = camera; // As the view does when it shows the tab.

            Assert.IsTrue(opened.IsTextured);
            Assert.IsFalse(opened.IsReliefShaded);
            Assert.AreEqual(25f, opened.ReliefExaggeration);
            Assert.AreEqual((40f, -70f), (camera.Latitude, camera.Longitude));
            Assert.IsNull(opened.ToSetup().ViewDistance, "no world was generated, so there's no distance to keep");
            Assert.IsFalse(opened.IsDirty);
        }

        [TestMethod]
        public async Task ASavedDistance_WaitsForTheWorldToBeGenerated()
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            await tab.SaveAsync(PathOf("far.xtw"));
            File.WriteAllText(PathOf("far.xtw"), File.ReadAllText(PathOf("far.xtw")).Replace("<View ", "<View distance=\"12345\" "));

            (WorldTab opened, _) = await WorldTab.OpenAsync(PathOf("far.xtw"));

            Assert.AreEqual(12345f, opened.ToSetup().ViewDistance, "kept until it's used");
        }

        [TestMethod]
        public async Task Saving_ClearsIt_AndOpening_StartsClean()
        {
            WorldTab tab = new WorldTab(Geometry.Octahedron) { Name = "Terra", Tilt = 12 };
            Assert.IsTrue(tab.IsDirty);

            await tab.SaveAsync(PathOf("terra.xtw"));
            Assert.IsFalse(tab.IsDirty);

            (WorldTab opened, _) = await WorldTab.OpenAsync(PathOf("terra.xtw"));
            Assert.IsFalse(opened.IsDirty);
            opened.Tilt = 13;
            Assert.IsTrue(opened.IsDirty);
        }

        [TestMethod]
        public async Task OpeningWithAMissingMap_IsNotAChange()
        {
            await new WorldTab(Geometry.Cube).SaveAsync(PathOf("world.xtw"));
            string xml = File.ReadAllText(PathOf("world.xtw")).Replace("<Topography ", "<Topography path=\"gone.png\" ");
            File.WriteAllText(PathOf("world.xtw"), xml);

            (WorldTab tab, List<string> problems) = await WorldTab.OpenAsync(PathOf("world.xtw"));

            Assert.HasCount(1, problems);
            Assert.IsFalse(tab.IsDirty);
        }

        /// <summary>A Main with one changed world tab that has a file, and the save prompt answering <paramref name="answer"/>.</summary>
        private async Task<(Main Main, WorldTab Tab, List<string> Asked)> ChangedTab(SaveChoice answer)
        {
            WorldTab tab = new WorldTab(Geometry.Cube);
            await tab.SaveAsync(PathOf("world.xtw"));
            tab.Tilt = 30;
            List<string> asked = new List<string>();
            Main main = new Main { AskToSave = t => { asked.Add(t.Title); return Task.FromResult(answer); } };
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            return (main, tab, asked);
        }

        [TestMethod]
        public async Task ClosingAChangedTab_Save_SavesThenCloses()
        {
            (Main main, WorldTab tab, List<string> asked) = await ChangedTab(SaveChoice.Save);

            await main.CloseTab.ExecuteAsync(tab);

            CollectionAssert.AreEqual(new[] { "world" }, asked);
            Assert.IsEmpty(main.OpenTabs);
            StringAssert.Contains(File.ReadAllText(PathOf("world.xtw")), "<Tilt>30</Tilt>");
        }

        [TestMethod]
        public async Task ClosingAChangedTab_DontSave_ClosesWithoutSaving()
        {
            (Main main, WorldTab tab, _) = await ChangedTab(SaveChoice.DontSave);

            await main.CloseActiveTab.ExecuteAsync();

            Assert.IsEmpty(main.OpenTabs);
            Assert.IsTrue(tab.IsClosed);
            StringAssert.Contains(File.ReadAllText(PathOf("world.xtw")), "<Tilt>0</Tilt>");
        }

        [TestMethod]
        public async Task ClosingAChangedTab_Cancel_KeepsItOpen()
        {
            (Main main, WorldTab tab, _) = await ChangedTab(SaveChoice.Cancel);

            await main.CloseTab.ExecuteAsync(tab);

            CollectionAssert.AreEqual(new[] { tab }, main.OpenTabs);
            Assert.IsFalse(tab.IsClosed);
            Assert.IsTrue(tab.IsDirty);
        }

        [TestMethod]
        public async Task SavingANeverSavedTab_AsksWhere_AndCancellingThatKeepsItOpen()
        {
            WorldTab tab = new WorldTab(Geometry.Cube) { Tilt = 5 };
            int pickerShown = 0;
            Main main = new Main
            {
                AskToSave = t => Task.FromResult(SaveChoice.Save),
                PickSavePath = t => { pickerShown++; return Task.FromResult<string>(null); },
            };
            main.OpenTabs.Add(tab);

            await main.CloseTab.ExecuteAsync(tab);

            Assert.AreEqual(1, pickerShown);
            Assert.HasCount(1, main.OpenTabs, "the Save As dialog was cancelled, so nothing is lost");
        }

        [TestMethod]
        public async Task ClosingAnUnchangedTab_DoesntAsk()
        {
            Main main = new Main { AskToSave = t => throw new AssertFailedException("asked") };
            WorldTab tab = new WorldTab(Geometry.Cube);
            main.OpenTabs.Add(tab);

            await main.CloseTab.ExecuteAsync(tab);

            Assert.IsEmpty(main.OpenTabs);
        }

        [TestMethod]
        public async Task ClosingTheWindow_AsksForEachChangedTab_ShowingEachInTurn_AndStopsAtCancel()
        {
            WorldTab clean = new WorldTab(Geometry.Cube), first = new WorldTab(Geometry.Cube) { Tilt = 1 },
                second = new WorldTab(Geometry.Cube) { Tilt = 2 };
            List<Tab> shownWhenAsked = new List<Tab>();
            Main main = null;
            main = new Main
            {
                AskToSave = t =>
                {
                    shownWhenAsked.Add(main.ActiveTab);
                    return Task.FromResult(t == first ? SaveChoice.DontSave : SaveChoice.Cancel);
                },
            };
            foreach (WorldTab tab in new[] { clean, first, second })
                main.OpenTabs.Add(tab);
            main.ActiveTab = clean;
            Assert.IsTrue(main.HasUnsavedChanges);

            bool canClose = await main.ConfirmCloseAllAsync();

            Assert.IsFalse(canClose, "cancelled at the second");
            CollectionAssert.AreEqual(new Tab[] { first, second }, shownWhenAsked);
            Assert.HasCount(3, main.OpenTabs, "nothing is closed until the window is");
        }

        [TestMethod]
        public async Task ClosingTheWindow_WithNothingChanged_DoesntAsk()
        {
            Main main = new Main { AskToSave = t => throw new AssertFailedException("asked") };
            main.OpenTabs.Add(new WorldTab(Geometry.Cube));

            Assert.IsFalse(main.HasUnsavedChanges);
            Assert.IsTrue(await main.ConfirmCloseAllAsync());
        }
    }
}
