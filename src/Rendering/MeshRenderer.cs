using System;
using System.ComponentModel;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.System.Com;

namespace Platosphere.Rendering
{
    /// <summary>
    /// Renders a <see cref="Mesh"/> with Direct3D 11. It draws either to a composition swap chain, which the host
    /// attaches to its own surface (see <see cref="SwapChainCreated"/>), or off-screen with <see cref="RenderToImage"/>.
    /// </summary>
    /// <remarks>
    /// Direct3D is called through the declarations CsWin32 generates (NativeMethods.txt). Each COM object is held as a
    /// pointer that owns one reference, released by <see cref="Release{T}"/>; <see cref="Dispose"/> releases them all.
    /// Interface IDs are passed as the generated IID_Guid fields, not through CsWin32's generic QueryInterface, which
    /// reads them by reflection.
    /// </remarks>
    public sealed unsafe class MeshRenderer : INotifyPropertyChanged, IDisposable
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

        private const uint ColoredVertexStride = sizeof(float) * 6;
        private const uint TexturedVertexStride = sizeof(float) * 5; // Position (3) + texture coordinates (2).
        private const DXGI_FORMAT BackBufferFormat = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM;
        private const DXGI_FORMAT DepthFormat = DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT;
        private const uint BackBufferCount = 2;

        private readonly bool useSoftwareDevice;
        private ID3D11Device* device;
        private ID3D11DeviceContext* context;

        private IDXGISwapChain1* swapChain;
        private ID3D11RenderTargetView* renderTarget;
        private ID3D11DepthStencilView* depthStencil;

        private ID3D11Buffer* constantBuffer;

        private ID3D11VertexShader* colorVertexShader;
        private ID3D11PixelShader* colorPixelShader;
        private ID3D11InputLayout* colorInputLayout;

        private ID3D11VertexShader* coordVertexShader;
        private ID3D11PixelShader* coordPixelShader;
        private ID3D11InputLayout* coordInputLayout;
        private ID3D11SamplerState* samplerState;
        private ID3D11ShaderResourceView* textureView;
        private ID3D11ShaderResourceView* reliefView;
        private ID3D11Buffer* reliefBuffer;

        private ID3D11Buffer* vertexBuffer;
        private ID3D11Buffer* indexBuffer;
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
            [
                                 0.0f,                  0.0f,         1.0f,
                -MathF.Sqrt(2.0f / 9.0f), -MathF.Sqrt(2.0f / 3.0f), -1.0f / 3.0f,
                 MathF.Sqrt(8.0f / 9.0f),                  0.0f, -1.0f / 3.0f,
                -MathF.Sqrt(2.0f / 9.0f),  MathF.Sqrt(2.0f / 3.0f), -1.0f / 3.0f
            ];
            float[] tetrahedronColors =
            [
                1.0f, 1.0f, 1.0f,
                1.0f, 0.0f, 0.0f,
                0.0f, 1.0f, 0.0f,
                0.0f, 0.0f, 1.0f
            ];
            int[] tetrahedronIndices =
            [
                0, 1, 3,
                0, 2, 1,
                0, 3, 2,
                1, 2, 3
            ];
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
        /// The swap chain <see cref="UpdateFrame"/> presents to, as an IDXGISwapChain1 pointer, or zero before the
        /// first non-empty <see cref="Resize"/>. It's created for composition: the host attaches it to its surface
        /// (for example, a WinUI SwapChainPanel) when <see cref="SwapChainCreated"/> is raised. The renderer keeps
        /// its own reference; a host that holds on to it takes one of its own.
        /// </summary>
        public nint SwapChain => (nint)swapChain;

        /// <summary>The swap chain's size in pixels, or (0, 0) before there is one.</summary>
        internal (int Width, int Height) SwapChainSize
        {
            get
            {
                if (swapChain == null)
                    return (0, 0);
                DXGI_SWAP_CHAIN_DESC1 description = swapChain->GetDesc1();
                return ((int)description.Width, (int)description.Height);
            }
        }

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

        /// <summary>
        /// Draws the scene to the swap chain and presents it. <paramref name="background"/> is red, green, blue and
        /// alpha, from 0 to 1.
        /// </summary>
        public void UpdateFrame(Vector4 background)
        {
            if (!IsReady)
                return;

            Draw(renderTarget, depthStencil, pixelWidth, pixelHeight, background, Camera);

            HRESULT result = swapChain->Present(1, 0);
            if (result == HRESULT.DXGI_ERROR_DEVICE_REMOVED || result == HRESULT.DXGI_ERROR_DEVICE_RESET)
                RecreateDevice();
            else
                result.ThrowOnFailure();
        }

