#pragma once

#include "Common.h"

#include <vector>

#include "MeshType.h"

namespace PlateCarree
{
	namespace View
	{
		[Windows::Foundation::Metadata::WebHostHidden]
		public ref class Mesh sealed : Windows::UI::Xaml::Data::INotifyPropertyChanged
		{
		public:
			static Mesh ^FromColors(const Platform::Array<float> ^vertices, const Platform::Array<float> ^colors, const Platform::Array<int> ^indices);
			static Mesh ^FromCoordinates(const Platform::Array<float> ^vertices, const Platform::Array<float> ^coordinates, const Platform::Array<int> ^indices, const Platform::Array<uint8_t> ^textureData);

		internal:
			Mesh();

		private:
			MeshType type;
		public:
			property MeshType Type
			{
				MeshType get();
			private:
				void set(MeshType value);
			}

		private:
			uint32_t vertexCount;
		public:
			property uint32_t VertexCount
			{
				uint32_t get();
			private:
				void set(uint32_t value);
			}
		private:
			uint32_t indexCount;
		public:
			property uint32_t IndexCount
			{
				uint32_t get();
			private:
				void set(uint32_t value);
			}

		internal:
			property Platform::Array<float> ^VertexData;
			property Platform::Array<int> ^IndexData;
			property Platform::Array<uint8_t> ^TextureData;

			// INotifyPropertyChanged
		public:
			virtual event Windows::UI::Xaml::Data::PropertyChangedEventHandler ^PropertyChanged;
		protected:
			void OnPropertyChanged(Platform::String ^name);
		};
	}
}