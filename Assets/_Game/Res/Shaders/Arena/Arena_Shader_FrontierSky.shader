Shader "S/Outdoor/Frontier Sky"
{
    Properties { _Snow ("Snow", Float) = 0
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
            #include "Arena_Shader_FrontierPalette.cginc"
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
                FrontierColours c=FrontierPalette();
                float3 haze=lerp(c.floorTint*1.15,c.floorTint*.87,_Snow);
                float3 top=c.rock*lerp(1.07,.65,_Snow);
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
                col = lerp(col,lerp(c.floorTint*1.18,c.floorTint,_Snow),cloud*.93);
                float moon = length(r-normalize(float3(.363,.292,.89)));
                col += _Snow*.13*exp(-15*moon);
                col = lerp(col,c.accent*1.12,_Snow*below(.052-moon));
                float rearHeight = .069+.149*ridge(t+.045,15,4)+.038*ridge(t,49,8)+.012*ridge(t,173,7);
                float frontHeight = .004+.092*ridge(t+.014,23,7)+.029*ridge(t,61,8);
                // Sandstone plateaux have long, level tops with short sloping transitions.
                float u = frac(t+.05)*17.;
                float h = ridge(floor(u)/17.,17.,27.);
                float ledge = smoothstep(.06+.12*h,.15+.12*h,frac(u)) * (1.-smoothstep(.54+.28*h,.64+.28*h,frac(u)));
                ledge *= .4+h*.91;
                float mesa = .046+.066*ridge(t,11,18)+.079*ledge+.014*ridge(t,43,12);
                rearHeight = lerp(mesa,rearHeight,_Snow);
                float bank = frac(t+.085)*26.;
                float low = smoothstep(.04,.16,frac(bank))*(1.-smoothstep(.64,.73,frac(bank)));
                frontHeight = lerp(.012+.054*ridge(t,21,11)+.058*low*ridge(floor(bank)/26.,26.,40.)+.018*ledge,frontHeight,_Snow);
                float3 peaks=lerp(c.rock,c.floorTint,.48);
                float3 foothills=lerp(c.rock,c.floorTint,.24);
                col = lerp(col,lerp(haze,peaks,smoothstep(-.08,.22,y)),below(rearHeight-y));
                col = lerp(col,foothills,below(frontHeight-y));
                return OutputColour(col);
            }
            ENDCG
        }
    }
}
