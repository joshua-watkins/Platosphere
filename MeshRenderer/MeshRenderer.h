#pragma once
#include "Common.h"

#include <string>
#include <vector>

#include "ModelViewProjection.h"
#include "VertexPositionColor.h"
#include "VertexPositionCoordinates.h"

#include "DeviceResources.h"
#include "FrameResources.h"
#include "ColorRenderResources.h"
#include "CoordRenderResources.h"
#include "ViewResources.h"
#include "MeshResources.h"

#include "OrbitalCamera.h"
#include "Light.h"
#include "Mesh.h"

namespace PlateCarree
{
	namespace View
	{
		// TODO: mesh must have some sort of containing box (sphere or ellipsoid)? Prevent altitue from violating it.
		[Windows::Foundation::Metadata::WebHostHidden]
		public ref class MeshRenderer sealed : Windows::UI::Xaml::Data::INotifyPropertyChanged
		{
		public:
			MeshRenderer();

		private:
			Windows::UI::Xaml::Media::Imaging::SurfaceImageSource ^imageSource;
		public:
			property Windows::UI::Xaml::Media::Imaging::SurfaceImageSource ^ImageSource
			{
				Windows::UI::Xaml::Media::Imaging::SurfaceImageSource ^ get();
				void set(Windows::UI::Xaml::Media::Imaging::SurfaceImageSource ^value);
			}

		private:
			DeviceResources deviceResources;
			FrameResources frameResources;
			ColorRenderResources colorRenderResources;
			CoordRenderResources coordRenderResources;
			ViewResources viewResources;
			MeshResources meshResources;

			Light light;

		private:
			int32_t width;
		public:
			property int32_t Width
			{
				int32_t get();
				void set(int32_t value);
			}
		private:
			int32_t height;
		public:
			property int32_t Height
			{
				int32_t get();
				void set(int32_t value);
			}

		private:
			OrbitalCamera ^camera;
		public:
			property OrbitalCamera ^Camera
			{
				OrbitalCamera ^ get();
				void set(OrbitalCamera ^value);
			}

		private:
			Mesh ^mesh;
		public:
			property Mesh ^Mesh
			{
				PlateCarree::View::Mesh ^ get();
				void set(PlateCarree::View::Mesh ^value);
			}

		private: // TODO: this belongs in the ViewModel, not here.
			float tilt;
		public:
			property float Tilt
			{
				float get();
				void set(float value);
			}

		private:
			void OnSuspending(Platform::Object ^sender, Windows::ApplicationModel::SuspendingEventArgs ^e);
			std::vector<char> LoadFile(const std::wstring &file);
			void InitializeDevice();
			void LoadRenderResources();
			void OnResizeViewport(Platform::Object ^sender, Windows::UI::Xaml::Data::PropertyChangedEventArgs ^e);
			void ResizeViewport();
			void UpdateMesh();
			void BeginDraw();
			void Clear(Windows::UI::Color color);
			void UpdateView();
			void RenderMesh();
			void EndDraw();

		public:
			void UpdateFrame(Windows::UI::Color color);

			// INotifyPropertyChanged
		public:
			virtual event Windows::UI::Xaml::Data::PropertyChangedEventHandler ^PropertyChanged;
		protected:
			void OnPropertyChanged(Platform::String ^name);
		};
	}
}