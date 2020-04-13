#include "MeshRenderer.h"

using namespace Platform;
using namespace Microsoft::WRL;
using namespace Windows::ApplicationModel;
using namespace Windows::UI;
using namespace Windows::UI::Xaml;
using namespace Windows::UI::Xaml::Data;
using namespace Windows::UI::Xaml::Media::Imaging;
using namespace DirectX;
using namespace PlateCarree::View;

#include <math.h>
PlateCarree::View::MeshRenderer::MeshRenderer() : width(512), height(512)
{
	Application::Current->Suspending += ref new SuspendingEventHandler(this, &MeshRenderer::OnSuspending);
	InitializeDevice();
	ResizeViewport();
	PropertyChanged += ref new PropertyChangedEventHandler(this, &MeshRenderer::OnResizeViewport);

	Camera = ref new OrbitalCamera();
	//Camera->Radius = 16000.0f;

	float tetrahedronVertices[] =
	{
					   0.0f,                0.0f,         1.0f,
		-sqrtf(2.0f / 9.0f), -sqrtf(2.0f / 3.0f), -1.0f / 3.0f,
		 sqrtf(8.0f / 9.0f),                0.0f, -1.0f / 3.0f,
		-sqrtf(2.0f / 9.0f),  sqrtf(2.0f / 3.0f), -1.0f / 3.0f
	};
	float tetrahedronColors[] =
	{
		1.0f, 1.0f, 1.0f,
		1.0f, 0.0f, 0.0f,
		0.0f, 1.0f, 0.0f,
		0.0f, 0.0f, 1.0f
	};
	int tetrahedronIndices[] =
	{
		0,1,3,
		0,2,1,
		0,3,2,
		1,2,3
	};
	Mesh = View::Mesh::FromColors(ref new Array<float>(tetrahedronVertices, 12), ref new Array<float>(tetrahedronColors, 12), ref new Array<int>(tetrahedronIndices, 12));
}

SurfaceImageSource ^PlateCarree::View::MeshRenderer::ImageSource::get()
{
	return imageSource;
}
void PlateCarree::View::MeshRenderer::ImageSource::set(SurfaceImageSource ^value)
{
	if (value != imageSource)
	{
		imageSource = value;
		OnPropertyChanged(nameof(ImageSource));
	}
}

int32_t PlateCarree::View::MeshRenderer::Width::get()
{
	return width;
}
void PlateCarree::View::MeshRenderer::Width::set(int32_t value)
{
	if (value != width)
	{
		width = value;
		OnPropertyChanged(nameof(Width));
	}
}

int32_t PlateCarree::View::MeshRenderer::Height::get()
{
	return height;
}
void PlateCarree::View::MeshRenderer::Height::set(int32_t value)
{
	if (value != height)
	{
		height = value;
		OnPropertyChanged(nameof(Height));
	}
}

OrbitalCamera ^PlateCarree::View::MeshRenderer::Camera::get()
{
	return camera;
}
void PlateCarree::View::MeshRenderer::Camera::set(OrbitalCamera ^value)
{
	if (value != camera)
	{
		camera = value;
		OnPropertyChanged(nameof(Camera));
	}
}

Mesh ^PlateCarree::View::MeshRenderer::Mesh::get()
{
	return mesh;
}
void PlateCarree::View::MeshRenderer::Mesh::set(PlateCarree::View::Mesh ^value)
{
	if (value != mesh)
	{
		mesh = value;
		UpdateMesh();
		OnPropertyChanged(nameof(Mesh));
	}
}

float PlateCarree::View::MeshRenderer::Tilt::get()
{
	return tilt;
}
void PlateCarree::View::MeshRenderer::Tilt::set(float value)
{
	if (value != tilt)
	{
		tilt = value;
		OnPropertyChanged(nameof(Tilt));
	}
}

void PlateCarree::View::MeshRenderer::OnSuspending(Object ^sender, SuspendingEventArgs ^e)
{
	ComPtr<IDXGIDevice3> dxgiDevice;
	deviceResources.device.As(&dxgiDevice);
	dxgiDevice->Trim();
}