        /// <summary>
        /// Draws the scene off-screen and returns the pixels: 32-bit BGRA, top row first, 4 × <paramref name="width"/>
        /// bytes per row. Doesn't need or affect the swap chain. <paramref name="background"/> is red, green, blue and
        /// alpha, from 0 to 1. Seen through <paramref name="camera"/> if given, such as a fixed view for a picture,
        /// leaving <see cref="Camera"/> as it is; otherwise through <see cref="Camera"/>.
        /// </summary>
        public byte[] RenderToImage(int width, int height, Vector4 background, OrbitalCamera camera = null)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
            EnsureDevice();

            ID3D11Texture2D* target = null, staging = null;
            ID3D11RenderTargetView* targetView = null;
            ID3D11DepthStencilView* depthView = null;
            try
            {
                target = CreateTexture(width, height, BackBufferFormat, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET);
                device->CreateRenderTargetView((ID3D11Resource*)target, (D3D11_RENDER_TARGET_VIEW_DESC*)null, &targetView);
                depthView = CreateDepthStencil(width, height);
                D3D11_TEXTURE2D_DESC stagingDescription = TextureDescription(width, height, BackBufferFormat, 0);
                stagingDescription.Usage = D3D11_USAGE.D3D11_USAGE_STAGING;
                stagingDescription.CPUAccessFlags = D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
                device->CreateTexture2D(&stagingDescription, null, &staging);

                Draw(targetView, depthView, width, height, background, camera ?? Camera);
                context->OMSetRenderTargets(0, null, null);
                context->CopyResource((ID3D11Resource*)staging, (ID3D11Resource*)target);

                byte[] pixels = new byte[width * height * 4];
                D3D11_MAPPED_SUBRESOURCE mapped;
                context->Map((ID3D11Resource*)staging, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped);
                try
                {
                    // Rows in the mapped texture may be padded, so copy one row at a time.
                    for (int row = 0; row < height; row++)
                        new ReadOnlySpan<byte>((byte*)mapped.pData + (nint)row * mapped.RowPitch, width * 4).CopyTo(pixels.AsSpan(row * width * 4));
                }
                finally
                {
                    context->Unmap((ID3D11Resource*)staging, 0);
                }
                return pixels;
            }
            finally
            {
                Release(ref depthView);
                Release(ref targetView);
                Release(ref staging);
                Release(ref target);
            }
        }

        private void InitializeDevice()
        {
            D3D11_CREATE_DEVICE_FLAG creationFlags = D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT;
#if DEBUG
            if (SdkLayersAvailable())
                creationFlags |= D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_DEBUG;
#endif
            if (!(!useSoftwareDevice && TryCreateDevice(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE, creationFlags))
                && !TryCreateDevice(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, creationFlags))
                throw new InvalidOperationException("Could not initialize Direct3D!");

            LoadRenderResources();
        }

        private bool TryCreateDevice(D3D_DRIVER_TYPE driverType, D3D11_CREATE_DEVICE_FLAG creationFlags)
        {
            ReadOnlySpan<D3D_FEATURE_LEVEL> featureLevels =
            [
                D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_1,
                D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0,
            ];
            ID3D11Device* newDevice;
            ID3D11DeviceContext* newContext;
            HRESULT result = PInvoke.D3D11CreateDevice(null, driverType, default, creationFlags, featureLevels,
                PInvoke.D3D11_SDK_VERSION, &newDevice, out _, &newContext);
            if (result.Failed)
                return false;
            device = newDevice;
            context = newContext;
            return true;
        }

#if DEBUG
        /// <summary>Whether the debug layer is installed (with the Graphics Tools feature or the Windows SDK).</summary>
        private static bool SdkLayersAvailable()
            => PInvoke.D3D11CreateDevice(null, D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_NULL, default,
                D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_DEBUG, default, PInvoke.D3D11_SDK_VERSION).Succeeded;
