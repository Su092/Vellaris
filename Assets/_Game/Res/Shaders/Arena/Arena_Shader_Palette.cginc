#ifndef ARENA_LANDSCAPE_PALETTE
#define ARENA_LANDSCAPE_PALETTE
#include "UnityCG.cginc"
float _Night, _ArenaGreenBlend;
float _ArenaTonePreview, _ArenaDaylight;
float3 _ToneNearShade, _ToneNearLight, _ToneFarShade, _ToneFarLight;
float3 _ToneGroundShade, _ToneGroundLight, _ToneForegroundShade;

// LandscapeDaylight binds the paired colours for authored maps only.
float3 _MoonZenith, _MoonHorizon, _MoonCloud, _MoonFarHills, _MoonCliffLight, _MoonCliffShade;
float3 _MoonNearShade, _MoonNearLight, _MoonFarShade, _MoonFarLight;
float3 _MoonGroundShade, _MoonGroundLight, _MoonForegroundShade;

float RadialTint(float2 pivot, float2 radii)
{
    return smoothstep(radii.x, max(radii.x + .01, radii.y), distance(pivot, _WorldSpaceCameraPos.xz));
}

float3 ObstacleColour(float distanceTint, float lit)
{
    float3 nearDay = lerp(float3(210,62,101),float3(212,74,116),lit);
    float3 farDay = lerp(float3(211,115,122),float3(212,124,131),lit);
    UNITY_BRANCH
    if (_ArenaTonePreview > .5 || _ArenaDaylight > .5)
    {
        nearDay = lerp(_ToneNearShade, _ToneNearLight, lit) * 255.;
        farDay = lerp(_ToneFarShade, _ToneFarLight, lit) * 255.;
        if (_ArenaTonePreview > .5) return lerp(nearDay, farDay, distanceTint) / 255.;
    }
    float3 nearNight = lerp(float3(38,1,61),float3(43,1,75),lit);
    float3 farNight = lerp(float3(73,18,112),float3(81,33,116),lit);
    if (_ArenaDaylight > .5)
    {
        nearNight = lerp(_MoonNearShade, _MoonNearLight, lit) * 255.;
        farNight = lerp(_MoonFarShade, _MoonFarLight, lit) * 255.;
    }
    float3 base = lerp(lerp(nearDay,farDay,distanceTint),lerp(nearNight,farNight,distanceTint),_Night);
    float3 nearGreen = lerp(float3(54,112,78),float3(68,132,86),lit);
    float3 farGreen = lerp(float3(124,158,98),float3(143,173,110),lit);
    return lerp(base,lerp(nearGreen,farGreen,distanceTint),_ArenaGreenBlend) / 255.;
}

float3 GroundColour(float lit, float2 position)
{
    float3 night = lerp(float3(121,36,121),float3(130,43,134),lit);
    float3 day = lerp(float3(211,155,149),float3(211,167,159),lit);
    UNITY_BRANCH
    if (_ArenaTonePreview > .5 || _ArenaDaylight > .5)
    {
        float2 offset = position - _WorldSpaceCameraPos.xz;
        float fade = smoothstep(36., 400., dot(offset, offset));
        float3 shade = lerp(_ToneForegroundShade, _ToneGroundShade, fade);
        night = lerp(lerp(_MoonForegroundShade, _MoonGroundShade, fade), _MoonGroundLight, lit) * 255.;
        day = lerp(shade, _ToneGroundLight, lit) * 255.;
        if (_ArenaTonePreview > .5) return day / 255.;
    }
    #ifdef ARENA_GROUND_DAY_SCALE
        day *= ARENA_GROUND_DAY_SCALE;
    #endif
    float3 base = lerp(day,night,_Night);
    float3 wheat = lerp(float3(213,188,109),float3(232,211,137),lit);
    float3 meadow = lerp(float3(166,180,105),float3(189,198,123),lit);
    float2 delta = position - _WorldSpaceCameraPos.xz;
    float distanceTint = smoothstep(100.,3600.,dot(delta,delta));
    return lerp(base,lerp(wheat,meadow,distanceTint),_ArenaGreenBlend) / 255.;
}

float LightBand(float3 normal, float threshold)
{
    float incidence = dot(normalize(normal), normalize(_WorldSpaceLightPos0.xyz));
    float edge = max(.002, fwidth(incidence));
    return smoothstep(threshold-edge, threshold+edge, incidence);
}

sampler2D _ArenaShadowMap;
float4 _ArenaShadowRect, _ArenaShadowMap_TexelSize;
float2 _ArenaShadowRay, _ArenaShadowRadii;
float _ArenaShadowEnabled;

// Coverage can darken a textured surface without applying the outdoor palette.
float GroundShadowCoverage(float3 world, out float2 casterPivot)
{
    casterPivot = 0;
    if (_ArenaShadowEnabled > .5)
    {
        float2 projected = world.xz + world.y * _ArenaShadowRay;
        float2 uv = (projected - _ArenaShadowRect.xy) * _ArenaShadowRect.zw;
        float4 caster = tex2D(_ArenaShadowMap,uv);
        // Recover a crisp contour when magnified; retain area coverage for small distant shadows.
        float2 span = fwidth(uv)*_ArenaShadowMap_TexelSize.zw;
        float footprint = max(span.x,span.y);
        float halfBand = clamp(.5*footprint,.07,.5);
        float contour = smoothstep(.5-halfBand,.5+halfBand,caster.a);
        float coverage = lerp(contour,caster.a,saturate(footprint));
        // Filter intersections with sloping ground in screen space as well as silhouette edges.
        float heightTest = caster.z - caster.a * (world.y-.025);
        float heightBand = max(.0001,.5*fwidth(heightTest));
        float aboveGround = smoothstep(-heightBand,heightBand,heightTest);
        if (caster.a > .001 && all(uv >= 0) && all(uv <= 1))
        {
            // The atlas stores coverage-weighted pivot XZ and altitude, not a painted colour.
            casterPivot = caster.xy / caster.a;
            return coverage * aboveGround;
        }
    }
    return 0;
}

float3 GroundSurfaceColour(float3 world, float3 normal, float tipAccent)
{
    float lit = LightBand(normal,.75);
    float3 ground = GroundColour(lerp(lit,1-lit,tipAccent),world.xz);
    float2 casterPivot;
    float cover = GroundShadowCoverage(world, casterPivot);
    if (cover > 0)
    {
        float tint = RadialTint(casterPivot,_ArenaShadowRadii);
        ground = lerp(ground,ObstacleColour(tint,1-tipAccent),cover);
    }
    return ground;
}

float3 EnemyEyeCoral(float night)
{
    return lerp(float3(246,83,85), float3(255,104,111), night);
}

half4 OutputColour(float3 srgb)
{
    #ifndef UNITY_COLORSPACE_GAMMA
        srgb = GammaToLinearSpace(srgb);
    #endif
    return half4(srgb,1);
}
#endif
