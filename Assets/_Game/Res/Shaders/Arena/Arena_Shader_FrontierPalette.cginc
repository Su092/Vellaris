#ifndef FRONTIER_PALETTE
#define FRONTIER_PALETTE
#include "Arena_Shader_Palette.cginc"
float _Snow;
float3 _ToneCloud;

// Three authored swatches, with the same light band and radial haze as the other arenas.
struct FrontierColours { float3 floorTint, rock, accent; };
FrontierColours FrontierPalette()
{
    FrontierColours c;
    float3 floorNight = lerp(float3(.45,.24,.21),float3(.21,.325,.515),_Snow);
    float3 rockNight = lerp(float3(.30,.13,.11),float3(.066,.12,.23),_Snow);
    float3 accentNight = lerp(float3(.165,.074,.067),float3(.56,.70,.9),_Snow);
    c.floorTint = lerp(_ToneGroundLight, floorNight, _Night);
    c.rock = lerp(_ToneNearLight, rockNight, _Night);
    c.accent = lerp(lerp(_ToneNearShade,saturate(_ToneCloud*1.23),_Snow), accentNight, _Night);
    c.floorTint = lerp(c.floorTint, float3(.74,.78,.48), _ArenaGreenBlend);
    c.rock = lerp(c.rock, float3(.26,.51,.34), _ArenaGreenBlend);
    c.accent = lerp(c.accent, lerp(float3(.19,.35,.24),float3(.92,.91,.74),_Snow), _ArenaGreenBlend);
    return c;
}
#endif
