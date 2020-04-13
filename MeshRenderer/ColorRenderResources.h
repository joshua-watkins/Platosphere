#pragma once
#include "Common.h"

namespace PlateCarree
{
	namespace View
	{
		private struct ColorRenderResources
		{
			Microsoft::WRL::ComPtr<ID3D11VertexShader>	vertexShader;
			Microsoft::WRL::ComPtr<ID3D11PixelShader>	pixelShader;
			Microsoft::WRL::ComPtr<ID3D11InputLayout>	inputLayout;
		};
	}
}