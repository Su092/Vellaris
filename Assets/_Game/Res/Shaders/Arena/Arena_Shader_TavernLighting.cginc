#ifndef ARENA_TAVERN_LIGHTING
#define ARENA_TAVERN_LIGHTING

float4x4 _TavernKeyLights;
float _TavernLightBand;

// Use a pixel-wide transition like the arena's LightBand, even on small props.
float TavernBand(float value, float threshold)
{
    float edge = max(.002, fwidth(value));
    return smoothstep(threshold - edge, threshold + edge, value);
}

// Blend the lamp directions before thresholding. Separate bands for each lamp
// would split a face into overlapping patches as it moved down the aisle.
float TavernLightBand(float3 world, float3 normal)
{
    float3 key = 0;
    [unroll] for (int k = 0; k < 3; k++)
    {
        float4 lamp = _TavernKeyLights[k];
        float3 delta = lamp.xyz - world;
        float weight = lamp.w / (1.5 + dot(delta,delta));
        key += float3(delta.x, max(1.4, delta.y), delta.z) * weight * weight;
    }
    key.y += .01;
    return TavernBand(dot(normalize(normal), normalize(key)), .23) * _TavernLightBand;
}

#endif
