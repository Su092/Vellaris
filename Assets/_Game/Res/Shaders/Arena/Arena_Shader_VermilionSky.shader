Shader "S/Outdoor/Vermilion Sky"
{
    Properties { _Night ("Night blend", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Shared/Arena_Shader_Clouds.cginc"
            #include "Arena_Shader_Palette.cginc"
            float3 _ToneZenith, _ToneHorizon, _ToneCloud, _ToneFarHills, _ToneCliffLight, _ToneCliffShade;
            struct Varyings { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; };
            Varyings vert(float4 v : POSITION)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v);
                o.ray = v.xyz;
                return o;
            }
            float3 palette(float3 day, float3 night, float3 green)
            {
                return lerp(lerp(day,night,_Night),green,_ArenaGreenBlend);
            }
            // Piecewise linear ridges with periodic endpoints at the panorama seam.
            float ridge(float t, float count, float seed)
            {
                float x = frac(t) * count;
                float2 n = fmod(floor(x)+float2(0,1),count);
                float2 v = frac(sin(n*53.76+seed)*836.163);
                return lerp(v.x,v.y,frac(x));
            }
            float below(float d)
            {
                float a = max(.0004,fwidth(d)*.58);
                return smoothstep(-a,a,d);
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 r = normalize(i.ray);
                float t = atan2(r.x,r.z)/(2*UNITY_PI);
                float y = r.y;
                float3 haze = palette(_ToneHorizon,_MoonHorizon,float3(.83,.87,.64));
                float3 top = palette(_ToneZenith,_MoonZenith,float3(.36,.68,.55));
                float3 col = lerp(haze,top,smoothstep(.035,.48,y));
                float cloud = CloudLayers(t,y,r,.021,.313,1.03);
                col = lerp(col,palette(_ToneCloud,_MoonCloud,float3(.92,.91,.74)),cloud);
                float rearHeight = .069+.149*ridge(t+.045,15,4)+.038*ridge(t,49,8)+.012*ridge(t,173,7);
                float frontHeight = .004+.092*ridge(t+.014,23,7)+.029*ridge(t,61,8);
                float3 peaks = palette(_ToneFarHills,_MoonFarHills,float3(.60,.75,.56));
                float3 foothills = palette(lerp(_ToneCliffShade,_ToneCliffLight,saturate(y*6)),lerp(_MoonCliffShade,_MoonCliffLight,saturate(y*6)),float3(.54,.69,.45));
                col = lerp(col,lerp(haze,peaks,smoothstep(-.08,.22,y)),below(rearHeight-y));
                col = lerp(col,foothills,below(frontHeight-y));
                return OutputColour(col);
            }
            ENDCG
        }
    }
}