#include <fstream>
std::vector<char> PlateCarree::View::MeshRenderer::LoadFile(const std::wstring &file)
{
	std::ifstream fileStream(file, std::ios::ate | std::ios::binary);
	if (!fileStream.is_open())
		throw std::runtime_error("Failed to open file.");
	size_t fileSize = (size_t)fileStream.tellg();
	std::vector<char> buffer(fileSize);
	fileStream.seekg(0);
	fileStream.read(buffer.data(), fileSize);
	fileStream.close();
	return buffer;
}

void PlateCarree::View::MeshRenderer::InitializeDevice()
{
	UINT creationFlags = D3D11_CREATE_DEVICE_BGRA_SUPPORT;
#if defined(DEBUG) || defined(_DEBUG)
	creationFlags |= D3D11_CREATE_DEVICE_DEBUG;
#endif
	const D3D_FEATURE_LEVEL featureLevels[] =
	{
		D3D_FEATURE_LEVEL_11_0,
		D3D_FEATURE_LEVEL_11_1
	};

	HRESULT result;
	result = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, creationFlags, featureLevels, ARRAYSIZE(featureLevels), D3D11_SDK_VERSION, deviceResources.device.GetAddressOf(), nullptr, deviceResources.context.GetAddressOf());
	bool isWarp = FAILED(result);
	if (isWarp)
		result = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, creationFlags, featureLevels, ARRAYSIZE(featureLevels), D3D11_SDK_VERSION, deviceResources.device.GetAddressOf(), nullptr, deviceResources.context.GetAddressOf());
	if (FAILED(result))
		throw ref new FailureException(L"Could not initialize Direct3D!");

	deviceResources.useMultisampling = false;
	//if(!isWarp) // Causes depth stenciling crash
	//{
	//	deviceResources.device->CheckMultisampleQualityLevels(DXGI_FORMAT_R8G8B8A8_UNORM, 4, &deviceResources.multisamplingQualityLevels);
	//	deviceResources.useMultisampling = deviceResources.multisamplingQualityLevels > 0;
	//}

	LoadRenderResources();
}

void PlateCarree::View::MeshRenderer::LoadRenderResources()
{
	const CD3D11_BUFFER_DESC constantBufferDesc = CD3D11_BUFFER_DESC(sizeof(ModelViewProjection), D3D11_BIND_CONSTANT_BUFFER);
	deviceResources.device->CreateBuffer(&constantBufferDesc, nullptr, viewResources.gpuConstantBuffer.GetAddressOf());

	{
		std::wstring path = Windows::ApplicationModel::Package::Current->InstalledLocation->Path->Data();
		std::vector<char> vsByteCode = LoadFile(path + L"\\PlateCarree.View\\ColorVertexShader.cso");
		deviceResources.device->CreateVertexShader(vsByteCode.data(), vsByteCode.size(), nullptr, colorRenderResources.vertexShader.GetAddressOf());
		std::vector<char> psByteCode = LoadFile(path + L"\\PlateCarree.View\\ColorPixelShader.cso");
		deviceResources.device->CreatePixelShader(psByteCode.data(), psByteCode.size(), nullptr, colorRenderResources.pixelShader.GetAddressOf());

		const D3D11_INPUT_ELEMENT_DESC vertexDesc[] =
		{
			{ "POSITION", 0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 0,  D3D11_INPUT_PER_VERTEX_DATA, 0 },
			{ "COLOR",    0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 12, D3D11_INPUT_PER_VERTEX_DATA, 0 },
		};
		deviceResources.device->CreateInputLayout(vertexDesc, ARRAYSIZE(vertexDesc), vsByteCode.data(), vsByteCode.size(), colorRenderResources.inputLayout.GetAddressOf());
	}

	{
		std::wstring path = Windows::ApplicationModel::Package::Current->InstalledLocation->Path->Data();
		std::vector<char> vsByteCode = LoadFile(path + L"\\PlateCarree.View\\CoordVertexShader.cso");
		deviceResources.device->CreateVertexShader(vsByteCode.data(), vsByteCode.size(), nullptr, coordRenderResources.vertexShader.GetAddressOf());
		std::vector<char> psByteCode = LoadFile(path + L"\\PlateCarree.View\\CoordPixelShader.cso");
		deviceResources.device->CreatePixelShader(psByteCode.data(), psByteCode.size(), nullptr, coordRenderResources.pixelShader.GetAddressOf());

		const D3D11_INPUT_ELEMENT_DESC vertexDesc[] =
		{
			{ "POSITION",    0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 0, D3D11_INPUT_PER_VERTEX_DATA, 0 },
			{ "COORDINATES", 0, DXGI_FORMAT_R32G32_FLOAT,    0, 8, D3D11_INPUT_PER_VERTEX_DATA, 0 },
		};
		deviceResources.device->CreateInputLayout(vertexDesc, ARRAYSIZE(vertexDesc), vsByteCode.data(), vsByteCode.size(), coordRenderResources.inputLayout.GetAddressOf());

		const float borderColor[] =
		{
			0.0f,
			0.0f,
			0.0f,
			0.0f,
		};
		const D3D11_SAMPLER_DESC samplerDesc = CD3D11_SAMPLER_DESC(D3D11_FILTER_MIN_MAG_MIP_LINEAR, D3D11_TEXTURE_ADDRESS_WRAP, D3D11_TEXTURE_ADDRESS_WRAP, D3D11_TEXTURE_ADDRESS_WRAP, 0.0f, 16, D3D11_COMPARISON_ALWAYS, borderColor, 0.0f, D3D11_FLOAT32_MAX);
		deviceResources.device->CreateSamplerState(&samplerDesc, coordRenderResources.samplerState.GetAddressOf());
	}
}

