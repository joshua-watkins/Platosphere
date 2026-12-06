using System;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Rendering;
using Vortice.Mathematics;

namespace PlateCarree.Tests
{
    /// <summary>
    /// Renders off-screen with the WARP software rasterizer, so results don't depend on the GPU, and checks where
    /// things land in the image. The default camera orbits the origin at radius 4.
    /// </summary>
    [TestClass]
    public class RenderingTests
    {
        private const int Size = 128;
        private static readonly Color4 Black = new Color4(0, 0, 0, 1);

        private static MeshRenderer CreateRenderer() => new MeshRenderer(useSoftwareDevice: true);

        /// <summary>
        /// A small square on the unit sphere centred at a latitude and longitude (degrees), wound the way World
        /// winds its faces: (B − A) × (C − A) points into the sphere.
        /// </summary>
        private static (float[] Vertices, int[] Indices) Patch(float latitude, float longitude, float halfSize = 0.15f)
        {
            float lat = MathF.PI * latitude / 180f, lon = MathF.PI * longitude / 180f;
            Vector3 centre = new Vector3(MathF.Cos(lat) * MathF.Cos(lon), MathF.Cos(lat) * MathF.Sin(lon), MathF.Sin(lat));
            Vector3 east = new Vector3(-MathF.Sin(lon), MathF.Cos(lon), 0);
            Vector3 north = Vector3.Cross(centre, east);
            Vector3[] corners =
            {
                centre + halfSize * (-east - north), centre + halfSize * (east - north),
                centre + halfSize * (east + north), centre + halfSize * (-east + north),
            };

            List<int> indices = new List<int>();
            foreach ((int a, int b, int c) in new[] { (0, 1, 2), (0, 2, 3) })
            {
                Vector3 normal = Vector3.Cross(corners[b] - corners[a], corners[c] - corners[a]);
                if (Vector3.Dot(normal, centre) < 0)
                    indices.AddRange(new[] { a, b, c });
                else
                    indices.AddRange(new[] { a, c, b });
            }

            float[] vertices = new float[12];
            for (int i = 0; i < 4; i++)
                (vertices[3 * i], vertices[3 * i + 1], vertices[3 * i + 2]) = (corners[i].X, corners[i].Y, corners[i].Z);
            return (vertices, indices.ToArray());
        }

        private static Mesh RedPatch(float latitude, float longitude)
        {
            (float[] vertices, int[] indices) = Patch(latitude, longitude);
            float[] colors = new float[vertices.Length];
            for (int i = 0; i < colors.Length; i += 3)
                colors[i] = 1;
            return Mesh.FromColors(vertices, colors, indices);
        }

        private static (byte B, byte G, byte R) PixelAt(byte[] image, int x, int y)
        {
            int i = (y * Size + x) * 4;
            return (image[i], image[i + 1], image[i + 2]);
        }

        /// <summary>The average position of the pure-red pixels, or null if there are none.</summary>
        private static (float X, float Y)? RedCentroid(byte[] image)
        {
            float sumX = 0, sumY = 0;
            int count = 0;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    (byte b, byte g, byte r) = PixelAt(image, x, y);
                    if (r > 200 && g < 50 && b < 50)
                    {
                        sumX += x;
                        sumY += y;
                        count++;
                    }
                }
            return count == 0 ? null : (sumX / count, sumY / count);
        }

        [TestMethod]
        public void RendersTheDefaultTetrahedronInTheCentre()
        {
            using MeshRenderer renderer = CreateRenderer();
            byte[] image = renderer.RenderToImage(Size, Size, Black);

            Assert.AreEqual(Size * Size * 4, image.Length);
            Assert.AreNotEqual((byte)0, PixelAt(image, Size / 2, Size / 2).R, "Centre should show the mesh.");
            Assert.AreEqual(((byte)0, (byte)0, (byte)0), PixelAt(image, 0, 0), "Corner should show the background.");
        }

        [TestMethod]
        public void PatchUnderTheCameraIsInTheCentre()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(0, 0);

