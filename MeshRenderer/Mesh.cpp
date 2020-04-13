#include "Mesh.h"

#include <VertexPositionColor.h>
#include <VertexPositionCoordinates.h>

using namespace Platform;
using namespace Windows::UI::Xaml::Data;
using namespace PlateCarree::View;

Mesh ^ PlateCarree::View::Mesh::FromColors(const Array<float> ^vertices, const Array<float> ^colors, const Array<int> ^indices)
{
	if(colors->Length != vertices->Length)
		throw ref new InvalidArgumentException();

	Mesh ^mesh = ref new Mesh();
	mesh->Type = MeshType::Colored;
	mesh->VertexCount = vertices->Length / 3;
	mesh->IndexCount = indices->Length;

	mesh->VertexData = ref new Array<float>(vertices->Length + colors->Length);
	for(uint32_t i = 0, v = 0, c = 0; i < mesh->VertexData->Length; i += 6, v += 3, c += 3)
	{
		mesh->VertexData[i + 0] = vertices[v + 0];
		mesh->VertexData[i + 1] = vertices[v + 1];
		mesh->VertexData[i + 2] = vertices[v + 2];
		mesh->VertexData[i + 3] = colors[c + 0];
		mesh->VertexData[i + 4] = colors[c + 1];
		mesh->VertexData[i + 5] = colors[c + 2];
	}

	mesh->IndexData = ref new Array<int>(indices);

	return mesh;
}

Mesh ^ PlateCarree::View::Mesh::FromCoordinates(const Array<float> ^vertices, const Array<float> ^coordinates, const Array<int> ^indices, const Array<uint8_t> ^textureData)
{
	if(coordinates->Length / 2 != vertices->Length / 3)
		throw ref new InvalidArgumentException();

	Mesh ^mesh = ref new Mesh();
	mesh->Type = MeshType::Textured;
	mesh->VertexCount = vertices->Length / 3;
	mesh->IndexCount = indices->Length;

	Array<float>^ vertexData = ref new Array<float>(vertices->Length + coordinates->Length);
	for(uint32_t i = 0, v = 0, c = 0; i < vertexData->Length; i += 5, v += 3, c += 2)
	{
		vertexData[i + 0] = vertices[v + 0];
		vertexData[i + 1] = vertices[v + 1];
		vertexData[i + 2] = vertices[v + 2];
		vertexData[i + 3] = coordinates[c + 0];
		vertexData[i + 4] = coordinates[c + 1];
	}

	mesh->IndexData = ref new Array<int>(indices);

	mesh->TextureData = ref new Array<uint8_t>(textureData);

	return mesh;
}

PlateCarree::View::Mesh::Mesh() : vertexCount(0), indexCount(0), type(MeshType::Unknown)
{
}

MeshType PlateCarree::View::Mesh::Type::get()
{
	return type;
}
void PlateCarree::View::Mesh::Type::set(MeshType value)
{
	if(value != type)
	{
		type = value;
		OnPropertyChanged(nameof(Type));
	}
}

uint32_t PlateCarree::View::Mesh::VertexCount::get()
{
	return vertexCount;
}
void PlateCarree::View::Mesh::VertexCount::set(uint32_t value)
{
	if(value != vertexCount)
	{
		vertexCount = value;
		OnPropertyChanged(nameof(VertexCount));
	}
}

uint32_t PlateCarree::View::Mesh::IndexCount::get()
{
	return indexCount;
}
void PlateCarree::View::Mesh::IndexCount::set(uint32_t value)
{
	if(value != indexCount)
	{
		indexCount = value;
		OnPropertyChanged(nameof(IndexCount));
	}
}

void PlateCarree::View::Mesh::OnPropertyChanged(String ^name)
{
	PropertyChanged(this, ref new PropertyChangedEventArgs(name));
}