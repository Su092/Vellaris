Shader "S/Outdoor/Map08 Sky"
{
    Properties { 
 _Night ("Night blend", Range(0,1)) = 0 }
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
            #include "Arena_Shader_Map08Palette.cginc"
            struct Varyings { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; };
            Varyings vert(float4 v : POSITION)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v);
                o.ray = v.xyz;
                return o;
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
                GroveColors c=CoralPalette();
                float3 haze=lerp(c.mist,c.gill,.42-.34*_Night);
                float3 top=lerp(lerp(c.cap,c.gill,.47),c.stem,_Night);
                float3 col = lerp(haze,top,smoothstep(.035,.405,y));
                float wind = .252+.11*ridge(t+.083,11,3)+.036*ridge(t,36,6);
                float d = .086*ridge(t+.008,9,18)+.018*ridge(t,56,36)-.045;
                float cloud = below(d-abs(y-wind)) * smoothstep(.0,.007,d)*smoothstep(.07,.135,abs(frac(t-.079+.5)-.5));
                float along = frac(t+.047+.5)-.5;
                float width = saturate(1.-abs(along)*14.);
                float ribbon = .257-along*.173+.027*ridge(t,45,31)+.022*ridge(t,15,11);
                float rim = width*(.016+.031*ridge(t,44,29)+.011*ridge(t,119,8));
                cloud = max(cloud,below(rim-abs(y-ribbon))*smoothstep(0.,.004,rim));
                cloud *= smoothstep(.001,.011,cloud);
                col = lerp(col,lerp(c.gill,1.,.49-.44*_Night),cloud*.93);
                float rearHeight=.038+.066*ridge(t,15,5)+.023*ridge(t,49,8);
                float frontHeight=.002+.051*ridge(t,23,7)+.019*ridge(t,62,8);
                float3 peaks=lerp(c.stem,c.mist,.80);
                float3 foothills=lerp(c.stem,c.mist,.59);
                col = lerp(col,lerp(haze,peaks,smoothstep(-.08,.22,y)),below(rearHeight-y));
                col = lerp(col,foothills,below(frontHeight-y));
                return OutputColour(col);
            }
            ENDCG
        }
    }
}
