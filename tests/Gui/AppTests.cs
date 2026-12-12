using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Automation;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.World;

namespace Platosphere.Gui.Tests
{
    /// <summary>
    /// The app as the user sees it: started from its .exe, driven through UI Automation. File dialogs can't be
    /// driven this way, so files are opened by passing them on the command line, as double-clicking one does.
    /// </summary>
    [TestClass]
    [TestCategory("UI")]
    [DoNotParallelize]
    public class AppTests
    {
        private string folder;
        private AppSession app;

        [TestInitialize]
        public void CreateFolder()
        {
            folder = Path.Combine(Path.GetTempPath(), "Platosphere.Gui.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            foreach (string map in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "TestData")))
                File.Copy(map, Path.Combine(folder, Path.GetFileName(map)));
        }

        [TestCleanup]
        public void CloseApp()
        {
            app?.Dispose();
            Directory.Delete(folder, recursive: true);
        }

        private string PathOf(string name) => Path.Combine(folder, name);

        /// <summary>The app's own files for this test: a recent list of its own.</summary>
        private string DataFolder => PathOf("data");

        [TestMethod]
        public void TheMenus_OpenWithTheMouse_ThoughTheTitleBarDragsTheWindow()
        {
            app = AppSession.Launch(DataFolder);
            app.WaitForName("From maps");

            app.Click(app.WaitForName("File"));

            app.WaitForName("Save as...");
            app.WaitForName("Close tab");
        }

        [TestMethod]
        public void TheTitleBar_DragsTheWindow()
        {
            app = AppSession.Launch(DataFolder);
            app.WaitForName("From maps");
            WindowPattern window = (WindowPattern)app.Window.GetCurrentPattern(WindowPattern.Pattern);
            window.SetWindowVisualState(WindowVisualState.Normal); // A maximized window can't be dragged by a little.

            // From the empty part of the title bar, right of the menus and left of the title.
            (int x, int y) = app.DragWindow(700, 15, 60, 40);

            Assert.AreEqual((60, 40), (x, y));
        }

        [TestMethod]
        public void TheStartPanel_ReopensRecentWorlds()
        {
            app = AppSession.Launch(DataFolder);
            app.WaitForName("Worlds you open or save will be listed here.");
            app.Close();

            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");
            app.Close();

            app = AppSession.Launch(DataFolder);
            System.Windows.Automation.AutomationElement recent = app.WaitForName("test");
            Assert.IsNull(app.FindByName("Worlds you open or save will be listed here."));
            using (Bitmap start = SettledCapture())
                SaveCapture(start, "start-panel");
            ((System.Windows.Automation.InvokePattern)recent.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();

            app.WaitForName("Generate World");
            CollectionAssert.AreEqual(new[] { "Test world" }, app.TabNames());
        }

        /// <summary>Writes a setup file beside the test maps: an icosahedron at resolution 6, tilted 23°.</summary>
        private string WriteSetup(string bathymetry = null)
        {
            string path = PathOf("test.pxw");
            File.WriteAllText(path, $"""
                <?xml version="1.0" encoding="utf-8"?>
                <World version="1">
                  <Name>Test world</Name>
                  <Geometry>Icosahedron</Geometry>
                  <Resolution auto="false">6</Resolution>
                  <Tilt>23</Tilt>
                  <Maps>
                    <Topography path="topo.png" />
                    <Bathymetry brightIsDeep="true"{(bathymetry == null ? "" : $" path=\"{bathymetry}\"")} />
                    <Vegetation path="veg.png" />
                  </Maps>
                </World>
                """);
            return path;
        }

        [TestMethod]
        public void WithoutAFile_ShowsTheStartPage()
        {
            app = AppSession.Launch(DataFolder);

            app.WaitForName("Platosphere World Generator");
            Assert.IsTrue(app.IsEnabled("From maps"));
            Assert.IsTrue(app.IsEnabled("Open file..."));
        }

        [TestMethod]
        public void FromMaps_OpensANewWorldThatNeedsATopographyMap()
        {
            app = AppSession.Launch(DataFolder);

            app.Invoke("From maps");

            app.WaitForName("Generate World");
            Assert.HasCount(1, app.TabNames());
            Assert.IsNotNull(app.FindById("Base"));
            Assert.IsFalse(app.IsEnabled("Generate World"), "nothing to generate from until a topography map is chosen");
        }

        [TestMethod]
        public void ChoosingABase_ShowsThatSolid()
        {
            app = AppSession.Launch(DataFolder);
            app.Invoke("From maps");
            app.WaitForName("Generate World");
            using Bitmap octahedron = SettledCapture();
            SaveCapture(octahedron, "octahedron");

            app.Select("Base", "Cube");

            Assert.AreEqual("Cube", app.SelectedName("Base"));
            AppSession.Poll(() => { using Bitmap now = app.Capture(); return ViewDifference(octahedron, now); },
                difference => difference > 0.01, "the cube to be drawn");
            using Bitmap cube = SettledCapture();
            SaveCapture(cube, "cube");
        }

        [TestMethod]
        public void DraggingTheWorld_TurnsItAndMovesTheSliders()
        {
            app = AppSession.Launch(DataFolder);
            app.Invoke("From maps");
            app.WaitForName("Generate World");
            Assert.AreEqual((0.0, 0.0), (app.GetValue("ViewLatitude"), app.GetValue("ViewLongitude")));

            // The view itself isn't in the automation tree (panels aren't), so start well below the Latitude slider,
            // which runs along its top. Then right and down.
            app.Drag(app.WaitForId("ViewLatitude"), 0, 300, 60, 40);

            double latitude = app.GetValue("ViewLatitude"), longitude = app.GetValue("ViewLongitude");
            Assert.IsGreaterThan(0.0, latitude, "dragging down brings the north into view");
            Assert.IsLessThan(0.0, longitude, "dragging right brings the west into view");
        }

        [TestMethod]
        public void TheMouseWheel_Zooms_FromFullyZoomedOut()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the maps to load");
            app.Invoke("Generate World");
            AppSession.Poll(() => app.GetValue("ViewDistance"), distance => distance > 10000, "the generated world");
            Assert.AreEqual(app.GetMaximum("ViewDistance"), app.GetValue("ViewDistance"), 1, "a new world is shown fully zoomed out");
            Assert.AreEqual(30000, app.GetMaximum("ViewDistance"), 100, "from about 30,000 km");

            app.Wheel(app.WaitForId("ViewLatitude"), 0, 300, 3); // Away from you: closer.
            double closer = app.GetValue("ViewDistance");
            Assert.IsLessThan(25000.0, closer);

            app.Wheel(app.WaitForId("ViewLatitude"), 0, 300, -1);
            Assert.IsGreaterThan(closer, app.GetValue("ViewDistance"), "towards you: further");
        }

        [TestMethod]
        public void OpeningASetup_ShowsItsSettings()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());