void PlateCarree::View::MeshRenderer::OnResizeViewport(Object ^sender, PropertyChangedEventArgs ^e)
{
	if (e->PropertyName == nameof(Width) || e->PropertyName == nameof(Height))
		ResizeViewport();
}

void PlateCarree::View::MeshRenderer::ResizeViewport()
{
	ImageSource = ref new Windows::UI::Xaml::Media::Imaging::SurfaceImageSource(Width, Height, true);

	ComPtr<IDXGIDevice> dxgiDevice;
	deviceResources.device.As(&dxgiDevice);
	ComPtr<ISurfaceImageSourceNative> sisNative;
	reinterpret_cast<IUnknown *>(ImageSource)->QueryInterface(IID_PPV_ARGS(&sisNative));
	sisNative->SetDevice(dxgiDevice.Get());

	float aspectRatio = (float)Width / (float)Height;
	float fovAngleY = XM_PIDIV4;
	if (aspectRatio < 1.0f)
		fovAngleY /= aspectRatio;
	viewResources.cpuConstantBuffer.projection = XMMatrixTranspose(XMMatrixPerspectiveFovRH(fovAngleY, aspectRatio, 0.01f, 1000000.0f));
}

#include <WICTextureLoader.h>
void PlateCarree::View::MeshRenderer::UpdateMesh()
{
	switch (Mesh->Type)
	{
		case MeshType::Colored:
		{
			D3D11_SUBRESOURCE_DATA vertexBufferData = { 0 };
			vertexBufferData.pSysMem = reinterpret_cast<VertexPositionColor *>(Mesh->VertexData->Data);
			vertexBufferData.SysMemPitch = 0;
			vertexBufferData.SysMemSlicePitch = 0;
			const CD3D11_BUFFER_DESC vertexBufferDesc = CD3D11_BUFFER_DESC(sizeof(float) * Mesh->VertexData->Length, D3D11_BIND_VERTEX_BUFFER);
			deviceResources.device->CreateBuffer(&vertexBufferDesc, &vertexBufferData, meshResources.VertexData.GetAddressOf());

			meshResources.IndexCount = Mesh->IndexCount;

			D3D11_SUBRESOURCE_DATA indexBufferData = { 0 };
			indexBufferData.pSysMem = reinterpret_cast<uint32_t *>(Mesh->IndexData->Data);
			indexBufferData.SysMemPitch = 0;
			indexBufferData.SysMemSlicePitch = 0;
			const CD3D11_BUFFER_DESC indexBufferDesc = CD3D11_BUFFER_DESC(sizeof(int) * Mesh->IndexData->Length, D3D11_BIND_INDEX_BUFFER);
			deviceResources.device->CreateBuffer(&indexBufferDesc, &indexBufferData, meshResources.IndexData.GetAddressOf());
			break;
		}
		case MeshType::Textured:
		{
			D3D11_SUBRESOURCE_DATA vertexBufferData = { 0 };
			vertexBufferData.pSysMem = reinterpret_cast<VertexPositionCoordinates *>(Mesh->VertexData->Data);
			vertexBufferData.SysMemPitch = 0;
			vertexBufferData.SysMemSlicePitch = 0;
			const CD3D11_BUFFER_DESC vertexBufferDesc = CD3D11_BUFFER_DESC(sizeof(float) * Mesh->VertexData->Length, D3D11_BIND_VERTEX_BUFFER);
			deviceResources.device->CreateBuffer(&vertexBufferDesc, &vertexBufferData, meshResources.VertexData.GetAddressOf());

			D3D11_SUBRESOURCE_DATA indexBufferData = { 0 };
			indexBufferData.pSysMem = reinterpret_cast<uint32_t *>(Mesh->IndexData->Data);
			indexBufferData.SysMemPitch = 0;
			indexBufferData.SysMemSlicePitch = 0;
			const CD3D11_BUFFER_DESC indexBufferDesc = CD3D11_BUFFER_DESC(sizeof(int) * Mesh->IndexData->Length, D3D11_BIND_INDEX_BUFFER);
			deviceResources.device->CreateBuffer(&indexBufferDesc, &indexBufferData, meshResources.IndexData.GetAddressOf());
			
			CreateWICTextureFromMemory(deviceResources.device.Get(), deviceResources.context.Get(), Mesh->TextureData->Data, Mesh->TextureData->Length, nullptr, coordRenderResources.textureView.GetAddressOf());
			break;
		}
	}
}

