#pragma once
#include "Common.h"

namespace PlateCarree
{
	namespace View
	{
		[Windows::Foundation::Metadata::WebHostHidden]
		public ref class OrbitalCamera sealed : Windows::UI::Xaml::Data::INotifyPropertyChanged
		{
		public:
			OrbitalCamera();

		private:
			float minRadius;
		public:
			property float MinRadius
			{
				float get();
				void set(float value);
			}
		private:
			void OnMinRadiusChanged(Platform::Object ^sender, Windows::UI::Xaml::Data::PropertyChangedEventArgs ^e);
			bool lockToFocus;
		public:
			property bool LockToFocus
			{
				bool get();
				void set(bool value);
			}

		private:
			float focusX;
		public:
			property float FocusX
			{
				float get();
				void set(float value);
			}
		private:
			float focusY;
		public:
			property float FocusY
			{
				float get();
				void set(float value);
			}
		private:
			float focusZ;
		public:
			property float FocusZ
			{
				float get();
				void set(float value);
			}

		private:
			float radius;
		public:
			property float Radius // r
			{
				float get();
				void set(float value);
			}
		private:
			float inclination;
		public:
			property float Inclination // theta
			{
				float get();
				void set(float value);
			}
		private:
			float azimuth;
		public:
			property float Azimuth // phi
			{
				float get();
				void set(float value);
			}

		private:
			property DirectX::XMFLOAT3 OutDirection;
			property DirectX::XMFLOAT3 UpDirection;
			property DirectX::XMFLOAT3 RightDirection;

		public:
			void Rotate(float pitch, float roll, float yaw);

		internal:
			void Rotate(DirectX::CXMMATRIX delta);
			void Rotate(const DirectX::XMFLOAT4X4 &delta);

			DirectX::XMMATRIX GetViewMatrix();

			// INotifyPropertyChanged
		public:
			virtual event Windows::UI::Xaml::Data::PropertyChangedEventHandler ^PropertyChanged;
		protected:
			void OnPropertyChanged(Platform::String ^name);
		};
	}
}