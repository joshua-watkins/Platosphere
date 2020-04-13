#pragma once
#include "Common.h"

namespace PlateCarree
{
	namespace View
	{
		private struct ModelViewProjection
		{
			DirectX::XMMATRIX model;
			DirectX::XMMATRIX view;
			DirectX::XMMATRIX projection;
		};
	}
}