void PlateCarree::View::MeshRenderer::BeginDraw()
{
	ComPtr<ISurfaceImageSourceNative> sisNative;
	reinterpret_cast<IUnknown *>(ImageSource)->QueryInterface(IID_PPV_ARGS(&sisNative));

	RECT updateRect;
	updateRect.left = 0;
	updateRect.top = 0;
	updateRect.right = Width;
	updateRect.bottom = Height;
	ComPtr<IDXGISurface> surface;
	POINT offset;

	HRESULT result = sisNative->BeginDraw(updateRect, surface.GetAddressOf(), &offset);
	while (!SUCCEEDED(result))
		if (result == DXGI_ERROR_DEVICE_REMOVED || result == DXGI_ERROR_DEVICE_RESET)
		{  // Device has been removed or reset, attempt to recreate it and continue drawing.
			InitializeDevice();
			if (Width != 0 && Height != 0)
				ResizeViewport();
			if (Mesh != nullptr)
				UpdateMesh();

			reinterpret_cast<IUnknown *>(ImageSource)->QueryInterface(IID_PPV_ARGS(&sisNative));
			result = sisNative->BeginDraw(updateRect, surface.GetAddressOf(), &offset);
		}
		else
			throw ref new FailureException("Direct3D device failed.");


	ComPtr<ID3D11Texture2D> backBuffer;
	surface.As(&backBuffer);
	deviceResources.device->CreateRenderTargetView(backBuffer.Get(), nullptr, frameResources.renderTarget.GetAddressOf());


	DXGI_SURFACE_DESC surfaceDesc;
	surface->GetDesc(&surfaceDesc);

	D3D11_TEXTURE2D_DESC depthStencilDesc = CD3D11_TEXTURE2D_DESC(DXGI_FORMAT_D24_UNORM_S8_UINT, surfaceDesc.Width, surfaceDesc.Height, 1, 1, D3D11_BIND_DEPTH_STENCIL);
	if (deviceResources.useMultisampling)
	{
		depthStencilDesc.SampleDesc.Count = 4;
		depthStencilDesc.SampleDesc.Quality = deviceResources.multisamplingQualityLevels - 1;
	}

	ComPtr<ID3D11Texture2D> depthStencilBuffer;
	deviceResources.device->CreateTexture2D(&depthStencilDesc, nullptr, depthStencilBuffer.GetAddressOf());
	const D3D11_DEPTH_STENCIL_VIEW_DESC depthStencilViewDesc = CD3D11_DEPTH_STENCIL_VIEW_DESC(D3D11_DSV_DIMENSION_TEXTURE2D);
	deviceResources.device->CreateDepthStencilView(depthStencilBuffer.Get(), &depthStencilViewDesc, frameResources.depthStencil.GetAddressOf());

	deviceResources.context->ClearDepthStencilView(frameResources.depthStencil.Get(), D3D11_CLEAR_DEPTH, 1.0f, 0);
	deviceResources.context->OMSetRenderTargets(1, frameResources.renderTarget.GetAddressOf(), frameResources.depthStencil.Get());


	D3D11_VIEWPORT viewport;
	viewport.TopLeftX = static_cast<float>(offset.x);
	viewport.TopLeftY = static_cast<float>(offset.y);
	viewport.Width = static_cast<float>(Width);
	viewport.Height = static_cast<float>(Height);
	viewport.MinDepth = D3D11_MIN_DEPTH;
	viewport.MaxDepth = D3D11_MAX_DEPTH;
	deviceResources.context->RSSetViewports(1, &viewport);
}

