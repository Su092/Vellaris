#ifndef MAP08_SUN
#define MAP08_SUN
#include "Arena_Shader_Map08Palette.cginc"

sampler2D _Map08Sun;
float4 _Map08SunProjection;

// Preserve the continuous ray bake for accurate contour placement. Classify
// after filtering so mip levels and partial transmission never add a third tone.
float Map08Shade(float3 world)
{
    float2 uv = (world.xz + world.y * _Map08SunProjection.xy) * _Map08SunProjection.zw + .5;
    float visibility = tex2D(_Map08Sun, uv).r;
    // Half of the cap's peak transmission (0.78), including the pleated edges.
    float shaded = 1. - step(.39, visibility);
    if (_Map08SunProjection.z <= 0. || any(uv < 0.) || any(uv > 1.))
    {
        float2 pivot;
        shaded = step(.5, GroundShadowCoverage(world, pivot));
    }
    return shaded * step(.5, _ArenaShadowEnabled);
}

// Use a single mask for the floor and grass roots, independent of face normals,
// caster distance and camera angle. Time of day only changes the two colours.
float3 Map08Floor(float3 world, float3 normal, float tipAccent)
{
    GroveColors c = CoralPalette();
    float shade = Map08Shade(world);
    float phase = saturate(max(_Night, _ArenaGreenBlend));
    float3 lit = lerp(c.mist, float3(.945,.94,.655), .69);
    float3 dark = lerp(lit, float3(.105,.414,.441), .79);
    // The palette uses sRGB values. Reduce only direct daylight by half a stop
    // after computing the existing shade colour (all lit channels exceed .04045).
    const float daylightEV = -.5;
    float3 sunlit = (lit + .055) * exp2(daylightEV / 2.4) - .055;
    lit = lerp(sunlit, c.mist, phase);
    dark = lerp(dark, lerp(c.mist, c.stem, .285), phase);
    float3 surface = lerp(lit, dark, shade);

    float3 tip = lerp(lerp(c.stem,c.mist,.24),float3(.085,.29,.319),shade);
    tip = lerp(tip,lerp(c.stem,c.mist,.26-.12*shade),phase);
    float fade = unity_OrthoParams.w > .5 ? 1. : 1.-smoothstep(31.,56.,distance(world,_WorldSpaceCameraPos.xyz));
    return lerp(surface,tip,tipAccent*fade);
}
#endif
