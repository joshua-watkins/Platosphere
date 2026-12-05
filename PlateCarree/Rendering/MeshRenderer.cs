using System;
using System.ComponentModel;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Controls;
using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace PlateCarree.Rendering
{
    /// <summary>
    /// Renders a <see cref="Mesh"/> with Direct3D 11 into a <see cref="SwapChainPanel"/>.
    /// </summary>
    // TODO: mesh must have some sort of containing box (sphere or ellipsoid)? Prevent altitude from violating it.
    public sealed class MeshRenderer : INotifyPropertyChanged, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct ModelViewProjection
        {
            public Matrix4x4 Model;
            public Matrix4x4 View;
            public Matrix4x4 Projection;
        }

        private const int ColoredVertexStride = sizeof(float) * 6;
        private const int TexturedVertexStride = sizeof(float) * 5; // Position (3) + texture coordinates (2).
        private const Format BackBufferFormat = Format.B8G8R8A8_UNorm;
        private const uint BackBufferCount = 2;

        private ID3D11Device device;
        private ID3D11DeviceContext context;

        private SwapChainPanel panel;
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

        private ID3D11Buffer vertexBuffer;
        private ID3D11Buffer indexBuffer;
        private uint indexCount;

        private int pixelWidth;
        private int pixelHeight;
        private float scaleX = 1;
        private float scaleY = 1;

        public MeshRenderer()
        {
            InitializeDevice();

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

        /// <summary>True once the renderer has a panel and a non-empty size to draw into.</summary>
        public bool IsReady => renderTarget != null;

        private OrbitalCamera camera;
        public OrbitalCamera Camera
        {
            get => camera;
            set => SetField(ref camera, value);
        }

        private Mesh mesh;
        public Mesh Mesh
        {
            get => mesh;
            set
            {
                if (value != mesh)
                {
                    mesh = value;
                    UpdateMesh();
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Places the mesh in the scene (for example, the world's axial tilt). Identity by default.</summary>
        public Matrix4x4 ModelTransform { get; set; } = Matrix4x4.Identity;

        /// <summary>
        /// Connects the renderer to the panel it draws into. Call <see cref="Resize"/> afterwards with the panel's size.
        /// </summary>
        public void AttachTo(SwapChainPanel swapChainPanel)
        {
            panel = swapChainPanel;
            CreateSwapChain();
        }

        /// <summary>
        /// Resizes the drawing surface. Size is in device-independent pixels; scale is the panel's composition scale.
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
            CreateSwapChain();
        }

        public void UpdateFrame(Windows.UI.Color color)
        {
            if (!IsReady)
                return;

            Clear(color);
            UpdateView();
            RenderMesh();

            Result result = swapChain.Present(1, PresentFlags.None);
            if (result == Vortice.DXGI.ResultCode.DeviceRemoved || result == Vortice.DXGI.ResultCode.DeviceReset)
                RecreateDevice();
            else
                result.CheckError();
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

            Result result = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, creationFlags, featureLevels, out device, out context);
            if (result.Failure)
                result = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Warp, creationFlags, featureLevels, out device, out context);
            if (result.Failure)
                throw new InvalidOperationException("Could not initialize Direct3D!");

            LoadRenderResources();
        }

        private static ReadOnlyMemory<byte> CompileShader(string fileName, string profile)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Rendering", "Shaders", fileName);
            return Compiler.Compile(File.ReadAllText(path), "main", fileName, profile, ShaderFlags.OptimizationLevel3, EffectFlags.None);
        }

        private void LoadRenderResources()
        {
            constantBuffer = device.CreateBuffer((uint)Marshal.SizeOf<ModelViewProjection>(), BindFlags.ConstantBuffer);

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

            if (panel == null || pixelWidth == 0 || pixelHeight == 0)
                return;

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

                using (Vortice.WinUI.ISwapChainPanelNative panelNative = new Vortice.WinUI.ISwapChainPanelNative(panel))
                    panelNative.SetSwapChain(swapChain).CheckError();
            }
            else
            {
                swapChain.ResizeBuffers(BackBufferCount, (uint)pixelWidth, (uint)pixelHeight, Format.Unknown, SwapChainFlags.None).CheckError();
            }

            ApplyScaleTransform();
            CreateViews();
        }

        private void ApplyScaleTransform()
        {
            if (swapChain == null)
                return;
            // The swap chain is sized in physical pixels; scale it back down to the panel's DIPs.
            using IDXGISwapChain2 swapChain2 = swapChain.QueryInterface<IDXGISwapChain2>();
            swapChain2.MatrixTransform = Matrix3x2.CreateScale(1.0f / scaleX, 1.0f / scaleY);
        }

        private void CreateViews()
        {
            using (ID3D11Texture2D backBuffer = swapChain.GetBuffer<ID3D11Texture2D>(0))
                renderTarget = device.CreateRenderTargetView(backBuffer, null);

            Texture2DDescription depthStencilDesc = new Texture2DDescription(
                Format.D24_UNorm_S8_UInt, (uint)pixelWidth, (uint)pixelHeight, 1, 1, BindFlags.DepthStencil,
                ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.None);
            using (ID3D11Texture2D depthStencilBuffer = device.CreateTexture2D(in depthStencilDesc))
                depthStencil = device.CreateDepthStencilView(depthStencilBuffer, null);

            float aspectRatio = (float)pixelWidth / pixelHeight;
            float fovAngleY = MathF.PI / 4;
            if (aspectRatio < 1.0f)
                fovAngleY /= aspectRatio;
            fovAngleY = MathF.Min(fovAngleY, MathF.PI * 0.95f); // Very narrow panels would otherwise exceed 180°.
            constants.Projection = Matrix4x4.Transpose(Matrix4x4.CreatePerspectiveFieldOfView(fovAngleY, aspectRatio, 0.01f, 1000000.0f));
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
            indexCount = 0;

            if (Mesh == null)
                return;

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

                    using (ID3D11Texture2D texture = device.CreateTexture2D(Mesh.TexturePixels, Format.B8G8R8A8_UNorm,
                        (uint)Mesh.TextureWidth, (uint)Mesh.TextureHeight, 1, 1, BindFlags.ShaderResource,
                        ResourceOptionFlags.None, ResourceUsage.Immutable, CpuAccessFlags.None))
                        textureView = device.CreateShaderResourceView(texture, null);
                    break;
                }
            }
        }

        private void Clear(Windows.UI.Color color)
        {
            context.ClearRenderTargetView(renderTarget, new Color4(color.R / 255.0f, color.G / 255.0f, color.B / 255.0f, color.A / 255.0f));
            context.ClearDepthStencilView(depthStencil, DepthStencilClearFlags.Depth, 1.0f, 0);
            context.OMSetRenderTargets(renderTarget, depthStencil);
            context.RSSetViewport(0, 0, pixelWidth, pixelHeight, 0.0f, 1.0f);
        }

        private void UpdateView()
        {
            constants.View = Camera.GetViewMatrix();
            constants.Model = Matrix4x4.Transpose(ModelTransform); // HLSL constant buffers are column-major.

            context.UpdateSubresource(in constants, constantBuffer);
        }

        private void RenderMesh()
        {
            if (Mesh == null)
                return;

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
        /// The device was removed or reset: rebuild everything on a new device and carry on drawing.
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