void PlateCarree::View::MeshRenderer::Clear(Color color)
{
	const float clearColor[4] = { color.R / 255.0f, color.G / 255.0f, color.B / 255.0f, color.A / 255.0f };
	deviceResources.context->ClearRenderTargetView(frameResources.renderTarget.Get(), clearColor);
}

void PlateCarree::View::MeshRenderer::UpdateView()
{
	viewResources.cpuConstantBuffer.view = Camera->GetViewMatrix();
	viewResources.cpuConstantBuffer.model = XMMatrixRotationX(XM_PI * Tilt / 180.0f);

	deviceResources.context->UpdateSubresource(viewResources.gpuConstantBuffer.Get(), 0, nullptr, &viewResources.cpuConstantBuffer, 0, 0);
}

void PlateCarree::View::MeshRenderer::RenderMesh()
{
	switch (Mesh->Type)
	{
		case MeshType::Colored:
		{
			UINT stride = sizeof(VertexPositionColor);
			UINT offset = 0;
			deviceResources.context->IASetVertexBuffers(0, 1, meshResources.VertexData.GetAddressOf(), &stride, &offset);
			deviceResources.context->IASetIndexBuffer(meshResources.IndexData.Get(), DXGI_FORMAT_R32_UINT, 0);
			deviceResources.context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
			deviceResources.context->IASetInputLayout(colorRenderResources.inputLayout.Get());
			deviceResources.context->VSSetShader(colorRenderResources.vertexShader.Get(), nullptr, 0);
			deviceResources.context->VSSetConstantBuffers(0, 1, viewResources.gpuConstantBuffer.GetAddressOf());
			deviceResources.context->PSSetShader(colorRenderResources.pixelShader.Get(), nullptr, 0);
			deviceResources.context->DrawIndexed(meshResources.IndexCount, 0, 0);
			break;
		}
		case MeshType::Textured:
		{
			UINT stride = sizeof(VertexPositionColor);
			UINT offset = 0;
			deviceResources.context->IASetVertexBuffers(0, 1, meshResources.VertexData.GetAddressOf(), &stride, &offset);
			deviceResources.context->IASetIndexBuffer(meshResources.IndexData.Get(), DXGI_FORMAT_R32_UINT, 0);
			deviceResources.context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
			deviceResources.context->IASetInputLayout(coordRenderResources.inputLayout.Get());
			deviceResources.context->VSSetShader(coordRenderResources.vertexShader.Get(), nullptr, 0);
			deviceResources.context->VSSetConstantBuffers(0, 1, viewResources.gpuConstantBuffer.GetAddressOf());
			deviceResources.context->PSSetShader(coordRenderResources.pixelShader.Get(), nullptr, 0);
			deviceResources.context->PSSetShaderResources(0, 1, coordRenderResources.textureView.GetAddressOf());
			deviceResources.context->PSSetSamplers(0, 1, coordRenderResources.samplerState.GetAddressOf());
			deviceResources.context->DrawIndexed(meshResources.IndexCount, 0, 0);
			break;
		}
	}
}

void PlateCarree::View::MeshRenderer::EndDraw()
{
	ComPtr<ISurfaceImageSourceNative> sisNative;
	reinterpret_cast<IUnknown *>(imageSource)->QueryInterface(IID_PPV_ARGS(&sisNative));
	sisNative->EndDraw();
}

void PlateCarree::View::MeshRenderer::UpdateFrame(Color color)
{
	BeginDraw();
	Clear(color);
	UpdateView();
	RenderMesh();
	EndDraw();
}

void PlateCarree::View::MeshRenderer::OnPropertyChanged(String ^name)
{
	PropertyChanged(this, ref new PropertyChangedEventArgs(name));
}