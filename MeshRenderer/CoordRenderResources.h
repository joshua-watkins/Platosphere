#pragma once
#include "Common.h"

namespace PlateCarree
{
	namespace View
	{
		private struct CoordRenderResources
		{
			Microsoft::WRL::ComPtr<ID3D11VertexShader>	        vertexShader;
			Microsoft::WRL::ComPtr<ID3D11PixelShader>	        pixelShader;
			Microsoft::WRL::ComPtr<ID3D11InputLayout>	        inputLayout;
			Microsoft::WRL::ComPtr<ID3D11ShaderResourceView>    textureView;
			Microsoft::WRL::ComPtr<ID3D11SamplerState>          samplerState;
		};
	}
}