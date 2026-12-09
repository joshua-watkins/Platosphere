struct PixelShaderInput
{
    float4 Position : SV_POSITION;
    float3 Color : COLOR0;
    float3 Local : TEXCOORD1;
};

float4 main(PixelShaderInput input) : SV_TARGET
{
    return float4(input.Color * ReliefShade(input.Local), 1.0f);
}
