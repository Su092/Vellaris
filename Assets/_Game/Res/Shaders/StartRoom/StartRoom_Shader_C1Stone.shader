Shader "S/StartRoom/C1 Stone"
{
    Properties
    {
        [HideInInspector] _TavernLightBand ("Tavern key-light band", Range(0,1)) = 1
        _Lift ("Frame lift (metres)", Range(0,.06)) = .028
        _Drift ("Shard drift (metres)", Range(0,.10)) = .054
        _TimeOffset ("Time offset", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        float _Lift, _Drift, _TimeOffset;

        #include "StartRoom_Shader_C1Hover.cginc"

        // Alpha stores a rigid piece ID in each LOD. 72 and 112 are the two feet.
        float3 motion(float alpha, float t)
        {
            float3 hover = float3(0, C1Hover(t), 0);
            float id = floor(alpha * 255 + .5);
            if (id == 72 || id == 112) return hover;

            float phase = id * 1.723;
            float rate = .79 + .69 * frac(id * .618034);
            float slow = sin(.49*t + phase);
            float s, c;
            sincos(t * rate + phase + .64 * slow, s, c);
            float sway = sin(t * (.53 + .41*rate) - phase);
            if (id > 128)
                return hover + _Drift * float3(.32*c + .14*slow, .74*s + .26*sway, .28*sway);
            return hover + _Lift * float3(.19*c, .43*s + .16*slow, .14*sway);
        }
        ENDCG
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "../Arena/Arena_Shader_TavernLighting.cginc"
            float _ArenaNightBlend, _TavernActive;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 local : TEXCOORD2;
                half4 color : COLOR;
            };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                v.vertex.xyz += motion(v.color.a, _Time.y + _TimeOffset);
                o.local = v.vertex.xyz;
                o.world = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float night = saturate(_ArenaNightBlend);
                float key = TavernLightBand(i.world,n);
                if (_TavernActive < .5)
                    key = TavernBand(dot(n,normalize(_WorldSpaceLightPos0.xyz + float3(0,.001,0))),.24);
                float lit = .53 * key + .47 * saturate(n.y + .06);
                half3 shadow = lerp(half3(.74,.71,.84), half3(.46,.44,.69), night);
                half3 light = lerp(half3(1,.96,.93), half3(.64,.67,.92),night);
                half3 paint = lerp(i.color.rgb,half3(.61,.57,.69),.45) + half3(.035,.019,.018);
                half3 col = paint * lerp(shadow,light,lit);
                // Catch the room's soft highlights on the brighter cut faces.
                col += half3(.126,.107,.103) * smoothstep(.415,.51,i.color.g) * (1-.45*night);
                float3 toGate = float3(0,clamp(i.local.y,.12,2.41),0) - i.local;
                float inward = saturate(dot(n,normalize(UnityObjectToWorldDir(toGate))));
                float falloff = 1-smoothstep(.32,.98,length(toGate));
                float t = _Time.y + _TimeOffset;
                float pulse = .93 + .07*sin(1.45*t - i.local.y*2.1 + .8*sin(.77*t + i.local.x*3));
                half3 spill = lerp(half3(1,.88,.87),half3(.95,.79,1),night);
                col += spill * (inward*.43+.055) * falloff * pulse;
                return half4(col,1);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
            #pragma multi_compile_shadowcaster
            struct Varyings { V2F_SHADOW_CASTER; };
            Varyings shadowVert(appdata_full v)
            {
                Varyings o;
                v.vertex.xyz += motion(v.color.a, _Time.y + _TimeOffset);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 shadowFrag(Varyings i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}
