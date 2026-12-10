using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;
using Platosphere.Core.Model.World;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class UndoTests
    {
        private DateTime time = new DateTime(2026, 1, 1);

        /// <summary>A tab on a clock that only moves when <see cref="Later"/> says.</summary>
        private WorldTab NewTab()
        {
            WorldTab tab = new WorldTab(Geometry.Cube) { Now = () => time };
            return tab;
        }

        /// <summary>Moves the clock past the window in which changes count as one action.</summary>
        private void Later() => time += TimeSpan.FromSeconds(2);

        private static MapImage Grey(byte level) => new MapImage(2, 1, new byte[] { level, level }, MapPixelFormat.Gray8, Projections.PlateCarree);

        [TestMethod]
        public void ANewTab_HasNothingToUndo()
        {
            WorldTab tab = NewTab();
            Assert.IsFalse(tab.CanUndo || tab.CanRedo);
            Assert.IsFalse(tab.Undo.CanExecute());
        }

        [TestMethod]
        public void EachChange_UndoesAndRedoesInTurn()
        {
            WorldTab tab = NewTab();
            tab.Tilt = 10;
            Later();
            tab.Geometry = Geometry.Octahedron;
            Later();

            tab.Undo.Execute();
            Assert.AreEqual((Geometry.Cube, 10f), (tab.Geometry, tab.Tilt));
            tab.Undo.Execute();
            Assert.AreEqual(0f, tab.Tilt);
            Assert.IsFalse(tab.CanUndo);
            Assert.IsFalse(tab.IsDirty, "back as it started");

            tab.Redo.Execute();
            tab.Redo.Execute();
            Assert.AreEqual((Geometry.Octahedron, 10f), (tab.Geometry, tab.Tilt));
            Assert.IsFalse(tab.CanRedo);
        }

        [TestMethod]
        public void ADrag_IsOneStep()
        {
            WorldTab tab = NewTab();
            for (int tilt = 1; tilt <= 30; tilt++)
            {
                tab.Tilt = tilt;
                time += TimeSpan.FromMilliseconds(100); // A slider's steady stream of values.
            }

            tab.Undo.Execute();

            Assert.AreEqual(0f, tab.Tilt);
            Assert.IsFalse(tab.CanUndo);
        }

        [TestMethod]
        public void APreset_SetsItsAxes_InOneStep()
        {
            WorldTab tab = NewTab();
            tab.EllipsoidName = "Custom";
            Later();
            tab.AxisB = 6000;
            Later();
            tab.EllipsoidName = "Mars";
            Later();

            tab.Undo.Execute();

            Assert.AreEqual("Custom", tab.EllipsoidName);
            Assert.AreEqual(6000f, tab.AxisB, "the custom axes come back with it");
            tab.Undo.Execute();
            Assert.AreEqual(ReferenceEllipsoids.WGS84.Axes.B, tab.AxisB);
        }

        [TestMethod]
        public void PickingAMap_IsUndone_WithoutDecodingAgain()
        {
            WorldTab tab = NewTab();
            MapImage first = Grey(10), second = Grey(200);
            tab.TopographyPicker.UseMap(first, "first.png");
            Later();
            tab.TopographyPicker.UseMap(second, "second.png");
            Later();

            tab.Undo.Execute();

            Assert.AreSame(first, tab.TopographyPicker.Map);
            Assert.AreEqual("first.png", tab.TopographyPicker.FilePath);
            tab.Undo.Execute();
            Assert.IsNull(tab.TopographyPicker.Map);
            Assert.IsFalse(tab.GenerateWorld.CanExecute(null), "no topography again");
            tab.Redo.Execute();
            Assert.AreSame(first, tab.TopographyPicker.Map);
        }

        [TestMethod]
        public void SplittingAndTiles_AreUndone()
        {
            WorldTab tab = NewTab();
            tab.VegetationPicker.IsSplit = true;
            Later();
            tab.VegetationPicker.UseTile("B2", Grey(5), "veg.B2.png");
            Later();

            tab.Undo.Execute();
            Assert.IsNull(tab.VegetationPicker.TilePaths[5]);
            Assert.AreEqual("Pick any tile; the others are found by name.", tab.VegetationPicker.MissingTilesMessage);
            tab.Undo.Execute();
            Assert.IsFalse(tab.VegetationPicker.IsSplit);
        }

        [TestMethod]
        public void AutomaticResolution_FollowsTheMap_AndComesBackWithIt()
        {
            WorldTab tab = NewTab();
            tab.IsAutoResolution = true;
            Later();
            int before = tab.Resolution;
            tab.TopographyPicker.UseMap(new MapImage(4096, 2048, new byte[4096 * 2048], MapPixelFormat.Gray8, Projections.PlateCarree), null);
            Assert.AreNotEqual(before, tab.Resolution);
            Later();

            tab.Undo.Execute();

            Assert.AreEqual(before, tab.Resolution, "the map and the resolution it set are one step");
            Assert.IsTrue(tab.IsAutoResolution);
        }

        [TestMethod]
        public void AChangeAfterUndo_ClearsRedo()
        {
            WorldTab tab = NewTab();
            tab.Tilt = 5;
            Later();
            tab.Undo.Execute();
            Assert.IsTrue(tab.CanRedo);

            tab.Resolution = 8;

            Assert.IsFalse(tab.CanRedo);
            Assert.IsTrue(tab.CanUndo);
        }

        [TestMethod]
        public void TheSameSettingAfterUndo_IsANewStep()
        {
            WorldTab tab = NewTab();
            tab.Tilt = 5;
            Later();
            tab.Tilt = 6;
            tab.Undo.Execute(); // Within the drag window, but an undo ends the drag.
            tab.Tilt = 7;

            tab.Undo.Execute();

            Assert.AreEqual(5f, tab.Tilt);
        }

        [TestMethod]
        public void TheCameraAndGenerating_AreNotSteps()
        {
            WorldTab tab = NewTab();
            tab.Camera = new Rendering.OrbitalCamera();
            tab.Camera.Latitude = 30;
            Assert.IsFalse(tab.CanUndo);
        }

        [TestMethod]
        public void TheHistoryIsLimited()
        {
            WorldTab tab = NewTab();
            for (int i = 1; i <= WorldTab.MaxUndoSteps + 20; i++)
            {
                tab.Tilt = i % 90;
                Later();
            }

            int steps = 0;
            while (tab.CanUndo)
            {
                tab.Undo.Execute();
                steps++;
            }
            Assert.AreEqual(WorldTab.MaxUndoSteps, steps);
        }

        [TestMethod]
        public void TheEditMenu_FollowsTheActiveWorld()
        {
            WorldTab changed = NewTab(), untouched = NewTab();
            changed.Tilt = 3;
            Main main = new Main();
            main.OpenTabs.Add(changed);
            main.OpenTabs.Add(untouched);
            main.ActiveTab = untouched;
            Assert.IsFalse(main.Undo.CanExecute());

            main.ActiveTab = changed;
            Assert.IsTrue(main.Undo.CanExecute());
            int changes = 0;
            main.Redo.CanExecuteChanged += (sender, e) => changes++;
            main.Undo.Execute();

            Assert.AreEqual(0f, changed.Tilt);
            Assert.IsTrue(main.Redo.CanExecute());
            Assert.IsGreaterThanOrEqualTo(1, changes);
        }
    }
}
