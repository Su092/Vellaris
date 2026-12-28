#ifndef BATTLE_PORCELAIN_INCLUDED
#define BATTLE_PORCELAIN_INCLUDED
#include "../Arena/Arena_Shader_Palette.cginc"
#include "../Arena/Arena_Shader_TavernLighting.cginc"

sampler2D _MainTex;
float _ArenaNightBlend, _PorcelainGrey, _TavernActive, _DewFinish;

// Both the skinned splash and the terrain stamps use this atlas and palette.
// Keep the unattenuated light for the moving wave crest.
float3 ShadePorcelain(float2 uv, float3 normal, float3 view, float crease, float crown, out float3 light)
{
    float3 pigment = tex2D(_MainTex, uv).rgb;
    #ifndef UNITY_COLORSPACE_GAMMA
        pigment = LinearToGammaSpace(pigment);
    #endif
    // Only the light porcelain in the atlas picks up the neutral grey.
    float luminance = dot(pigment, float3(.2126, .7152, .0722));
    float porcelain = smoothstep(.60, .85, luminance);
    pigment = lerp(pigment, float3(.5, .5, .5), porcelain * _PorcelainGrey);
    if (_TavernActive > .5)
    {
        float3 world = _WorldSpaceCameraPos - view;
        float key = TavernLightBand(world, normal);
        float3 shadow = lerp(float3(.692,.636,.765), float3(.533,.473,.64), _ArenaNightBlend);
        float3 cream = lerp(float3(.947,.897,.934), float3(.897,.823,.897), _ArenaNightBlend);
        light = cream;
        return pigment * lerp(shadow, cream, key);
    }
    pigment *= lerp(1.0, .90, porcelain * _ArenaNightBlend);
    float lit = LightBand(normal, .23);
    float3 shade = lerp(float3(.79,.72,.79), float3(.55,.51,.68), _ArenaNightBlend);
    light = lerp(float3(1,.98,.97), float3(.89,.86,.99), _ArenaNightBlend);
    shade += float3(-.06,.07,-.13) * _ArenaGreenBlend;
    light += float3(-.02,.02,-.09) * _ArenaGreenBlend;
    float3 colour = pigment * lerp(shade, light, lit);
    if (crown > .5)
    {
        float3 n = normalize(normal);
        float3 l = normalize(_WorldSpaceLightPos0.xyz);
        float diffuse = smoothstep(-.65, .85, dot(n, l));
        float3 halfVector = normalize(normalize(view) + l);
        float glint = smoothstep(.86, .985, dot(n, halfVector));
        colour = pigment * lerp(.86 * shade, light, diffuse) * (1 - .15 * crease);
        colour = lerp(colour, light, .43 * glint);
    }
    else if (_DewFinish > 0)
    {
        // Keep the same porcelain bands as the projectile, with a small specular glint.
        float3 halfVector = normalize(normalize(view) + normalize(_WorldSpaceLightPos0.xyz));
        float shine = smoothstep(.95, .99, dot(normalize(normal), halfVector));
        colour = lerp(colour, light, shine * _DewFinish);
    }
    return colour;
}
#endif
