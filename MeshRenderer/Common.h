#pragma once

#include <SDKDDKVer.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include <wrl.h>
#include <wrl\client.h>
#include "windows.ui.xaml.media.dxinterop.h"

#include <dxgi.h>
#include <dxgi1_2.h>
#include <d3d11_2.h>

#include <DirectXMath.h>

#include <cstdlib>

// This hack allows the benefits of C#'s nameof().
// Gotcha: 
#define nameof(thing) #thing