#ifndef TAVERN_PROJECTION
#define TAVERN_PROJECTION
// Two non-overlapping floor plans at the same texel density, 48 metres across.
float2 TavernShadowUV(float3 world, float upper)
{
    float height = world.y - upper * 4.4;
    float2 offset = lerp(float2(28, 12), float2(12, 36), upper);
    return (world.xz + float2(-.40, .22) * height + offset) / 48;
}
#endif
