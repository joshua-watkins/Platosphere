Texture2D MeshTexture;
SamplerState ColorSampler;

struct PixelShaderInput
{
    float4 Position : SV_POSITION;
    float2 Coordinates : TEXCOORD0;
};

float4 main(PixelShaderInput input) : SV_TARGET
{
    return MeshTexture.Sample(ColorSampler, input.Coordinates);
}