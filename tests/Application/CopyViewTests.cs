using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Core.Model.World;
using Platosphere.Rendering;
using Platosphere.ViewModel;
using Vortice.Mathematics;

namespace Platosphere.Application.Tests
{
    /// <summary>Edit > Copy view: a picture of the view as shown, with WARP rendering and the clipboard replaced.</summary>
    [TestClass]
    public class CopyViewTests
    {
        private static readonly Color4 Blue = new Color4(0, 0, 1, 1);

        private sealed record Copied(byte[] Pixels, int Width, int Height);

        private static (Main Main, WorldTab Tab, MeshRenderer Renderer, System.Collections.Generic.List<Copied> Clipboard) Setup()
        {
            System.Collections.Generic.List<Copied> clipboard = new System.Collections.Generic.List<Copied>();
            Main main = new Main();
            main.PutImageOnClipboard = (pixels, width, height) =>
            {
                clipboard.Add(new Copied(pixels, width, height));
                return Task.CompletedTask;
            };
            WorldTab tab = new WorldTab(Geometry.Cube) { ViewBackground = Blue };
            MeshRenderer renderer = new MeshRenderer(useSoftwareDevice: true);
            tab.Camera = renderer.Camera;
            tab.Renderer = renderer;
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            return (main, tab, renderer, clipboard);
        }

        [TestMethod]
        public async Task CopyView_PutsTheViewOnTheClipboard_AtItsSizeInPixels()
        {
            (Main main, _, MeshRenderer renderer, var clipboard) = Setup();
            using (renderer)
            {
                renderer.Resize(64, 48, 1.5f, 1.5f); // 150% display scaling.

                await main.CopyView.ExecuteAsync(null);

                Copied copied = clipboard.Single();
                Assert.AreEqual((96, 72), (copied.Width, copied.Height));
                Assert.HasCount(96 * 72 * 4, copied.Pixels);
                CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, copied.Pixels.Take(4).ToArray(), "the view's background in the corner");
                Assert.IsTrue(Enumerable.Range(0, 96 * 72).Any(i => copied.Pixels[4 * i] != 255 || copied.Pixels[4 * i + 2] != 0), "the world in the middle");
                CollectionAssert.AreEqual(renderer.RenderToImage(96, 72, Blue), copied.Pixels, "as the view draws it, through its camera");
            }
        }

        [TestMethod]
        public async Task CopyView_FollowsTheCamera()
        {
            (Main main, _, MeshRenderer renderer, var clipboard) = Setup();
            using (renderer)
            {
                renderer.Resize(40, 40, 1, 1);
                await main.CopyView.ExecuteAsync(null);
                renderer.Camera.Latitude = 60;
                await main.CopyView.ExecuteAsync(null);

                CollectionAssert.AreNotEqual(clipboard[0].Pixels, clipboard[1].Pixels);
            }
        }

        [TestMethod]
        public async Task CopyView_WithAViewOfNoSize_CopiesNothing()
        {
            (Main main, _, MeshRenderer renderer, var clipboard) = Setup();
            using (renderer)
            {
                await main.CopyView.ExecuteAsync(null); // Never resized: not shown yet.
                Assert.IsEmpty(clipboard);
            }
        }

        [TestMethod]
        public void CopyView_OnlyForAWorld()
        {
            Main main = new Main();
            Assert.IsFalse(main.CopyView.CanExecute(null));
            main.NewTab.Execute();
            Assert.IsFalse(main.CopyView.CanExecute(null));
            WorldTab tab = new WorldTab(Geometry.Cube);
            main.OpenTabs.Add(tab);
            main.ActiveTab = tab;
            Assert.IsTrue(main.CopyView.CanExecute(null));
        }
    }
}
