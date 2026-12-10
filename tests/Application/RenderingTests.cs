using System;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.Rendering;
using Vortice.Mathematics;

namespace Platosphere.Application.Tests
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
        [DataRow(12.0, 0.0)]
        [DataRow(0.0, 12.0)]
        [DataRow(-9.0, -7.0)]
        public void Drag_MovesTheSurfaceWithThePointer(double right, double down)
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(0, 0);
            renderer.Resize(Size, Size, 1, 1);

            renderer.Drag(right, down);

            (float x, float y) = RedCentroid(renderer.RenderToImage(Size, Size, Black)).Value;
            Assert.AreEqual(Size / 2f + right, x, 1.5, "the patch under the pointer moves across with it");
            Assert.AreEqual(Size / 2f + down, y, 1.5, "and up or down with it");
        }

        [TestMethod]
        public void Drag_StopsAtThePolesAndWrapsLongitude()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Resize(Size, Size, 1, 1);
            renderer.Camera.Longitude = 170;

            renderer.Drag(-1000, 1000); // Far east and far north.

            Assert.AreEqual(90f, renderer.Camera.Latitude);
            Assert.IsTrue(renderer.Camera.Longitude >= -180 && renderer.Camera.Longitude < 180, $"longitude {renderer.Camera.Longitude} wraps");
        }

        [TestMethod]
        public void Drag_ScalesWithTheDistanceToTheSurface()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Resize(Size, Size, 1, 1);
            renderer.Drag(10, 0);
            float far = -renderer.Camera.Longitude;

            renderer.Camera.Longitude = 0;
            renderer.Camera.Radius = renderer.Camera.MinRadius;
            renderer.Drag(10, 0);
            float near = -renderer.Camera.Longitude;

            Assert.IsGreaterThan(0f, near);
            Assert.IsLessThan(far / 100, near, "close to the surface, the same drag turns the world far less");
        }

        [TestMethod]
        public void Drag_BeforeTheViewHasASize_DoesNothing()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Drag(50, 50);
            Assert.AreEqual((0f, 0f), (renderer.Camera.Latitude, renderer.Camera.Longitude));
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

        /// <summary>
        /// A whole textured world seen from above the date line. The texture is red within 90° of the date line and
        /// green elsewhere, so a triangle that interpolated back across the map would show a streak of green.
        /// </summary>
        [TestMethod]
        [DataRow(Platosphere.Core.Model.World.Geometry.Icosahedron)]
        [DataRow(Platosphere.Core.Model.World.Geometry.Projection)]
        public void TexturedWorld_ShowsNoSeamAtTheDateLine(Platosphere.Core.Model.World.Geometry geometry)
        {
            Platosphere.Core.Model.World.World world = Platosphere.Core.Model.World.World.Create(geometry, 4);
            (float[] vertices, float[] coordinates, int[] indices) = world.GetTexturedBuffers();
            const int textureWidth = 64, textureHeight = 32;
            byte[] texture = new byte[textureWidth * textureHeight * 4];
            for (int i = 0; i < textureWidth * textureHeight; i++)
            {
                int column = i % textureWidth;
                bool nearDateLine = column < textureWidth / 4 || column >= textureWidth * 3 / 4;
                (texture[4 * i], texture[4 * i + 1], texture[4 * i + 2], texture[4 * i + 3]) = (0, nearDateLine ? (byte)0 : (byte)255, nearDateLine ? (byte)255 : (byte)0, 255);
            }

            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = Mesh.FromCoordinates(vertices, coordinates, indices, texture, textureWidth, textureHeight);
            renderer.Camera.Longitude = 180;
            byte[] image = renderer.RenderToImage(Size, Size, Black);

            // The middle of the view is within 60° of the date line, so it's all red.
            int greenish = 0;
            for (int y = Size * 3 / 8; y < Size * 5 / 8; y++)
                for (int x = Size * 3 / 8; x < Size * 5 / 8; x++)
                    if (PixelAt(image, x, y).G > 32)
                        greenish++;
            Assert.AreEqual(0, greenish, "no part of the map is smeared across the date line");
            Assert.IsGreaterThan(200, (int)PixelAt(image, Size / 2, Size / 2).R);

            renderer.Camera.Longitude = 0;
            Assert.IsGreaterThan(200, (int)PixelAt(renderer.RenderToImage(Size, Size, Black), Size / 2, Size / 2).G, "and green on the other side");
        }

        /// <summary>
        /// Relief on the unit sphere, 64 × 32 heights, rising steadily towards the east (or the north) by
        /// <paramref name="rise"/> per radian of the equator; 0 for level ground.
        /// </summary>
        private static Relief Ramp(float rise, bool northward = false)
        {
            const int width = 64, height = 32;
            ushort[] heights = new ushort[width * height];
            if (rise == 0)
                return new Relief(heights, width, height, 0, 1, Vector3.One);
            for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                    heights[row * width + column] = (ushort)Math.Round(65535.0 * (northward ? height - 1 - row : column) / ((northward ? height : width) - 1));
            // The ramp spans 2π radians east to west, or π south to north.
            float range = MathF.Abs(rise) * (northward ? MathF.PI : 2 * MathF.PI) * ((northward ? height : width) - 1) / (northward ? height : width);
            return new Relief(heights, width, height, 0, range, Vector3.One);
        }

        private static Mesh GreyPatch(Relief relief)
        {
            (float[] vertices, int[] indices) = Patch(0, 0);
            float[] colors = new float[vertices.Length];
            Array.Fill(colors, 0.5f);
            return Mesh.FromColors(vertices, colors, indices, relief);
        }

        private static int CentreBrightness(MeshRenderer renderer) => PixelAt(renderer.RenderToImage(Size, Size, Black), Size / 2, Size / 2).G;

        [TestMethod]
        public void Relief_LeavesLevelGroundItsColour()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = GreyPatch(Ramp(0));
            int level = CentreBrightness(renderer);

            renderer.Mesh = GreyPatch(null);
            Assert.AreEqual(CentreBrightness(renderer), level, 1);
        }

        [TestMethod]
        public void Relief_LightsSlopesFacingTheNorthWest()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = GreyPatch(null);
            int level = CentreBrightness(renderer);

            // Ground rising to the east faces west, towards the light; rising to the north, it faces south, away.
            renderer.Mesh = GreyPatch(Ramp(0.5f));
            int facingWest = CentreBrightness(renderer);
            renderer.Mesh = GreyPatch(Ramp(0.5f, northward: true));
            int facingSouth = CentreBrightness(renderer);

            // A slope of 1 in 2 tilts the ground 26.6°: 1.21 times as bright facing the light, 0.58 times facing away.
            Assert.AreEqual(level * 1.21, facingWest, 4);
            Assert.AreEqual(level * 0.58, facingSouth, 4);
        }

        [TestMethod]
        public void Relief_IsExaggeratedOnRequest()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = GreyPatch(Ramp(0.25f, northward: true));
            int real = CentreBrightness(renderer);

            renderer.ReliefExaggeration = 2; // As steep as a slope of 1 in 2.
            Assert.IsLessThan(real - 10, CentreBrightness(renderer));
            renderer.Mesh = GreyPatch(Ramp(0.5f, northward: true));
            renderer.ReliefExaggeration = 1;
            int twiceAsSteep = CentreBrightness(renderer);
            renderer.Mesh = GreyPatch(Ramp(0.25f, northward: true));
            renderer.ReliefExaggeration = 2;
            Assert.AreEqual(twiceAsSteep, CentreBrightness(renderer), 1);
        }

        [TestMethod]
        public void Relief_ShadesTexturesToo()
        {
            (float[] vertices, int[] indices) = Patch(0, 0);
            float[] coordinates = { 0, 1, 1, 1, 1, 0, 0, 0 };
            byte[] grey = new byte[2 * 2 * 4];
            Array.Fill(grey, (byte)128);

            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = Mesh.FromCoordinates(vertices, coordinates, indices, grey, 2, 2);
            int level = CentreBrightness(renderer);
            renderer.Mesh = Mesh.FromCoordinates(vertices, coordinates, indices, grey, 2, 2, Ramp(0.5f, northward: true));

            Assert.AreEqual(level * 0.58, CentreBrightness(renderer), 4);
        }

        /// <summary>
        /// Ground that rises and falls once around the equator (a sine of longitude), so it slopes across the date
        /// line. A pixel there whose neighbours' longitudes wrap would sample the heights as if far away, and lose
        /// its slope: a line of level-looking ground.
        /// </summary>
        [TestMethod]
        public void Relief_ShowsNoSeamAtTheDateLine()
        {
            const int width = 256, height = 128;
            ushort[] heights = new ushort[width * height];
            for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                    heights[row * width + column] = (ushort)Math.Round(32767.5 * (1 + Math.Sin(((column + 0.5) / width * 2 - 1) * Math.PI)));
            Platosphere.Core.Model.World.World world = Platosphere.Core.Model.World.World.Create(Platosphere.Core.Model.World.Geometry.Icosahedron, 5);
            float[] vertices = world.GetVertexBuffer(), colors = new float[vertices.Length];
            Array.Fill(colors, 0.5f);

            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = Mesh.FromColors(vertices, colors, world.GetIndexBuffer(), new Relief(heights, width, height, 0, 1, Vector3.One));
            // Pixels are shaded in 2 × 2 groups, and the line only shows in a group it crosses, so look from a few
            // longitudes about half a pixel apart.
            foreach (float longitude in new[] { 180f, 180.5f, 181f, 181.5f, 182f })
            {
                renderer.Camera.Longitude = longitude;
                byte[] image = renderer.RenderToImage(Size, Size, Black);

                // The slope is steepest at the date line, so the brightness varies slowly there: every column near
                // the middle is close to its neighbours.
                for (int x = Size / 2 - 6; x < Size / 2 + 6; x++)
                    Assert.AreEqual(PixelAt(image, x + 1, Size / 2).G, PixelAt(image, x, Size / 2).G, 3, $"columns {x} and {x + 1} from {longitude}°");
                Assert.AreNotEqual(128, PixelAt(image, Size / 2, Size / 2).G, 3, "and the ground there is lit as sloping");
            }
        }

        [TestMethod]
        public void Relief_RefusesBadHeights()
        {
            Assert.ThrowsExactly<ArgumentException>(() => new Relief(new ushort[5], 2, 2, 0, 1, Vector3.One));
            Assert.ThrowsExactly<ArgumentException>(() => new Relief(new ushort[Mesh.MaxTextureSize + 1], Mesh.MaxTextureSize + 1, 1, 0, 1, Vector3.One));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Relief(new ushort[4], 2, 2, 1, 1, Vector3.One));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Relief(new ushort[4], 2, 2, 0, 1, new Vector3(1, 0, 1)));
        }

        [TestMethod]
        public void TexturesLargerThanTheDeviceLimit_AreRefused()
        {
            (float[] vertices, int[] indices) = Patch(0, 0);
            Assert.ThrowsExactly<ArgumentException>(() => Mesh.FromCoordinates(vertices, new float[8], indices,
                new byte[(Mesh.MaxTextureSize + 1) * 4], Mesh.MaxTextureSize + 1, 1));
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
        public void DefaultConstructorUsesTheGpuOrFallsBackToSoftware()
        {
            using MeshRenderer renderer = new MeshRenderer();
            Assert.AreNotEqual((byte)0, PixelAt(renderer.RenderToImage(Size, Size, Black), Size / 2, Size / 2).R);
        }

        [TestMethod]
        public void NoMeshDrawsOnlyTheBackground()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = null;

            byte[] image = renderer.RenderToImage(Size, Size, new Color4(0, 0, 1, 1));
            Assert.AreEqual(((byte)255, (byte)0, (byte)0), PixelAt(image, Size / 2, Size / 2), "blue, in BGR order");
        }

        [TestMethod]
        public void PortraitTargetsKeepTheMeshUndistorted()
        {
            // Narrower than tall widens the vertical field of view; a square patch must still come out square.
            const int width = 64, height = 160;
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(0, 0);

            byte[] image = renderer.RenderToImage(width, height, Black);
            int left = width, right = -1, top = height, bottom = -1;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (image[(y * width + x) * 4 + 2] > 200)
                        (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));

            Assert.IsGreaterThan(0, right - left, "the patch should be visible");
            Assert.AreEqual(right - left, bottom - top, 1.5f);
            Assert.AreEqual(width / 2f, (left + right + 1) / 2f, 1.5f);
            Assert.AreEqual(height / 2f, (top + bottom + 1) / 2f, 1.5f);
        }

        [TestMethod]
        public void UpdateFrameDrawsOnceThereIsASwapChain()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.UpdateFrame(Black); // Nothing to draw into yet: does nothing.

            renderer.Resize(64, 64, 1, 1);
            renderer.UpdateFrame(Black);
            renderer.UpdateFrame(Black);
            Assert.IsTrue(renderer.IsReady);
        }

        [TestMethod]
        public void ResizingToTheSameSizeKeepsTheSwapChain()
        {
            using MeshRenderer renderer = CreateRenderer();
            int created = 0;
            renderer.SwapChainCreated += (sender, e) => created++;
            renderer.Resize(100, 50, 1, 1);
            Vortice.DXGI.IDXGISwapChain1 swapChain = renderer.SwapChain;

            renderer.Resize(100, 50, 1, 1);

            Assert.AreEqual(1, created);
            Assert.AreSame(swapChain, renderer.SwapChain);
            Assert.AreEqual(100u, renderer.SwapChain.Description1.Width);
        }

        [TestMethod]
        public void MeshFactoriesValidateTheirArrays()
        {
            float[] vertices = { 0, 0, 0, 1, 0, 0, 0, 1, 0 };
            int[] indices = { 0, 1, 2 };
            Assert.ThrowsExactly<ArgumentException>(() => Mesh.FromColors(vertices, new float[6], indices));

            byte[] pixels = new byte[2 * 2 * 4];
            Assert.ThrowsExactly<ArgumentException>(() => Mesh.FromCoordinates(vertices, new float[4], indices, pixels, 2, 2), "one coordinate pair short");
            Assert.ThrowsExactly<ArgumentException>(() => Mesh.FromCoordinates(vertices, new float[6], indices, pixels, 2, 3), "texture size doesn't match the pixels");
            Assert.ThrowsExactly<ArgumentException>(() => Mesh.FromCoordinates(vertices, new float[6], indices, pixels, 0, 4), "empty texture");

            Mesh mesh = Mesh.FromCoordinates(vertices, new float[6], indices, pixels, 2, 2);
            Assert.AreEqual(MeshType.Textured, mesh.Type);
            Assert.AreEqual(3, mesh.VertexCount);
            Assert.AreEqual(3, mesh.IndexCount);
        }

        [TestMethod]
        public void CameraRadiusNeverGoesBelowTheMinimum()
        {
            OrbitalCamera camera = new OrbitalCamera() { Radius = 10 };

            camera.Radius = 1; // Below the default minimum of 2: ignored.
            Assert.AreEqual(10f, camera.Radius);

            camera.MinRadius = 12; // Raising the minimum past the radius pulls the camera out.
            Assert.AreEqual(12f, camera.Radius);

            camera.MinRadius = 5; // Lowering it leaves the camera where it is.
            Assert.AreEqual(12f, camera.Radius);
        }

        [TestMethod]
        public void TheDevice_IsCreatedOnFirstUse_AndReleasedOnDispose()
        {
            MeshRenderer renderer = CreateRenderer();
            Assert.IsFalse(renderer.HasDevice, "XAML may create views it never shows: they mustn't cost a device");

            renderer.Mesh = RedPatch(0, 0); // Kept until the device exists.
            Assert.IsFalse(renderer.HasDevice);

            byte[] pixels = renderer.RenderToImage(Size, Size, Black);
            Assert.IsTrue(renderer.HasDevice);
            Assert.AreEqual(255, pixels[(Size / 2 * Size + Size / 2) * 4 + 2], "the mesh set before the device existed is drawn");

            renderer.Dispose();
            Assert.IsFalse(renderer.HasDevice);
            Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.RenderToImage(Size, Size, Black));
            Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.Resize(10, 10, 1, 1));
        }

        [TestMethod]
        public void MeshBoundingRadius_IsTheFurthestVertex()
        {
            int[] indices = { 0, 1, 2 };
            Assert.AreEqual(5f, Mesh.FromColors(new float[] { 3, 4, 0, -1, 0, 0, 0, 0, 2 }, new float[9], indices).BoundingRadius, 1e-6f);
            Assert.AreEqual(13f, Mesh.FromCoordinates(new float[] { 0, 5, -12, 1, 0, 0, 0, 1, 0 }, new float[6], indices, new byte[4], 1, 1).BoundingRadius, 1e-6f);
        }

        [TestMethod]
        public void SettingAMesh_KeepsTheCameraOutsideIt()
        {
            using MeshRenderer renderer = CreateRenderer();
            int[] indices = { 0, 1, 2 };
            Mesh planet = Mesh.FromColors(new float[] { 6400, 0, 0, 0, 6390, 0, 0, 0, 6380 }, new float[9], indices);

            renderer.Camera.Radius = 4;
            renderer.Mesh = planet;

            float expected = 6400 * (1 + MeshRenderer.SurfaceClearance);
            Assert.AreEqual(expected, renderer.Camera.MinRadius, 1e-2f);
            Assert.AreEqual(expected, renderer.Camera.Radius, 1e-2f, "a camera inside the new mesh is moved out");

            renderer.Camera.Radius = 6000;
            Assert.AreEqual(expected, renderer.Camera.Radius, 1e-2f, "and can't be moved back in");

            // The furthest is MaxDistance radii: about 30,000 km for a planet.
            Assert.AreEqual(6400 * MeshRenderer.MaxDistance, renderer.Camera.MaxRadius, 1e-1f);
            Assert.AreEqual(30100f, renderer.Camera.MaxRadius, 50f);
            renderer.Camera.Radius = 1e9f;
            Assert.AreEqual(renderer.Camera.MaxRadius, renderer.Camera.Radius, "further stops at the maximum");

            // A smaller mesh lowers the range and brings the camera within it.
            renderer.Mesh = Mesh.FromColors(new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, new float[9], indices);
            Assert.AreEqual(1 + MeshRenderer.SurfaceClearance, renderer.Camera.MinRadius, 1e-6f);
            Assert.AreEqual(MeshRenderer.MaxDistance, renderer.Camera.MaxRadius, 1e-6f);
            Assert.AreEqual(MeshRenderer.MaxDistance, renderer.Camera.Radius, 1e-6f);

            // And a larger one again pulls it out past the old maximum.
            renderer.Mesh = planet;
            Assert.AreEqual(expected, renderer.Camera.Radius, 1e-2f);
        }

        [TestMethod]
        public void CameraRadiusStopsAtTheMaximum_AndTheRangeCanMoveEitherWay()
        {
            OrbitalCamera camera = new OrbitalCamera() { Radius = 10 };
            camera.MaxRadius = 8;
            Assert.AreEqual(8f, camera.Radius, "lowering the maximum past the radius pulls the camera in");
            camera.Radius = 9;
            Assert.AreEqual(8f, camera.Radius);

            camera.SetRadiusRange(100, 200); // Entirely above the old range.
            Assert.AreEqual((100f, 200f, 100f), (camera.MinRadius, camera.MaxRadius, camera.Radius));
            camera.Radius = 200;
            camera.SetRadiusRange(1, 3); // Entirely below it.
            Assert.AreEqual((1f, 3f, 3f), (camera.MinRadius, camera.MaxRadius, camera.Radius));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => camera.SetRadiusRange(5, 4));
        }

        [TestMethod]
        public void Zoom_ClosesInOnTheSurface_AndStaysInRange()
        {
            using MeshRenderer renderer = CreateRenderer(); // The default tetrahedron: radius 1.
            renderer.Camera.Radius = 3;

            renderer.Zoom(1);
            Assert.AreEqual(1 + 2 * MeshRenderer.ZoomStep, renderer.Camera.Radius, 1e-5f, "a notch takes a fifth off the height above the surface");
            renderer.Zoom(-1);
            Assert.AreEqual(3f, renderer.Camera.Radius, 1e-5f, "and the opposite notch puts it back");

            renderer.Zoom(1000);
            Assert.AreEqual(renderer.Camera.MinRadius, renderer.Camera.Radius, 1e-5f);
            renderer.Zoom(-1000);
            Assert.AreEqual(renderer.Camera.MaxRadius, renderer.Camera.Radius, 1e-5f);
        }

        [TestMethod]
        public void CameraReportsPropertyChangesOnce()
        {
            OrbitalCamera camera = new OrbitalCamera();
            System.Collections.Generic.List<string> changed = new System.Collections.Generic.List<string>();
            camera.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);

            camera.Latitude = 30;
            camera.Latitude = 30;
            camera.Latitude = 120; // Clamped to 90.
            camera.FocusX = 1;
            camera.LockToFocus = false;

            CollectionAssert.AreEqual(new[] { "Latitude", "Latitude", "FocusX", "LockToFocus" }, changed);
            Assert.AreEqual(90f, camera.Latitude);
        }

        [TestMethod]
        public void MovingTheFocusMovesTheView()
        {
            // Focus 0.3 east of the centre: the patch at 0/0 is now west of the view centre, i.e. left.
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(0, 0);
            renderer.Camera.FocusY = 0.3f;

            (float x, float y) = RedCentroid(renderer.RenderToImage(Size, Size, Black)).Value;
            Assert.IsLessThan(Size / 2f - 5, x);
            Assert.AreEqual(Size / 2f, y, 1.5f);
        }

        [TestMethod]
        public void FreeLookCameraFollowsItsOwnDirection()
        {
            using MeshRenderer renderer = CreateRenderer();
            renderer.Mesh = RedPatch(0, 0);
            renderer.Camera.LockToFocus = false;

            // Unlocked, the camera at (4, 0, 0) looks outward along +X, away from the world.
            Assert.IsNull(RedCentroid(renderer.RenderToImage(Size, Size, Black)));

            // Turning half a circle (yaw about Y) points it back at the world.
            renderer.Camera.Rotate(0, 0, MathF.PI);
            (float x, float y) = RedCentroid(renderer.RenderToImage(Size, Size, Black)).Value;
            Assert.AreEqual(Size / 2f, x, 1.5f);
            Assert.AreEqual(Size / 2f, y, 1.5f);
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
