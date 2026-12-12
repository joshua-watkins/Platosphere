using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model;
using Platosphere.Core.Model.Projection;
using Platosphere.Core.Model.World;
using Platosphere.Rendering;
using Platosphere.State;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    /// <summary>The pictures of worlds the recent list shows: kept in a cache, taken from the view, shipped for the defaults.</summary>
    [TestClass]
    public class WorldPreviewsTests : FileTests
    {
        private WorldPreviews NewPreviews() => new WorldPreviews(PathOf("Previews"));

        private static readonly byte[] OnePixel = { 1, 2, 3, 255 };

        [TestMethod]
        public void EachWorld_HasItsOwnPicture_WhateverTheCaseOfItsPath()
        {
            WorldPreviews previews = NewPreviews();

            Assert.AreEqual(previews.PathFor(PathOf("a.pxw")), previews.PathFor(PathOf("A.PXW")));
            Assert.AreNotEqual(previews.PathFor(PathOf("a.pxw")), previews.PathFor(PathOf("b.pxw")));
            Assert.AreEqual(previews.Folder, Path.GetDirectoryName(previews.PathFor(PathOf("a.pxw"))));
        }

        [TestMethod]
        public void Saved_IsFound_AsAPng()
        {
            WorldPreviews previews = NewPreviews();
            Assert.IsNull(previews.Find(PathOf("a.pxw")), "none yet");

            previews.Save(PathOf("a.pxw"), OnePixel, 1, 1);

            string picture = previews.Find(PathOf("a.pxw"));
            Assert.IsNotNull(picture);
            CollectionAssert.AreEqual(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, File.ReadAllBytes(picture)[..4]);
            Assert.IsNull(previews.Find(PathOf("b.pxw")));
        }

        [TestMethod]
        public void TheDefaults_GetThePicturesThatComeWithThem_UnlessTheyHaveOne()
        {
            Directory.CreateDirectory(PathOf(Path.Combine("Worlds", "Previews")));
            foreach (string name in new[] { "Earth.ppw", "Beauty.pxw" })
                File.WriteAllText(PathOf(Path.Combine("Worlds", name)), "");
            File.WriteAllText(PathOf(Path.Combine("Worlds", "Previews", "Earth.png")), "Earth");
            File.WriteAllText(PathOf(Path.Combine("Worlds", "Previews", "Beauty.png")), "Beauty");
            DefaultWorlds defaults = new DefaultWorlds(PathOf("Worlds"));
            WorldPreviews previews = NewPreviews();
            previews.Save(defaults.Paths[1], OnePixel, 1, 1); // Beauty, as seen since.

            previews.AddDefaults(defaults);

            Assert.AreEqual("Earth", File.ReadAllText(previews.Find(defaults.Paths[0])));
            Assert.AreNotEqual("Beauty", File.ReadAllText(previews.Find(defaults.Paths[1])), "the newer picture is kept");
        }

        [TestMethod]
        public void RemoveAllBut_DeletesThePicturesOfWorldsNoLongerWanted()
        {
            WorldPreviews previews = NewPreviews();
            previews.Save(PathOf("kept.pxw"), OnePixel, 1, 1);
            previews.Save(PathOf("gone.pxw"), OnePixel, 1, 1);

            previews.RemoveAllBut(new[] { PathOf("kept.pxw") });

            Assert.IsNotNull(previews.Find(PathOf("kept.pxw")));
            Assert.IsNull(previews.Find(PathOf("gone.pxw")));
        }

        /// <summary>A small generated world, drawn by WARP; maps decoded in memory, as files need the UI thread.</summary>
        private static async Task<WorldTab> GeneratedTab(MeshRenderer renderer)
        {
            byte[] grey = Enumerable.Repeat((byte)128, 4 * 2 * 4).ToArray();
            WorldTab tab = new WorldTab(Geometry.Octahedron) { Resolution = 3 };
            tab.TopographyPicker.UseMap(new MapImage(4, 2, grey, Projections.PlateCarree), null);
            await tab.GenerateWorld.ExecuteAsync(renderer);
            Assert.IsNotNull(tab.GeneratedWorld);
            return tab;
        }

        [TestMethod]
        public async Task ThePicture_IsTheWorldOnATransparentBackground()
        {
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            Assert.IsNull(new WorldTab(Geometry.Cube).CapturePreview(32), "nothing generated, no picture");
            WorldTab tab = await GeneratedTab(renderer);

            byte[] pixels = tab.CapturePreview(32);

            Assert.HasCount(32 * 32 * 4, pixels);
            Assert.AreEqual(0, pixels[3], "a corner is background, transparent");
            Assert.AreEqual(255, pixels[(16 * 32 + 16) * 4 + 3], "the middle is the world");
        }

        [TestMethod]
        public async Task ThePicture_IsFullyZoomedOutAt0_0_WhereverTheViewIs()
        {
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            WorldTab tab = await GeneratedTab(renderer);
            byte[] fromTheStart = tab.CapturePreview(32);

            renderer.Camera.Latitude = 40;
            renderer.Camera.Longitude = -100;
            renderer.Camera.Radius = renderer.Camera.MinRadius;
            byte[] afterMoving = tab.CapturePreview(32);

            CollectionAssert.AreEqual(fromTheStart, afterMoving);
            Assert.AreEqual((40f, -100f, renderer.Camera.MinRadius), (renderer.Camera.Latitude, renderer.Camera.Longitude, renderer.Camera.Radius),
                "the view's camera is left alone");
        }

        [TestMethod]
        public async Task SavingAndClosing_KeepAPicture_ForTheRecentList()
        {
            WorldPreviews previews = NewPreviews();
            Main main = new Main { Recent = new RecentWorlds(PathOf("recent.txt")), Previews = previews };
            using MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            WorldTab tab = await GeneratedTab(renderer);
            main.Replace(null, tab);
            string path = PathOf("seen.pxw");
            main.PickSavePath = t => Task.FromResult(path);

            await main.SaveTabAs.ExecuteAsync();

            Assert.IsNotNull(previews.Find(path), "taken when saved");
            Assert.AreEqual(previews.Find(path), main.RecentWorlds.Single().PreviewPath, "and the list shows it");

            File.Delete(previews.Find(path));
            await main.CloseAsync(tab);
            Assert.IsNotNull(previews.Find(path), "taken again when the tab closes");
        }

        [TestMethod]
        public async Task AWorldWithNoPicture_IsListedByItsFileName()
        {
            Main main = new Main { Recent = new RecentWorlds(PathOf("recent.txt")), Previews = NewPreviews() };
            string path = PathOf("unseen.pxw");
            await new WorldTab(Geometry.Cube).SaveAsync(path);

            main.Recent.Add(path);

            RecentWorld world = main.RecentWorlds.Single();
            Assert.IsNull(world.PreviewPath);
            Assert.IsTrue(world.HasNoPreview);
            Assert.AreEqual("unseen.pxw", world.FileName);
        }
    }
}
