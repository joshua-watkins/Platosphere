cbuffer ModelViewProjectionConstantBuffer : register(b0)
{
    matrix model;
    matrix view;
    matrix projection;
};

struct VertexShaderInput
{
    float3 Position : POSITION;
    float3 Color : COLOR0;
};

struct VertexShaderOutput
{
    float4 Position : SV_POSITION;
    float3 Color : COLOR0;
    float3 Local : TEXCOORD1; // The position before the model transform, for relief shading.
};

VertexShaderOutput main(VertexShaderInput input)
{
    VertexShaderOutput output;
    float4 position = float4(input.Position, 1.0f);

    // Transform the vertex position into projected space.
	position = mul(position, model);
	position = mul(position, view);
	position = mul(position, projection);
    output.Position = position;

    // Pass through the color without modification.
    output.Color = input.Color;

    output.Local = input.Position;

    return output;
}