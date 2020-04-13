#pragma once
#include "Common.h"

namespace PlateCarree
{
	namespace View
	{
		private struct FrameResources
		{
			Microsoft::WRL::ComPtr<ID3D11RenderTargetView>	renderTarget;
			Microsoft::WRL::ComPtr<ID3D11DepthStencilView>	depthStencil;
		};
	}
}