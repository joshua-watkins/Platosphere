// Shading by the slope of the ground under each pixel, from a plate carree height map. Put before each pixel
// shader's own code when it's compiled (see MeshRenderer.CompileShader).

cbuffer ReliefConstants : register(b1)
{
    float3 Radii;          // The ellipsoid the vertices sit on, along x, y and z.
    float ReliefEnabled;   // 0 to draw colours as they are.
    float HeightMinimum;   // The height of 0 in the texture, in the mesh's units.
    float HeightRange;     // From 0 to 1 in the texture.
    float2 ReliefSize;     // The texture's size, in heights.
    float Exaggeration;    // How much steeper than real the slopes are shaded.
    float3 LightDirection; // Towards the light, in (east, north, up) at each point, normalized.
};

Texture2D<float> ReliefTexture : register(t1);
SamplerState MapSampler : register(s0);

static const float Pi = 3.14159265f;

// How bright the colour at this point of the mesh (before the model transform) is drawn: 1 on level ground,
// brighter on slopes facing the light and darker on those facing away, as on a shaded relief map. The light is
// fixed relative to the ground, so every region is lit the same way whatever the view.
float ReliefShade(float3 local)
{
    if (ReliefEnabled == 0)
        return 1;

    // The point's longitude and latitude, as World placed it: (A cos lat cos lon, B cos lat sin lon, C sin lat).
    float3 s = local / Radii;
    float longitude = atan2(s.y, s.x), latitude = atan2(s.z, length(s.xy));
    float2 uv = float2(longitude / (2 * Pi) + 0.5f, 0.5f - latitude / Pi);

    // Compare heights a texel apart at the mip level that fits this pixel's footprint, so distant ground is
    // shaded by its overall slope instead of shimmering. u jumps by 1 across the date line; take that out.
    float2 dx = ddx(uv), dy = ddy(uv);
    dx.x -= round(dx.x);
    dy.x -= round(dy.x);
    float2 footprint = max(abs(dx), abs(dy)) * ReliefSize;
    float lod = max(0, log2(max(max(footprint.x, footprint.y), 1e-6f)));
    float2 step = exp2(floor(lod)) / ReliefSize;

    float east = ReliefTexture.SampleLevel(MapSampler, uv + float2(step.x, 0), lod);
    float west = ReliefTexture.SampleLevel(MapSampler, uv - float2(step.x, 0), lod);
    float north = ReliefTexture.SampleLevel(MapSampler, uv - float2(0, step.y), lod);
    float south = ReliefTexture.SampleLevel(MapSampler, uv + float2(0, step.y), lod);

    // Rise over run in each direction. A step in u spans 2 pi A cos(lat) along the parallel; one in v spans
    // pi times the mean radius along the meridian (exact for a sphere, close for an Earth-like ellipsoid).
    float radius = (Radii.x + Radii.y) / 2;
    float eastRun = 2 * step.x * 2 * Pi * radius * max(cos(latitude), 0.01f);
    float northRun = 2 * step.y * Pi * (radius + Radii.z) / 2;
    float2 slope = Exaggeration * HeightRange * float2((east - west) / eastRun, (north - south) / northRun);

    float3 normal = normalize(float3(-slope.x, -slope.y, 1));
    return max(dot(normal, LightDirection), 0) / LightDirection.z;
}