            (float x, float y) = RedCentroid(renderer.RenderToImage(Size, Size, Black)).Value;
            Assert.AreEqual(Size / 2f, x, 1.5f);
            Assert.AreEqual(Size / 2f, y, 1.5f);
        }

        [TestMethod]
        public void NorthIsUp()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(20, 0);

            (float x, float y) = RedCentroid(renderer.RenderToImage(Size, Size, Black)).Value;
            Assert.AreEqual(Size / 2f, x, 1.5f);
            Assert.IsLessThan(Size / 2f - 10, y, "A patch north of the view centre should be above it (row 0 is the top).");
        }

        [TestMethod]
        public void EastIsRight()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(0, 20);

            (float x, float y) = RedCentroid(renderer.RenderToImage(Size, Size, Black)).Value;
            Assert.IsGreaterThan(Size / 2f + 10, x, "A patch east of the view centre should be right of it.");
            Assert.AreEqual(Size / 2f, y, 1.5f);
        }

        [TestMethod]
        [DataRow(45f, 90f)]
        [DataRow(-60f, -135f)]
        [DataRow(90f, 0f)]
        public void CameraLatitudeAndLongitudeAreTheViewCentre(float latitude, float longitude)
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(latitude, longitude);
            renderer.Camera.Latitude = latitude;
            renderer.Camera.Longitude = longitude;

            (float x, float y) = RedCentroid(renderer.RenderToImage(Size, Size, Black)).Value;
            Assert.AreEqual(Size / 2f, x, 1.5f);
            Assert.AreEqual(Size / 2f, y, 1.5f);
        }

        [TestMethod]
        public void FacesAreCulledFromBehind()
        {
            // World's winding makes faces visible from outside the sphere. From the far side, looking through the
            // centre, the same patch shows its back and must not be drawn.
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(0, 0);
            renderer.Camera.Longitude = 180;

            Assert.IsNull(RedCentroid(renderer.RenderToImage(Size, Size, Black)));
        }

        [TestMethod]
        public void ModelTransformMovesTheMesh()
        {
            // Rotating +90° about X takes the patch on +Y (longitude 90) to +Z, the north pole.
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(0, 90);
            renderer.ModelTransform = Matrix4x4.CreateRotationX(MathF.PI / 2);
            renderer.Camera.Latitude = 90;

            (float x, float y) = RedCentroid(renderer.RenderToImage(Size, Size, Black)).Value;
            Assert.AreEqual(Size / 2f, x, 1.5f);
            Assert.AreEqual(Size / 2f, y, 1.5f);
        }

        [TestMethod]
        public void TexturedMeshShowsItsTexture()
        {
            (float[] vertices, int[] indices) = Patch(0, 0);
            float[] coordinates = { 0, 1, 1, 1, 1, 0, 0, 0 };
            byte[] green = new byte[2 * 2 * 4];
            for (int i = 0; i < green.Length; i += 4)
                (green[i], green[i + 1], green[i + 2], green[i + 3]) = (0, 255, 0, 255);

            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = Mesh.FromCoordinates(vertices, coordinates, indices, green, 2, 2);

            byte[] image = renderer.RenderToImage(Size, Size, Black);
            Assert.AreEqual(((byte)0, (byte)255, (byte)0), PixelAt(image, Size / 2, Size / 2));
        }

        [TestMethod]
        public void SwapChainIsCreatedOnTheFirstNonEmptyResize()
        {
            using MeshRenderer renderer = CreateRenderer();
            int created = 0;
            renderer.SwapChainCreated += (sender, e) => created++;

            renderer.Resize(0, 0, 1, 1);
            Assert.AreEqual(0, created);
            Assert.IsFalse(renderer.IsReady);

            renderer.Resize(100, 50, 1.5f, 1.5f);
            Assert.AreEqual(1, created);
            Assert.IsTrue(renderer.IsReady);
            Assert.AreEqual(150u, renderer.SwapChain.Description1.Width);
            Assert.AreEqual(75u, renderer.SwapChain.Description1.Height);

            renderer.Resize(200, 100, 1, 1);
            Assert.AreEqual(1, created, "Resizing reuses the swap chain.");
            Assert.AreEqual(200u, renderer.SwapChain.Description1.Width);
        }

        [TestMethod]
        public void RenderToImageRejectsEmptySizes()
        {
            using MeshRenderer renderer = CreateRenderer();
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => renderer.RenderToImage(0, 10, Black));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => renderer.RenderToImage(10, 0, Black));
        }
    }
}
