#ifndef CORAL_CHANTERELLE
#define CORAL_CHANTERELLE
#include "Arena_Shader_Palette.cginc"
float3 _ToneCloud;
struct GroveColors {float3 mist, stem, cap, gill;};
GroveColors CoralPalette(){
    GroveColors c;
    c.mist=lerp(_ToneGroundLight,float3(.205,.33,.405),_Night);
    c.stem=lerp(_ToneNearLight,float3(.065,.147,.22),_Night);
    c.cap=lerp(_ToneNearShade,float3(.67,.245,.32),_Night);
    c.gill=lerp(_ToneCloud,float3(1.,.70,.36),_Night);
    c.mist=lerp(c.mist,float3(.74,.78,.48),_ArenaGreenBlend);
    c.stem=lerp(c.stem,float3(.20,.44,.29),_ArenaGreenBlend);
    c.cap=lerp(c.cap,float3(.32,.56,.37),_ArenaGreenBlend);
    c.gill=lerp(c.gill,float3(.94,.91,.73),_ArenaGreenBlend);
    return c;
}
#endif
