Texture2D MeshTexture : register(t0);

struct PixelShaderInput
{
    float4 Position : SV_POSITION;
    float2 Coordinates : TEXCOORD0;
    float3 Local : TEXCOORD1;
};

float4 main(PixelShaderInput input) : SV_TARGET
{
    float4 color = MeshTexture.Sample(MapSampler, input.Coordinates);
    return float4(color.rgb * ReliefShade(input.Local), color.a);
}
