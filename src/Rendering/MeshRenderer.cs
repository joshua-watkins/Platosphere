using System;
using System.ComponentModel;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Platosphere.Rendering
{
    /// <summary>
    /// Renders a <see cref="Mesh"/> with Direct3D 11. It draws either to a composition swap chain, which the host
    /// attaches to its own surface (see <see cref="SwapChainCreated"/>), or off-screen with <see cref="RenderToImage"/>.
    /// </summary>
    public sealed class MeshRenderer : INotifyPropertyChanged, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct ModelViewProjection
        {
            public Matrix4x4 Model;
            public Matrix4x4 View;
            public Matrix4x4 Projection;
        }

        /// <summary>The pixel shaders' relief settings; laid out as Relief.hlsl's ReliefConstants.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct ReliefConstants
        {
            public Vector3 Radii;
            public float Enabled;
            public float HeightMinimum;
            public float HeightRange;
            public Vector2 Size;
            public float Exaggeration;
            public Vector3 LightDirection;
        }

        /// <summary>
        /// Where relief is lit from, in (east, north, up) at each point: the north-west, 45° above the horizon, as
        /// shaded relief maps are by convention (light from the top left reads as raised, not sunken).
        /// </summary>
        private static readonly Vector3 ReliefLight = Vector3.Normalize(new Vector3(-1, 1, MathF.Sqrt(2)));

        private const int ColoredVertexStride = sizeof(float) * 6;
        private const int TexturedVertexStride = sizeof(float) * 5; // Position (3) + texture coordinates (2).
        private const Format BackBufferFormat = Format.B8G8R8A8_UNorm;
        private const Format DepthFormat = Format.D24_UNorm_S8_UInt;
        private const uint BackBufferCount = 2;

        private readonly bool useSoftwareDevice;
        private ID3D11Device device;
        private ID3D11DeviceContext context;

        private IDXGISwapChain1 swapChain;
        private ID3D11RenderTargetView renderTarget;
        private ID3D11DepthStencilView depthStencil;

        private ID3D11Buffer constantBuffer;
        private ModelViewProjection constants;

        private ID3D11VertexShader colorVertexShader;
        private ID3D11PixelShader colorPixelShader;
        private ID3D11InputLayout colorInputLayout;

        private ID3D11VertexShader coordVertexShader;
        private ID3D11PixelShader coordPixelShader;
        private ID3D11InputLayout coordInputLayout;
        private ID3D11SamplerState samplerState;
        private ID3D11ShaderResourceView textureView;
        private ID3D11ShaderResourceView reliefView;
        private ID3D11Buffer reliefBuffer;

        private ID3D11Buffer vertexBuffer;
        private ID3D11Buffer indexBuffer;
        private uint indexCount;

        private int pixelWidth;
        private int pixelHeight;
        private float scaleX = 1;
        private float scaleY = 1;

        /// <summary>Creates a renderer on the default hardware device.</summary>
        public MeshRenderer() : this(useSoftwareDevice: false)
        {
        }

        /// <summary>
        /// Creates a renderer. With <paramref name="useSoftwareDevice"/>, it uses the WARP software rasterizer instead
        /// of the GPU, which gives the same result on every machine (used by the tests).
        /// </summary>
        public MeshRenderer(bool useSoftwareDevice)
        {
            // The device is created when it's first needed (EnsureDevice), so a renderer that's never shown costs
            // nothing: XAML can create a view more than once for the same tab.
            this.useSoftwareDevice = useSoftwareDevice;

            Camera = new OrbitalCamera();

            float[] tetrahedronVertices =
            {
                                 0.0f,                  0.0f,         1.0f,
                -MathF.Sqrt(2.0f / 9.0f), -MathF.Sqrt(2.0f / 3.0f), -1.0f / 3.0f,
                 MathF.Sqrt(8.0f / 9.0f),                  0.0f, -1.0f / 3.0f,
                -MathF.Sqrt(2.0f / 9.0f),  MathF.Sqrt(2.0f / 3.0f), -1.0f / 3.0f
            };
            float[] tetrahedronColors =
            {
                1.0f, 1.0f, 1.0f,
                1.0f, 0.0f, 0.0f,
                0.0f, 1.0f, 0.0f,
                0.0f, 0.0f, 1.0f
            };
            int[] tetrahedronIndices =
            {
                0, 1, 3,
                0, 2, 1,
                0, 3, 2,
                1, 2, 3
            };
            Mesh = Mesh.FromColors(tetrahedronVertices, tetrahedronColors, tetrahedronIndices);
        }

        /// <summary>True once the swap chain exists and has a non-empty size to draw into.</summary>
        public bool IsReady => renderTarget != null;

        /// <summary>
        /// The size of the view in physical pixels, as last given to <see cref="Resize"/>: what a picture of the view
        /// as shown is drawn at. Zero before the first resize.
        /// </summary>
        public int PixelWidth => pixelWidth;
        public int PixelHeight => pixelHeight;

        /// <summary>
        /// The swap chain <see cref="UpdateFrame"/> presents to, or null before the first non-empty
        /// <see cref="Resize"/>. It's created for composition: the host attaches it to its surface (for example,
        /// a WinUI SwapChainPanel) when <see cref="SwapChainCreated"/> is raised.
        /// </summary>
        public IDXGISwapChain1 SwapChain => swapChain;

        /// <summary>
        /// Raised when a new swap chain is created: on the first non-empty resize, and again if the graphics device
        /// is lost and rebuilt. The host must attach <see cref="SwapChain"/> to its surface each time.
        /// </summary>
        public event EventHandler SwapChainCreated;

        private OrbitalCamera camera;
        public OrbitalCamera Camera
        {
            get => camera;
            set => SetField(ref camera, value);
        }

        /// <summary>
        /// How far above a mesh's highest point the camera must stay, as a fraction of the mesh's bounding radius:
        /// 0.2%, about 13 km for an Earth-sized world. Closer, the near clipping plane starts cutting the surface.
        /// </summary>
        public const float SurfaceClearance = 0.002f;

        /// <summary>
        /// How far the camera can go from a mesh's centre, in multiples of its bounding radius: 30,000 km for an
        /// Earth-sized world (1.5 times the 20,000 km the view used to stop at), from where the whole world is small
        /// in the view.
        /// </summary>
        public const float MaxDistance = 30000f / 6378.137f;

        private Mesh mesh;
        /// <summary>
        /// The mesh to draw. Setting it keeps the camera outside it and within sight of it:
        /// <see cref="OrbitalCamera.MinRadius"/> becomes the mesh's bounding radius plus
        /// <see cref="SurfaceClearance"/>, <see cref="OrbitalCamera.MaxRadius"/> <see cref="MaxDistance"/> times that
        /// radius, and a camera outside that range is moved into it.
        /// </summary>
        public Mesh Mesh
        {
            get => mesh;
            set
            {
                if (value != mesh)
                {
                    mesh = value;
                    UpdateMesh();
                    if (mesh != null)
                        Camera.SetRadiusRange(mesh.BoundingRadius * (1 + SurfaceClearance), mesh.BoundingRadius * MaxDistance);
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// How many times steeper than real a mesh's <see cref="Mesh.Relief"/> is shaded; 1, the default, is true to
        /// scale.
        /// </summary>
        public float ReliefExaggeration { get; set; } = 1;

        /// <summary>Places the mesh in the scene (for example, the world's axial tilt). Identity by default.</summary>
        public Matrix4x4 ModelTransform { get; set; } = Matrix4x4.Identity;

        /// <summary>
        /// Resizes the swap chain, creating it the first time. Size is in device-independent pixels; scale is the
        /// host surface's composition scale (DPI scaling), so the swap chain itself is in physical pixels.
        /// </summary>
        public void Resize(double width, double height, float compositionScaleX, float compositionScaleY)
        {
            scaleX = compositionScaleX > 0 ? compositionScaleX : 1;
            scaleY = compositionScaleY > 0 ? compositionScaleY : 1;
            int newWidth = Math.Max(0, (int)Math.Round(width * scaleX));
            int newHeight = Math.Max(0, (int)Math.Round(height * scaleY));
            if (newWidth == pixelWidth && newHeight == pixelHeight && swapChain != null)
            {
                ApplyScaleTransform();
                return;
            }
            pixelWidth = newWidth;
            pixelHeight = newHeight;
            EnsureDevice();
            CreateSwapChain();
        }

        /// <summary>True once the Direct3D device exists: after the first resize or off-screen render, until disposed.</summary>
        internal bool HasDevice => device != null;

        private bool isDisposed;

        /// <summary>Creates the device and the mesh's buffers on first use.</summary>
        private void EnsureDevice()
        {
            ObjectDisposedException.ThrowIf(isDisposed, this);
            if (device != null)
                return;
            InitializeDevice();
            UpdateMesh();
        }

        /// <summary>Draws the scene to the swap chain and presents it.</summary>
        public void UpdateFrame(Color4 background)
        {
            if (!IsReady)
                return;

            Draw(renderTarget, depthStencil, pixelWidth, pixelHeight, background, Camera);

            Result result = swapChain.Present(1, PresentFlags.None);
            if (result == Vortice.DXGI.ResultCode.DeviceRemoved || result == Vortice.DXGI.ResultCode.DeviceReset)
                RecreateDevice();
            else
                result.CheckError();
        }

        /// <summary>
        /// Draws the scene off-screen and returns the pixels: 32-bit BGRA, top row first, 4 × <paramref name="width"/>
        /// bytes per row. Doesn't need or affect the swap chain. Seen through <paramref name="camera"/> if given,
        /// such as a fixed view for a picture, leaving <see cref="Camera"/> as it is; otherwise through
        /// <see cref="Camera"/>.
        /// </summary>
        public byte[] RenderToImage(int width, int height, Color4 background, OrbitalCamera camera = null)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
            EnsureDevice();

            Texture2DDescription targetDesc = new Texture2DDescription(
                BackBufferFormat, (uint)width, (uint)height, 1, 1, BindFlags.RenderTarget,
                ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None);
            Texture2DDescription stagingDesc = new Texture2DDescription(
                BackBufferFormat, (uint)width, (uint)height, 1, 1, BindFlags.None,
                ResourceUsage.Staging, CpuAccessFlags.Read, 1, 0, ResourceOptionFlags.None);

            using ID3D11Texture2D target = device.CreateTexture2D(in targetDesc);
            using ID3D11RenderTargetView targetView = device.CreateRenderTargetView(target, null);
            using ID3D11DepthStencilView depthView = CreateDepthStencil(width, height);
            using ID3D11Texture2D staging = device.CreateTexture2D(in stagingDesc);

            Draw(targetView, depthView, width, height, background, camera ?? Camera);
            context.OMSetRenderTargets((ID3D11RenderTargetView)null, null);
            context.CopyResource(staging, target);

            byte[] pixels = new byte[width * height * 4];
            MappedSubresource mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                // Rows in the mapped texture may be padded, so copy one row at a time.
                for (int row = 0; row < height; row++)
                    Marshal.Copy(mapped.DataPointer + (nint)(row * mapped.RowPitch), pixels, row * width * 4, width * 4);
            }
            finally
            {
                context.Unmap(staging, 0);
            }
            return pixels;
        }

        private void InitializeDevice()
        {
            DeviceCreationFlags creationFlags = DeviceCreationFlags.BgraSupport;
#if DEBUG
            if (D3D11.SdkLayersAvailable())
                creationFlags |= DeviceCreationFlags.Debug;
#endif
            FeatureLevel[] featureLevels =
            {
                FeatureLevel.Level_11_1,
                FeatureLevel.Level_11_0
            };

            Result result = useSoftwareDevice ? Result.Fail
                : D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, creationFlags, featureLevels, out device, out context);
            if (result.Failure)
                result = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Warp, creationFlags, featureLevels, out device, out context);
            if (result.Failure)
                throw new InvalidOperationException("Could not initialize Direct3D!");

            LoadRenderResources();
        }

        /// <summary>
        /// Compiles a shader embedded in this assembly (see the project file). Pixel shaders get Relief.hlsl's
        /// shading put before their own code.
        /// </summary>
        private static ReadOnlyMemory<byte> CompileShader(string fileName, string profile)
        {
            string source = ReadShader(fileName);
            if (profile.StartsWith("ps_", StringComparison.Ordinal))
                source = ReadShader("Relief.hlsl") + "\n" + source;
            return Compiler.Compile(source, "main", fileName, profile, ShaderFlags.OptimizationLevel3, EffectFlags.None);
        }

        private static string ReadShader(string fileName)
        {
            using Stream stream = typeof(MeshRenderer).Assembly.GetManifestResourceStream("Shaders." + fileName)
                ?? throw new FileNotFoundException("The shader isn't embedded in the assembly.", fileName);
            using StreamReader reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private void LoadRenderResources()
        {
            constantBuffer = device.CreateBuffer((uint)Marshal.SizeOf<ModelViewProjection>(), BindFlags.ConstantBuffer);
            reliefBuffer = device.CreateBuffer((uint)Marshal.SizeOf<ReliefConstants>(), BindFlags.ConstantBuffer);

            {
                ReadOnlyMemory<byte> vsByteCode = CompileShader("ColorVertexShader.hlsl", "vs_5_0");
                colorVertexShader = device.CreateVertexShader(vsByteCode.Span);
                ReadOnlyMemory<byte> psByteCode = CompileShader("ColorPixelShader.hlsl", "ps_5_0");
                colorPixelShader = device.CreatePixelShader(psByteCode.Span);

                InputElementDescription[] vertexDesc =
                {
                    new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0),
                    new InputElementDescription("COLOR", 0, Format.R32G32B32_Float, 12, 0),
                };
                colorInputLayout = device.CreateInputLayout(vertexDesc, vsByteCode.Span);
            }

            {
                ReadOnlyMemory<byte> vsByteCode = CompileShader("CoordVertexShader.hlsl", "vs_5_0");
                coordVertexShader = device.CreateVertexShader(vsByteCode.Span);
                ReadOnlyMemory<byte> psByteCode = CompileShader("CoordPixelShader.hlsl", "ps_5_0");
                coordPixelShader = device.CreatePixelShader(psByteCode.Span);

                InputElementDescription[] vertexDesc =
                {
                    new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0),
                    // Must match the shader's semantic (TEXCOORD0) and follow the 12-byte position.
                    new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 12, 0),
                };
                coordInputLayout = device.CreateInputLayout(vertexDesc, vsByteCode.Span);

                // Wrap horizontally (longitude continues across the date line); clamp vertically, or the
                // filter would blend the north pole's row into the south pole's.
                samplerState = device.CreateSamplerState(new SamplerDescription(
                    Filter.MinMagMipLinear, TextureAddressMode.Wrap, TextureAddressMode.Clamp, TextureAddressMode.Clamp,
                    0.0f, 1, ComparisonFunction.Never, new Color4(0, 0, 0, 0), 0.0f, float.MaxValue));
            }
        }

        private void CreateSwapChain()
        {
            ReleaseViews();

            if (pixelWidth == 0 || pixelHeight == 0)
                return;

            bool created = false;
            if (swapChain == null)
            {
                SwapChainDescription1 description = new SwapChainDescription1(
                    (uint)pixelWidth, (uint)pixelHeight, BackBufferFormat, false, Usage.RenderTargetOutput, BackBufferCount,
                    Scaling.Stretch, SwapEffect.FlipSequential, AlphaMode.Ignore, SwapChainFlags.None);
                description.SampleDescription = new SampleDescription(1, 0);

                using (IDXGIDevice dxgiDevice = device.QueryInterface<IDXGIDevice>())
                using (IDXGIAdapter adapter = dxgiDevice.GetAdapter())
                using (IDXGIFactory2 factory = adapter.GetParent<IDXGIFactory2>())
                    swapChain = factory.CreateSwapChainForComposition(device, description, null);
                created = true;
            }
            else
            {
                swapChain.ResizeBuffers(BackBufferCount, (uint)pixelWidth, (uint)pixelHeight, Format.Unknown, SwapChainFlags.None).CheckError();
            }

            ApplyScaleTransform();
            using (ID3D11Texture2D backBuffer = swapChain.GetBuffer<ID3D11Texture2D>(0))
                renderTarget = device.CreateRenderTargetView(backBuffer, null);
            depthStencil = CreateDepthStencil(pixelWidth, pixelHeight);

            if (created)
                SwapChainCreated?.Invoke(this, EventArgs.Empty);
        }

        private void ApplyScaleTransform()
        {
            if (swapChain == null)
                return;
            // The swap chain is sized in physical pixels; scale it back down to the host's DIPs.
            using IDXGISwapChain2 swapChain2 = swapChain.QueryInterface<IDXGISwapChain2>();
            swapChain2.MatrixTransform = Matrix3x2.CreateScale(1.0f / scaleX, 1.0f / scaleY);
        }

        private ID3D11DepthStencilView CreateDepthStencil(int width, int height)
        {
            Texture2DDescription depthStencilDesc = new Texture2DDescription(
                DepthFormat, (uint)width, (uint)height, 1, 1, BindFlags.DepthStencil,
                ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None);
            using ID3D11Texture2D depthStencilBuffer = device.CreateTexture2D(in depthStencilDesc);
            return device.CreateDepthStencilView(depthStencilBuffer, null);
        }

        private static Matrix4x4 CreateProjection(int width, int height)
            => Matrix4x4.Transpose(Matrix4x4.CreatePerspectiveFieldOfView(FieldOfViewY(width, height), (float)width / height, 0.01f, 1000000.0f));

        /// <summary>The vertical field of view, in radians: 45°, widened for a target taller than it's wide.</summary>
        private static float FieldOfViewY(int width, int height)
        {
            float aspectRatio = (float)width / height;
            float fovAngleY = MathF.PI / 4;
            if (aspectRatio < 1.0f)
                fovAngleY /= aspectRatio;
            return MathF.Min(fovAngleY, MathF.PI * 0.95f); // Very narrow targets would otherwise exceed 180°.
        }

        /// <summary>How much closer to the surface one step of <see cref="Zoom"/> (a mouse wheel notch) brings the camera.</summary>
        public const float ZoomStep = 0.8f;

        /// <summary>
        /// Moves the camera closer to the mesh's surface (positive <paramref name="steps"/>) or further away
        /// (negative), each step <see cref="ZoomStep"/> times the height above the surface, so zooming slows as the
        /// ground gets near. Stays within the camera's range. Fractions of a step are allowed, for touchpads.
        /// </summary>
        public void Zoom(double steps)
        {
            if (Mesh == null)
                return;
            float surface = Mesh.BoundingRadius, height = Camera.Radius - surface;
            float radius = surface + height * MathF.Pow(ZoomStep, (float)steps);
            Camera.Radius = Math.Clamp(radius, Camera.MinRadius, Camera.MaxRadius);
        }

        /// <summary>
        /// Turns the world as if dragged by the pointer, by <paramref name="right"/> and <paramref name="down"/>
        /// device-independent pixels in the view (see <see cref="Resize"/>): dragging right brings the world's
        /// western side into view, dragging down its northern side. A drag the full height of the world's disc turns
        /// it by about its angular size, so the point under the pointer roughly follows it near the centre.
        /// Latitude stops at the poles, and longitude wraps to stay from −180° to 180°. Like a desk globe,
        /// dragging sideways turns the world about its axis whatever the latitude.
        /// </summary>
        public void Drag(double right, double down)
        {
            if (pixelHeight == 0 || Mesh == null)
                return;
            // At the surface facing the camera, one pixel spans this many radians of the world.
            float worldRadius = Mesh.BoundingRadius, viewHeight = pixelHeight / scaleY;
            float surfaceDistance = MathF.Max(Camera.Radius - worldRadius, worldRadius * SurfaceClearance);
            float radiansPerPixel = 2 * surfaceDistance * MathF.Tan(FieldOfViewY(pixelWidth, pixelHeight) / 2) / viewHeight / worldRadius;
            float degreesPerPixel = radiansPerPixel * 180 / MathF.PI;

            Camera.Latitude += (float)down * degreesPerPixel;
            float longitude = Camera.Longitude - (float)right * degreesPerPixel;
            Camera.Longitude = longitude - 360 * MathF.Floor((longitude + 180) / 360);
        }

        private void ReleaseViews()
        {
            context?.OMSetRenderTargets((ID3D11RenderTargetView)null, null);
            renderTarget?.Dispose();
            renderTarget = null;
            depthStencil?.Dispose();
            depthStencil = null;
        }

        private void UpdateMesh()
        {
            vertexBuffer?.Dispose();
            vertexBuffer = null;
            indexBuffer?.Dispose();
            indexBuffer = null;
            textureView?.Dispose();
            textureView = null;
            reliefView?.Dispose();
            reliefView = null;
            indexCount = 0;

            if (Mesh == null || device == null)
                return; // Without a device yet, the buffers are made when it's created.

            if (Mesh.Relief is Relief relief)
                reliefView = CreateMippedTexture(Format.R16_UNorm, relief.Width, relief.Height, relief.Heights, sizeof(ushort));

            switch (Mesh.Type)
            {
                case MeshType.Colored:
                {
                    vertexBuffer = device.CreateBuffer(Mesh.VertexData, BindFlags.VertexBuffer);
                    indexBuffer = device.CreateBuffer(Mesh.IndexData, BindFlags.IndexBuffer);
                    indexCount = (uint)Mesh.IndexCount;
                    break;
                }
                case MeshType.Textured:
                {
                    vertexBuffer = device.CreateBuffer(Mesh.VertexData, BindFlags.VertexBuffer);
                    indexBuffer = device.CreateBuffer(Mesh.IndexData, BindFlags.IndexBuffer);
                    indexCount = (uint)Mesh.IndexCount;

                    textureView = CreateMippedTexture(Format.B8G8R8A8_UNorm, Mesh.TextureWidth, Mesh.TextureHeight, Mesh.TexturePixels, 4);
                    break;
                }
            }
        }

        /// <summary>
        /// A texture with a full chain of mipmaps: a map is usually far larger than the view, and sampling it without
        /// them shimmers as the camera moves. GenerateMips needs the texture to be a render target.
        /// </summary>
        private ID3D11ShaderResourceView CreateMippedTexture<T>(Format format, int width, int height, T[] data, int bytesPerTexel)
            where T : unmanaged
        {
            Texture2DDescription description = new Texture2DDescription(
                format, (uint)width, (uint)height, 1, 0,
                BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None,
                1, 0, ResourceOptionFlags.GenerateMips);
            ID3D11ShaderResourceView view;
            using (ID3D11Texture2D texture = device.CreateTexture2D(in description))
            {
                context.UpdateSubresource<T>(data, texture, 0, (uint)(width * bytesPerTexel));
                view = device.CreateShaderResourceView(texture, null);
            }
            context.GenerateMips(view);
            return view;
        }

        /// <summary>Clears the target and draws the mesh into it, seen through <paramref name="camera"/>.</summary>
        private void Draw(ID3D11RenderTargetView target, ID3D11DepthStencilView depth, int width, int height, Color4 background, OrbitalCamera camera)
        {
            context.ClearRenderTargetView(target, background);
            context.ClearDepthStencilView(depth, DepthStencilClearFlags.Depth, 1.0f, 0);
            context.OMSetRenderTargets(target, depth);
            context.RSSetViewport(0, 0, width, height, 0.0f, 1.0f);

            constants.Projection = CreateProjection(width, height);
            constants.View = camera.GetViewMatrix();
            constants.Model = Matrix4x4.Transpose(ModelTransform); // HLSL constant buffers are column-major.
            context.UpdateSubresource(in constants, constantBuffer);

            Relief relief = reliefView == null ? null : Mesh?.Relief;
            ReliefConstants reliefConstants = relief == null ? new ReliefConstants() { LightDirection = ReliefLight } : new ReliefConstants()
            {
                Radii = relief.Radii,
                Enabled = 1,
                HeightMinimum = relief.Minimum,
                HeightRange = relief.Maximum - relief.Minimum,
                Size = new Vector2(relief.Width, relief.Height),
                Exaggeration = ReliefExaggeration,
                LightDirection = ReliefLight,
            };
            context.UpdateSubresource(in reliefConstants, reliefBuffer);

            RenderMesh();
        }

        private void RenderMesh()
        {
            if (Mesh == null)
                return;

            // Both pixel shaders shade by relief (Relief.hlsl).
            context.PSSetConstantBuffer(1, reliefBuffer);
            context.PSSetShaderResource(1, reliefView);
            context.PSSetSampler(0, samplerState);

            switch (Mesh.Type)
            {
                case MeshType.Colored:
                {
                    context.IASetVertexBuffer(0, vertexBuffer, ColoredVertexStride, 0);
                    context.IASetIndexBuffer(indexBuffer, Format.R32_UInt, 0);
                    context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
                    context.IASetInputLayout(colorInputLayout);
                    context.VSSetShader(colorVertexShader);
                    context.VSSetConstantBuffer(0, constantBuffer);
                    context.PSSetShader(colorPixelShader);
                    context.DrawIndexed(indexCount, 0, 0);
                    break;
                }
                case MeshType.Textured:
                {
                    context.IASetVertexBuffer(0, vertexBuffer, TexturedVertexStride, 0);
                    context.IASetIndexBuffer(indexBuffer, Format.R32_UInt, 0);
                    context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
                    context.IASetInputLayout(coordInputLayout);
                    context.VSSetShader(coordVertexShader);
                    context.VSSetConstantBuffer(0, constantBuffer);
                    context.PSSetShader(coordPixelShader);
                    context.PSSetShaderResource(0, textureView);
                    context.PSSetSampler(0, samplerState);
                    context.DrawIndexed(indexCount, 0, 0);
                    break;
                }
            }
        }

        /// <summary>
        /// The device was removed or reset: rebuild everything on a new device and carry on drawing. The new swap
        /// chain raises <see cref="SwapChainCreated"/>, so the host re-attaches it.
        /// </summary>
        private void RecreateDevice()
        {
            ReleaseDeviceResources();
            InitializeDevice();
            CreateSwapChain();
            UpdateMesh();
        }

        private void ReleaseDeviceResources()
        {
            ReleaseViews();
            swapChain?.Dispose();
            swapChain = null;
            vertexBuffer?.Dispose();
            vertexBuffer = null;
            indexBuffer?.Dispose();
            indexBuffer = null;
            textureView?.Dispose();
            textureView = null;
            reliefView?.Dispose();
            reliefView = null;
            reliefBuffer?.Dispose();
            samplerState?.Dispose();
            coordInputLayout?.Dispose();
            coordPixelShader?.Dispose();
            coordVertexShader?.Dispose();
            colorInputLayout?.Dispose();
            colorPixelShader?.Dispose();
            colorVertexShader?.Dispose();
            constantBuffer?.Dispose();
            context?.ClearState();
            context?.Dispose();
            context = null;
            device?.Dispose();
            device = null;
        }

        public void Dispose()
        {
            isDisposed = true;
            ReleaseDeviceResources();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (Equals(field, value))
                return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
