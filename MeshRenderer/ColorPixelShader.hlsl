struct PixelShaderInput
{
    float4 Position : SV_POSITION;
    float3 Color : COLOR0;
};

float4 main(PixelShaderInput input) : SV_TARGET
{
    return float4(input.Color,1.0f);
}