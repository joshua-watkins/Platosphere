#include "OrbitalCamera.h"

using namespace Platform;
using namespace Windows::UI::Xaml::Data;
using namespace DirectX;

PlateCarree::View::OrbitalCamera::OrbitalCamera() : minRadius(2), lockToFocus(true), focusX(0), focusY(0), focusZ(0), radius(4), inclination(0), azimuth(0)
{
	OutDirection = XMFLOAT3(1, 0, 0);
	UpDirection = XMFLOAT3(0, 0, 1);
	RightDirection = XMFLOAT3(0, 1, 0);

	PropertyChanged += ref new PropertyChangedEventHandler(this, &OrbitalCamera::OnMinRadiusChanged);
}

float PlateCarree::View::OrbitalCamera::MinRadius::get()
{
	return minRadius;
}
void PlateCarree::View::OrbitalCamera::MinRadius::set(float value)
{
	if(value != minRadius)
	{
		minRadius = value;
		OnPropertyChanged(nameof(MinRadius));
	}
}

void PlateCarree::View::OrbitalCamera::OnMinRadiusChanged(Object ^sender, PropertyChangedEventArgs ^e)
{
	if(e->PropertyName == nameof(MinRadius) && Radius < MinRadius)
		Radius = MinRadius;
}

bool PlateCarree::View::OrbitalCamera::LockToFocus::get()
{
	return lockToFocus;
}
void PlateCarree::View::OrbitalCamera::LockToFocus::set(bool value)
{
	if(value != lockToFocus)
	{
		lockToFocus = value;
		OnPropertyChanged(nameof(LockToFocus));
	}
}

float PlateCarree::View::OrbitalCamera::FocusX::get()
{
	return focusX;
}
void PlateCarree::View::OrbitalCamera::FocusX::set(float value)
{
	if(value != focusX)
	{
		focusX = value;
		OnPropertyChanged(nameof(FocusX));
	}
}

float PlateCarree::View::OrbitalCamera::FocusY::get()
{
	return focusY;
}
void PlateCarree::View::OrbitalCamera::FocusY::set(float value)
{
	if(value != focusY)
	{
		focusY = value;
		OnPropertyChanged(nameof(FocusY));
	}
}

float PlateCarree::View::OrbitalCamera::FocusZ::get()
{
	return focusZ;
}
void PlateCarree::View::OrbitalCamera::FocusZ::set(float value)
{
	if(value != focusZ)
	{
		focusZ = value;
		OnPropertyChanged(nameof(FocusZ));
	}
}

float PlateCarree::View::OrbitalCamera::Radius::get()
{
	return radius;
}
void PlateCarree::View::OrbitalCamera::Radius::set(float value)
{
	if(value != radius && value >= MinRadius)
	{
		radius = value;
		OnPropertyChanged(nameof(Radius));
	}
}

float PlateCarree::View::OrbitalCamera::Inclination::get()
{
	return inclination;
}
void PlateCarree::View::OrbitalCamera::Inclination::set(float value)
{
	if(value != inclination)
	{
		inclination = value;
		OnPropertyChanged(nameof(Inclination));
	}
}

float PlateCarree::View::OrbitalCamera::Azimuth::get()
{
	return azimuth;
}
void PlateCarree::View::OrbitalCamera::Azimuth::set(float value)
{
	if(value != azimuth)
	{
		azimuth = value;
		OnPropertyChanged(nameof(Azimuth));
	}
}

void PlateCarree::View::OrbitalCamera::Rotate(float pitch, float roll, float yaw)
{
	Rotate(XMMatrixRotationRollPitchYaw(pitch, roll, yaw));
}

void PlateCarree::View::OrbitalCamera::Rotate(CXMMATRIX delta)
{
	XMVECTOR outDirection = XMLoadFloat3(&OutDirection);
	XMVECTOR upDirection = XMLoadFloat3(&UpDirection);

	outDirection = XMVector3TransformNormal(outDirection, delta);
	outDirection = XMVector3Normalize(outDirection);

	upDirection = XMVector3TransformNormal(upDirection, delta);
	upDirection = XMVector3Normalize(upDirection);

	XMVECTOR rightDirection = XMVector3Cross(outDirection, upDirection);

	// Ensure all three vectors are orthogonal...
	upDirection = XMVector3Cross(rightDirection, outDirection);

	XMStoreFloat3(&OutDirection, outDirection);
	XMStoreFloat3(&UpDirection, upDirection);
	XMStoreFloat3(&RightDirection, rightDirection);
}

void PlateCarree::View::OrbitalCamera::Rotate(const XMFLOAT4X4& delta)
{
	Rotate(XMLoadFloat4x4(&delta));
}

XMMATRIX PlateCarree::View::OrbitalCamera::GetViewMatrix()
{
	XMVECTOR focus = XMVectorSet(FocusX, FocusY, FocusZ, 1.0f);
	XMVECTOR outDirection = XMLoadFloat3(&OutDirection);
	XMVECTOR upDirection = XMLoadFloat3(&UpDirection);

	XMMATRIX transformation = XMMatrixIdentity();
	transformation *= XMMatrixTranslation(0, -Radius, 0);
	transformation *= XMMatrixTranslationFromVector(-focus);
	transformation *= XMMatrixRotationZ(XM_PI * Inclination / 180.0f);
	transformation *= XMMatrixRotationX(XM_PI * Azimuth / 180.0f);
	transformation *= XMMatrixTranslationFromVector(focus);

	XMVECTOR position = XMVector4Transform(focus, transformation);
	
	XMMATRIX viewMatrix;
	if(LockToFocus)
		viewMatrix = XMMatrixLookAtRH(position, focus, upDirection);
	else
		viewMatrix = XMMatrixLookToRH(position, outDirection, upDirection);

	return XMMatrixTranspose(viewMatrix);
}

void PlateCarree::View::OrbitalCamera::OnPropertyChanged(String ^name)
{
	PropertyChanged(this, ref new PropertyChangedEventArgs(name));
}