            app.WaitForName("Generate World");
            CollectionAssert.AreEqual(new[] { "Test world" }, app.TabNames());
            Assert.AreEqual("Icosahedron", app.SelectedName("Base"));
            Assert.AreEqual(6, app.GetValue("Resolution"));
            Assert.AreEqual(23, app.GetValue("Tilt"));
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the maps to load");
        }

        [TestMethod]
        public void OpeningASetup_GeneratesIt()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");

            // The solid shown until then is on the unit sphere; the world is about 30,000 km away.
            AppSession.Poll(() => app.GetValue("ViewDistance"), distance => distance > 10000, "the world to generate by itself");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "generating to finish");
            Assert.IsNull(app.FindByName("Something went wrong"));
        }

        [TestMethod]
        public void Generate_DrawsTheWorld()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the world opened to generate");
            app.SetValue("Resolution", 2); // Coarse, so it looks quite unlike the world as opened.
            using Bitmap before = SettledCapture();

            app.Invoke("Generate World");

            AppSession.Poll(() => { using Bitmap now = app.Capture(); return ViewDifference(before, now); },
                difference => difference > 0.01, "the generated world to be drawn");
            Assert.IsNull(app.FindByName("Something went wrong"));
        }

        [TestMethod]
        public void ShowAsTexture_RedrawsTheWorldWithTheMap()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the maps to load");
            app.SetValue("Resolution", 3); // Coarse, so one colour per vertex looks quite unlike the map.
            app.Invoke("Generate World");
            AppSession.Poll(() => app.FindByName("Something went wrong") == null && !GenerateIsRunning(), done => done, "the world to generate");
            using Bitmap colours = SettledCapture();
            SaveCapture(colours, "vertex-colours");

            app.Toggle("Textured");

            AppSession.Poll(() => { using Bitmap now = app.Capture(); return ViewDifference(colours, now); },
                difference => difference > 0.01, "the textured world to be drawn");
            using Bitmap textured = SettledCapture();
            SaveCapture(textured, "textured");
            Assert.IsNull(app.FindByName("Couldn't redraw the world"));
        }

        [TestMethod]
        public void ShadeRelief_ShowsTheSlopesBetweenTheVertices()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the maps to load");
            app.SetValue("Resolution", 3); // Coarse: the plateaus' edges fall between vertices.
            app.Invoke("Generate World");
            AppSession.Poll(() => app.FindByName("Something went wrong") == null && !GenerateIsRunning(), done => done, "the world to generate");
            using Bitmap shaded = SettledCapture();
            SaveCapture(shaded, "shaded");

            app.Toggle("Relief");

            AppSession.Poll(() => { using Bitmap now = app.Capture(); return ViewDifference(shaded, now); },
                difference => difference > 0.001, "the world to be drawn without relief");
            using Bitmap flat = SettledCapture();
            SaveCapture(flat, "flat");
            Assert.IsNull(app.FindByName("Couldn't redraw the world"));
        }

        private bool GenerateIsRunning() => !app.IsEnabled("Generate World");

        /// <summary>
        /// Saves a capture for a person to look at, when the PLATOSPHERE_UITEST_CAPTURES environment variable names
        /// a folder. Tests don't need it; it's for checking how things look.
        /// </summary>
        private void SaveCapture(Bitmap capture, string name)
        {
            string captures = Environment.GetEnvironmentVariable("PLATOSPHERE_UITEST_CAPTURES");
            if (!string.IsNullOrEmpty(captures))
            {
                Directory.CreateDirectory(captures);
                capture.Save(Path.Combine(captures, $"{TestContext.TestName}-{name}.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        public TestContext TestContext { get; set; }

        /// <summary>
        /// The window once its 3D view has stopped changing, so a later difference comes from what the test did and
        /// not from the first frames still arriving.
        /// </summary>
        private Bitmap SettledCapture()
        {
            Bitmap previous = app.Capture();
            try
            {
                return AppSession.Poll(() =>
                {
                    System.Threading.Thread.Sleep(250);
                    Bitmap current = app.Capture();
                    bool settled = ViewDifference(previous, current) == 0;
                    if (!settled)
                    {
                        previous.Dispose();
                        previous = current;
                        return null;
                    }
                    current.Dispose();
                    return previous;
                }, capture => capture != null, "the view to settle");
            }
            catch
            {
                previous.Dispose();
                throw;
            }
        }

        /// <summary>The fraction of the 3D view's pixels (the left of the window, below the menu) that differ.</summary>
        private static double ViewDifference(Bitmap a, Bitmap b)
        {
            if (a.Size != b.Size)
                return 1;
            int left = a.Width / 10, right = a.Width * 7 / 10, top = a.Height / 5, bottom = a.Height * 9 / 10;
            int differing = 0, total = 0;
            for (int y = top; y < bottom; y += 4)
                for (int x = left; x < right; x += 4)
                {
                    total++;
                    if (a.GetPixel(x, y) != b.GetPixel(x, y))
                        differing++;
                }
            return (double)differing / total;
        }

        [TestMethod]
        public void Resolution_WarnsOutsideTheUsualRange_AndRefusesSizesThatCantBeBuilt()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the maps to load");
            Assert.IsNull(app.FindById("ResolutionWarning"), "6 is in the usual range");

            app.SetValue("Resolution", 13);
            StringAssert.Contains(app.WaitForId("ResolutionWarning").Current.Name, "At resolution 13");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => !enabled, "Generate to be disabled at 13");

            app.SetValue("Resolution", 12);
            AppSession.Poll(() => app.WaitForId("ResolutionWarning").Current.Name, text => text.StartsWith("Above the usual", StringComparison.Ordinal), "the warning at 12");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "Generate to be enabled at 12");

            app.SetValue("Resolution", 3);
            AppSession.Poll(() => app.WaitForId("ResolutionWarning").Current.Name, text => text.StartsWith("Below the usual", StringComparison.Ordinal), "the warning at 3");

            app.SetValue("Resolution", 8);
            AppSession.Poll(() => app.FindById("ResolutionWarning"), warning => warning == null, "the warning to go at 8");
        }

        [TestMethod]
        public void AutoResolution_FollowsTheMaps()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the maps to load");
            Assert.AreEqual(6, app.GetValue("Resolution"));

            app.Toggle("AutoResolution");

            // The test maps are 1024 pixels wide: level 7 on an icosahedron (see WorldTests).
            AppSession.Poll(() => app.GetValue("Resolution"), value => value == 7, "the resolution to follow the maps");
            Assert.IsFalse(app.WaitForId("Resolution").Current.IsEnabled, "set automatically, so not by hand");
        }

        [TestMethod]
        public void AMissingMap_IsReported_AndTheRestOfTheSetupStillOpens()
        {
            app = AppSession.Launch(DataFolder, WriteSetup(bathymetry: "missing.png"));

            app.WaitForName("Some maps couldn't be loaded");
            // The dialog's title can be in the automation tree a moment before its text is, on a busy machine.
            AppSession.Poll(() => app.Window.FindAll(System.Windows.Automation.TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition)
                .Cast<System.Windows.Automation.AutomationElement>().Any(e => e.Current.Name.Contains(PathOf("missing.png"), StringComparison.Ordinal)),
                named => named, "the message to name the missing file");
            app.Invoke("OK");
            app.WaitForNoName("Some maps couldn't be loaded");

            CollectionAssert.AreEqual(new[] { "Test world" }, app.TabNames());
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the topography map to load");
        }

        [TestMethod]
        public void Tabs_CanBeAddedAndClosed_AndClosingTheLastShowsTheStartPage()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");

            app.Invoke("Add New Tab");
            AppSession.Poll(app.TabNames, names => names.SequenceEqual(new[] { "Test world", "New" }), "the New tab");
            app.WaitForName("From maps");

            app.CloseTab("New");
            AppSession.Poll(app.TabNames, names => names.SequenceEqual(new[] { "Test world" }), "the New tab to close");
            app.WaitForName("Generate World"); // The remaining tab is shown.

            app.CloseTab("Test world");
            app.WaitForName("Platosphere World Generator");
            Assert.IsEmpty(app.TabNames());
            Assert.IsFalse(app.HasExited);
        }

        private const string SavePrompt = "Save changes to “Test world”?";

        [TestMethod]
        public void ClosingAChangedTab_AsksToSave()
        {
            string setup = WriteSetup();
            app = AppSession.Launch(DataFolder, setup);
            app.WaitForName("Generate World");
            Assert.IsNull(app.FindById("UnsavedChanges"), "just opened: nothing to save");

            app.SetValue("Tilt", 10);
            app.WaitForId("UnsavedChanges");

            app.CloseTab("Test world");
            app.WaitForName(SavePrompt);
            app.Invoke("Cancel");
            app.WaitForNoName(SavePrompt);
            CollectionAssert.AreEqual(new[] { "Test world" }, app.TabNames(), "cancelled: still open");

            // UI Automation can deliver this close before the Cancel above has finished, while the first close is
            // still running (a person can't click behind the dialog). Ask again until the prompt shows.
            AppSession.Poll(() =>
            {
                app.CloseTab("Test world");
                System.Diagnostics.Stopwatch waited = System.Diagnostics.Stopwatch.StartNew();
                while (waited.Elapsed < TimeSpan.FromSeconds(3))
                {
                    if (app.FindByName(SavePrompt) != null)
                        return true;
                    System.Threading.Thread.Sleep(100);
                }
                return false;
            }, shown => shown, "the prompt to show again");
            app.Invoke("Save");
            app.WaitForName("Platosphere World Generator"); // Saved and closed: back to the start.
            StringAssert.Contains(File.ReadAllText(setup), "<Tilt>10</Tilt>");
        }

        [TestMethod]
        public void ClosingTheWindowWithChanges_AsksToSave()
        {
            string setup = WriteSetup();
            app = AppSession.Launch(DataFolder, setup);
            app.WaitForName("Generate World");
            app.SetValue("Tilt", 10);
            app.WaitForId("UnsavedChanges");

            app.RequestClose();
            app.WaitForName(SavePrompt);
            Assert.IsFalse(app.HasExited, "waits for an answer");
            app.Invoke("Don't save");

            AppSession.Poll(() => app.HasExited, exited => exited, "the app to exit");
            StringAssert.Contains(File.ReadAllText(setup), "<Tilt>23</Tilt>", "not saved");
        }

        [TestMethod]
        public void ClosingATab_LeavesTheOthersWorking()
        {
            app = AppSession.Launch(DataFolder, WriteSetup());
            app.WaitForName("Generate World");
            app.Invoke("Add New Tab");
            app.Invoke("From maps");
            AppSession.Poll(app.TabNames, names => names.Length == 2 && names[1].StartsWith("World", StringComparison.Ordinal), "a second world tab");
            string second = app.TabNames()[1];

            app.CloseTab("Test world"); // Not the active tab: its renderer is released while another draws.

            AppSession.Poll(app.TabNames, names => names.SequenceEqual(new[] { second }), "only the second tab");
            Assert.IsNull(app.FindByName("Something went wrong"));
            Assert.IsNotNull(app.FindById("Base"), "the remaining tab still shows its settings");
        }

        [TestMethod]
        public void ClosingAPackagedWorldsTab_RemovesItsExtractedMaps()
        {
            string package = WritePackage();
            string workspace = Path.Combine(Path.GetTempPath(), "Platosphere", "Packages");
            string[] foldersBefore = Directory.Exists(workspace) ? Directory.GetDirectories(workspace) : [];
            app = AppSession.Launch(DataFolder, package);
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the maps to load");
            string extracted = Directory.GetDirectories(workspace).Except(foldersBefore).Single();
            app.Invoke("Add New Tab"); // So closing the package's tab doesn't leave the window empty.

            app.CloseTab("Packaged world");

            AppSession.Poll(() => Directory.Exists(extracted), exists => !exists, "the extracted maps to be deleted");
            Assert.IsFalse(app.HasExited, "while the app keeps running");
        }

        /// <summary>A packaged world of the test maps: an octahedron at resolution 5, tilted −40°.</summary>
        private string WritePackage()
        {
            string package = PathOf("shared" + WorldPackage.FileExtension);
            using FileStream output = File.Create(package);
            WorldPackage.Save(output, new WorldSetup()
            {
                Name = "Packaged world",
                Geometry = Geometry.Octahedron,
                Resolution = 5,
                Tilt = -40,
                TopographyPath = PathOf("topo.png"),
                VegetationPath = PathOf("veg.png"),
            });
            return package;
        }

        [TestMethod]
        public void APackagedWorld_OpensFromATemporaryCopy_ThatIsRemovedOnClose()
        {
            string package = WritePackage();
            string workspace = Path.Combine(Path.GetTempPath(), "Platosphere", "Packages");
            string[] foldersBefore = Directory.Exists(workspace) ? Directory.GetDirectories(workspace) : [];

            app = AppSession.Launch(DataFolder, package);
            app.WaitForName("Generate World");
            CollectionAssert.AreEqual(new[] { "Packaged world" }, app.TabNames());
            Assert.AreEqual("Octahedron", app.SelectedName("Base"));
            Assert.AreEqual(-40, app.GetValue("Tilt"));
            AppSession.Poll(() => app.IsEnabled("Generate World"), enabled => enabled, "the maps to load");

            string[] extracted = Directory.GetDirectories(workspace).Except(foldersBefore).ToArray();
            Assert.HasCount(1, extracted, "the maps are extracted to a folder of their own");
            CollectionAssert.AreEquivalent(new[] { "topography.png", "vegetation.png" },
                Directory.GetFiles(extracted[0]).Select(Path.GetFileName).Where(name => !name.StartsWith('.')).ToArray());

            app.Close();
            Assert.IsFalse(Directory.Exists(extracted[0]), "closing the app removes the extracted maps");
        }
    }
}
