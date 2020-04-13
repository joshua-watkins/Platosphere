#pragma once
#include "Common.h"

namespace PlateCarree
{
	namespace View
	{
		private struct DeviceResources
		{
			Microsoft::WRL::ComPtr<ID3D11Device>			device;
			Microsoft::WRL::ComPtr<ID3D11DeviceContext>		context;
			bool											useMultisampling;
			UINT											multisamplingQualityLevels;
		};
	}
}