#endif

        /// <summary>
        /// Compiles a shader embedded in this assembly (see the project file), with Windows' shader compiler
        /// (D3DCompiler_47.dll). Pixel shaders get Relief.hlsl's shading put before their own code.
        /// </summary>
        private static byte[] CompileShader(string fileName, string profile)
        {
            string source = ReadShader(fileName);
            if (profile.StartsWith("ps_", StringComparison.Ordinal))
                source = ReadShader("Relief.hlsl") + "\n" + source;

            ID3DBlob* code = null, errors = null;
            try
            {
                HRESULT result = PInvoke.D3DCompile(Encoding.UTF8.GetBytes(source), fileName, null, null, "main", profile,
                    PInvoke.D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, &errors);
                if (result.Failed)
                {
                    string message = errors == null ? null
                        : Encoding.UTF8.GetString((byte*)errors->GetBufferPointer(), (int)errors->GetBufferSize()).TrimEnd('\0', '\r', '\n');
                    throw new InvalidOperationException($"Couldn't compile {fileName}: {message}", Marshal.GetExceptionForHR(result));
                }
                return new ReadOnlySpan<byte>(code->GetBufferPointer(), (int)code->GetBufferSize()).ToArray();
            }
            finally
            {
                Release(ref errors);
                Release(ref code);
            }
        }

        private static string ReadShader(string fileName)
        {
            using Stream stream = typeof(MeshRenderer).Assembly.GetManifestResourceStream("Shaders." + fileName)
                ?? throw new FileNotFoundException("The shader isn't embedded in the assembly.", fileName);
            using StreamReader reader = new(stream);
            return reader.ReadToEnd();
        }

        private void LoadRenderResources()
        {
            constantBuffer = CreateConstantBuffer<ModelViewProjection>();
            reliefBuffer = CreateConstantBuffer<ReliefConstants>();

            fixed (byte* position = "POSITION"u8, color = "COLOR"u8, textureCoordinates = "TEXCOORD"u8)
            {
                {
                    byte[] vsByteCode = CompileShader("ColorVertexShader.hlsl", "vs_5_0");
                    colorVertexShader = CreateVertexShader(vsByteCode);
                    colorPixelShader = CreatePixelShader(CompileShader("ColorPixelShader.hlsl", "ps_5_0"));
                    colorInputLayout = CreateInputLayout(vsByteCode,
                    [
                        InputElement(position, DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT, 0),
                        InputElement(color, DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT, 12),
                    ]);
                }

                {
                    byte[] vsByteCode = CompileShader("CoordVertexShader.hlsl", "vs_5_0");
                    coordVertexShader = CreateVertexShader(vsByteCode);
                    coordPixelShader = CreatePixelShader(CompileShader("CoordPixelShader.hlsl", "ps_5_0"));
                    coordInputLayout = CreateInputLayout(vsByteCode,
                    [
                        InputElement(position, DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT, 0),
                        // Must match the shader's semantic (TEXCOORD0) and follow the 12-byte position.
                        InputElement(textureCoordinates, DXGI_FORMAT.DXGI_FORMAT_R32G32_FLOAT, 12),
                    ]);
                }
            }

            // Wrap horizontally (longitude continues across the date line); clamp vertically, or the filter would
            // blend the north pole's row into the south pole's.
            D3D11_SAMPLER_DESC samplerDescription = new()
            {
                Filter = D3D11_FILTER.D3D11_FILTER_MIN_MAG_MIP_LINEAR,
                AddressU = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_WRAP,
                AddressV = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
                AddressW = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
                MaxAnisotropy = 1,
                ComparisonFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NEVER,
                MaxLOD = float.MaxValue,
            };
            ID3D11SamplerState* sampler;
            device->CreateSamplerState(&samplerDescription, &sampler);
            samplerState = sampler;
        }

        private static D3D11_INPUT_ELEMENT_DESC InputElement(byte* semanticName, DXGI_FORMAT format, uint offset)
            => new()
            {
                SemanticName = new PCSTR(semanticName),
                Format = format,
                AlignedByteOffset = offset,
                InputSlotClass = D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_VERTEX_DATA,
            };

        private ID3D11InputLayout* CreateInputLayout(byte[] vertexShader, ReadOnlySpan<D3D11_INPUT_ELEMENT_DESC> elements)
        {
            ID3D11InputLayout* layout;
            fixed (byte* code = vertexShader)
                device->CreateInputLayout(elements, code, (nuint)vertexShader.Length, &layout);
            return layout;
        }

        private ID3D11VertexShader* CreateVertexShader(byte[] byteCode)
        {
            ID3D11VertexShader* shader;
            fixed (byte* code = byteCode)
                device->CreateVertexShader(code, (nuint)byteCode.Length, null, &shader);
            return shader;
        }

        private ID3D11PixelShader* CreatePixelShader(byte[] byteCode)
        {
            ID3D11PixelShader* shader;
            fixed (byte* code = byteCode)
                device->CreatePixelShader(code, (nuint)byteCode.Length, null, &shader);
            return shader;
        }

        private ID3D11Buffer* CreateConstantBuffer<T>() where T : unmanaged
        {
            D3D11_BUFFER_DESC description = new()
            {
                ByteWidth = (uint)sizeof(T),
                Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
                BindFlags = D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER,
            };
            ID3D11Buffer* buffer;
            device->CreateBuffer(&description, null, &buffer);
            return buffer;
        }

        private ID3D11Buffer* CreateBuffer<T>(T[] data, D3D11_BIND_FLAG bindFlags) where T : unmanaged
        {
            D3D11_BUFFER_DESC description = new()
            {
                ByteWidth = (uint)(data.Length * sizeof(T)),
                Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
                BindFlags = bindFlags,
            };
            ID3D11Buffer* buffer;
            fixed (T* pointer = data)
            {
                D3D11_SUBRESOURCE_DATA initialData = new() { pSysMem = pointer };
                device->CreateBuffer(&description, &initialData, &buffer);
            }
            return buffer;
        }

        private static D3D11_TEXTURE2D_DESC TextureDescription(int width, int height, DXGI_FORMAT format, D3D11_BIND_FLAG bindFlags) => new()
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = format,
            SampleDesc = new DXGI_SAMPLE_DESC() { Count = 1 },
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = bindFlags,
        };

        private ID3D11Texture2D* CreateTexture(int width, int height, DXGI_FORMAT format, D3D11_BIND_FLAG bindFlags)
        {
            D3D11_TEXTURE2D_DESC description = TextureDescription(width, height, format, bindFlags);
            ID3D11Texture2D* texture;
            device->CreateTexture2D(&description, null, &texture);
            return texture;
        }

        private void CreateSwapChain()
        {
            ReleaseViews();

            if (pixelWidth == 0 || pixelHeight == 0)
                return;

            bool created = false;
            if (swapChain == null)
            {
                DXGI_SWAP_CHAIN_DESC1 description = new()
                {
                    Width = (uint)pixelWidth,
                    Height = (uint)pixelHeight,
                    Format = BackBufferFormat,
                    SampleDesc = new DXGI_SAMPLE_DESC() { Count = 1 },
                    BufferUsage = DXGI_USAGE.DXGI_USAGE_RENDER_TARGET_OUTPUT,
                    BufferCount = BackBufferCount,
                    Scaling = DXGI_SCALING.DXGI_SCALING_STRETCH,
                    SwapEffect = DXGI_SWAP_EFFECT.DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
                    AlphaMode = DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE,
                };

                IDXGIDevice* dxgiDevice = null;
                IDXGIAdapter* adapter = null;
                IDXGIFactory2* factory = null;
                try
                {
                    Guid deviceId = IDXGIDevice.IID_Guid;
                    device->QueryInterface(&deviceId, (void**)&dxgiDevice).ThrowOnFailure();
                    dxgiDevice->GetAdapter(&adapter);
                    Guid factoryId = IDXGIFactory2.IID_Guid;
                    adapter->GetParent(&factoryId, (void**)&factory);
                    IDXGISwapChain1* newSwapChain;
                    factory->CreateSwapChainForComposition((IUnknown*)device, &description, null, &newSwapChain);
                    swapChain = newSwapChain;
                }
                finally
                {
                    Release(ref factory);
                    Release(ref adapter);
                    Release(ref dxgiDevice);
                }
                created = true;
            }
            else
            {
                swapChain->ResizeBuffers(BackBufferCount, (uint)pixelWidth, (uint)pixelHeight, DXGI_FORMAT.DXGI_FORMAT_UNKNOWN, 0);
            }

            ApplyScaleTransform();
            ID3D11Texture2D* backBuffer = null;
            try
            {
                Guid textureId = ID3D11Texture2D.IID_Guid;
                swapChain->GetBuffer(0, &textureId, (void**)&backBuffer);
                ID3D11RenderTargetView* view;
                device->CreateRenderTargetView((ID3D11Resource*)backBuffer, (D3D11_RENDER_TARGET_VIEW_DESC*)null, &view);
                renderTarget = view;
            }
            finally
            {
                Release(ref backBuffer);
            }
            depthStencil = CreateDepthStencil(pixelWidth, pixelHeight);

            if (created)
                SwapChainCreated?.Invoke(this, EventArgs.Empty);
        }

        private void ApplyScaleTransform()
        {
            if (swapChain == null)
                return;
            // The swap chain is sized in physical pixels; scale it back down to the host's DIPs.
            IDXGISwapChain2* swapChain2 = null;
            try
            {
                Guid swapChain2Id = IDXGISwapChain2.IID_Guid;
                swapChain->QueryInterface(&swapChain2Id, (void**)&swapChain2).ThrowOnFailure();
                DXGI_MATRIX_3X2_F scale = new() { _11 = 1.0f / scaleX, _22 = 1.0f / scaleY };
                swapChain2->SetMatrixTransform(&scale);
            }
            finally
            {
                Release(ref swapChain2);
            }
        }

        private ID3D11DepthStencilView* CreateDepthStencil(int width, int height)
        {
            ID3D11Texture2D* depthStencilBuffer = CreateTexture(width, height, DepthFormat, D3D11_BIND_FLAG.D3D11_BIND_DEPTH_STENCIL);
            try
            {
                ID3D11DepthStencilView* view;
                device->CreateDepthStencilView((ID3D11Resource*)depthStencilBuffer, (D3D11_DEPTH_STENCIL_VIEW_DESC*)null, &view);
                return view;
            }
            finally
            {
                Release(ref depthStencilBuffer);
            }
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
            if (context != null)
                context->OMSetRenderTargets(0, null, null);
            Release(ref renderTarget);
            Release(ref depthStencil);
        }

        private void UpdateMesh()
        {
            Release(ref vertexBuffer);
            Release(ref indexBuffer);
            Release(ref textureView);
            Release(ref reliefView);
            indexCount = 0;

            if (Mesh == null || device == null)
                return; // Without a device yet, the buffers are made when it's created.

            if (Mesh.Relief is Relief relief)
                reliefView = CreateMippedTexture(DXGI_FORMAT.DXGI_FORMAT_R16_UNORM, relief.Width, relief.Height, relief.Heights, sizeof(ushort));

            switch (Mesh.Type)
            {
                case MeshType.Colored:
                {
                    vertexBuffer = CreateBuffer(Mesh.VertexData, D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER);
                    indexBuffer = CreateBuffer(Mesh.IndexData, D3D11_BIND_FLAG.D3D11_BIND_INDEX_BUFFER);
                    indexCount = (uint)Mesh.IndexCount;
                    break;
                }
                case MeshType.Textured:
                {
                    vertexBuffer = CreateBuffer(Mesh.VertexData, D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER);
                    indexBuffer = CreateBuffer(Mesh.IndexData, D3D11_BIND_FLAG.D3D11_BIND_INDEX_BUFFER);
                    indexCount = (uint)Mesh.IndexCount;

                    textureView = CreateMippedTexture(DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, Mesh.TextureWidth, Mesh.TextureHeight, Mesh.TexturePixels, 4);
                    break;
                }
            }
        }

        /// <summary>
        /// A texture with a full chain of mipmaps: a map is usually far larger than the view, and sampling it without
        /// them shimmers as the camera moves. GenerateMips needs the texture to be a render target.
        /// </summary>
        private ID3D11ShaderResourceView* CreateMippedTexture<T>(DXGI_FORMAT format, int width, int height, T[] data, int bytesPerTexel)
            where T : unmanaged
        {
            D3D11_TEXTURE2D_DESC description = TextureDescription(width, height, format,
                D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET);
            description.MipLevels = 0; // A full chain.
            description.MiscFlags = D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_GENERATE_MIPS;

            ID3D11Texture2D* texture = null;
            ID3D11ShaderResourceView* view;
            try
            {
                device->CreateTexture2D(&description, null, &texture);
                fixed (T* pixels = data)
                    context->UpdateSubresource((ID3D11Resource*)texture, 0, (D3D11_BOX*)null, pixels, (uint)(width * bytesPerTexel), 0);
                device->CreateShaderResourceView((ID3D11Resource*)texture, (D3D11_SHADER_RESOURCE_VIEW_DESC*)null, &view);
            }
            finally
            {
                Release(ref texture);
            }
            context->GenerateMips(view);
            return view;
        }

        /// <summary>Clears the target and draws the mesh into it, seen through <paramref name="camera"/>.</summary>
        private void Draw(ID3D11RenderTargetView* target, ID3D11DepthStencilView* depth, int width, int height, Vector4 background, OrbitalCamera camera)
        {
            context->ClearRenderTargetView(target, (float*)&background);
            context->ClearDepthStencilView(depth, (uint)D3D11_CLEAR_FLAG.D3D11_CLEAR_DEPTH, 1.0f, 0);
            context->OMSetRenderTargets(1, &target, depth);
            D3D11_VIEWPORT viewport = new() { Width = width, Height = height, MinDepth = 0.0f, MaxDepth = 1.0f };
            context->RSSetViewports(1, &viewport);

            ModelViewProjection constants = new()
            {
                Projection = CreateProjection(width, height),
                View = camera.GetViewMatrix(),
                Model = Matrix4x4.Transpose(ModelTransform), // HLSL constant buffers are column-major.
            };
            context->UpdateSubresource((ID3D11Resource*)constantBuffer, 0, (D3D11_BOX*)null, &constants, 0, 0);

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
            context->UpdateSubresource((ID3D11Resource*)reliefBuffer, 0, (D3D11_BOX*)null, &reliefConstants, 0, 0);

            RenderMesh();
        }

        private void RenderMesh()
        {
            if (Mesh == null)
                return;

            // Both pixel shaders shade by relief (Relief.hlsl).
            ID3D11Buffer* reliefConstants = reliefBuffer, modelViewProjection = constantBuffer, vertices = vertexBuffer;
            ID3D11ShaderResourceView* relief = reliefView, texture = textureView;
            ID3D11SamplerState* sampler = samplerState;
            context->PSSetConstantBuffers(1, 1, &reliefConstants);
            context->PSSetShaderResources(1, 1, &relief);
            context->PSSetSamplers(0, 1, &sampler);

            uint offset = 0;
            switch (Mesh.Type)
            {
                case MeshType.Colored:
                {
                    uint stride = ColoredVertexStride;
                    context->IASetVertexBuffers(0, 1, &vertices, &stride, &offset);
                    context->IASetIndexBuffer(indexBuffer, DXGI_FORMAT.DXGI_FORMAT_R32_UINT, 0);
                    context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
                    context->IASetInputLayout(colorInputLayout);
                    context->VSSetShader(colorVertexShader, null, 0);
                    context->VSSetConstantBuffers(0, 1, &modelViewProjection);
                    context->PSSetShader(colorPixelShader, null, 0);
                    context->DrawIndexed(indexCount, 0, 0);
                    break;
                }
                case MeshType.Textured:
                {
                    uint stride = TexturedVertexStride;
                    context->IASetVertexBuffers(0, 1, &vertices, &stride, &offset);
                    context->IASetIndexBuffer(indexBuffer, DXGI_FORMAT.DXGI_FORMAT_R32_UINT, 0);
                    context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
                    context->IASetInputLayout(coordInputLayout);
                    context->VSSetShader(coordVertexShader, null, 0);
                    context->VSSetConstantBuffers(0, 1, &modelViewProjection);
                    context->PSSetShader(coordPixelShader, null, 0);
                    context->PSSetShaderResources(0, 1, &texture);
                    context->PSSetSamplers(0, 1, &sampler);
                    context->DrawIndexed(indexCount, 0, 0);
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
            Release(ref swapChain);
            Release(ref vertexBuffer);
            Release(ref indexBuffer);
            Release(ref textureView);
            Release(ref reliefView);
            Release(ref reliefBuffer);
            Release(ref samplerState);
            Release(ref coordInputLayout);
            Release(ref coordPixelShader);
            Release(ref coordVertexShader);
            Release(ref colorInputLayout);
            Release(ref colorPixelShader);
            Release(ref colorVertexShader);
            Release(ref constantBuffer);
            if (context != null)
                context->ClearState();
            Release(ref context);
            Release(ref device);
        }

        /// <summary>Releases the reference <paramref name="pointer"/> holds, if any, and sets it to null.</summary>
        private static void Release<T>(ref T* pointer) where T : unmanaged
        {
            if (pointer != null)
            {
                ((IUnknown*)pointer)->Release();
                pointer = null;
            }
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
