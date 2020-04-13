#pragma once
#include "Common.h"

namespace PlateCarree
{
	namespace View
	{
		private struct MeshResources
		{
			Microsoft::WRL::ComPtr<ID3D11Buffer> VertexData;
			uint32_t IndexCount;
			Microsoft::WRL::ComPtr<ID3D11Buffer> IndexData;
		};
	}
}