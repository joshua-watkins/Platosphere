#pragma once
#include "Common.h"

namespace PlateCarree
{
	namespace View
	{
		private struct ViewResources
		{
			ModelViewProjection						cpuConstantBuffer;
			Microsoft::WRL::ComPtr<ID3D11Buffer>	gpuConstantBuffer;
		};
	}
}