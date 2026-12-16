Shader "S/Arena/Tavern"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [NoScaleOffset] _EmissionMap ("Lamp mask", 2D) = "black" {}
        [HDR] _EmissionColor ("Lamp intensity", Color) = (0,0,0,0)
        _TavernFill ("Room lamp strength", Range(0,1)) = 1
        [Toggle] _Floor ("Ground surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Arena_Shader_Palette.cginc"
            #include "Arena_Shader_TavernLighting.cginc"
            sampler2D _MainTex, _EmissionMap;
            float4 _MainTex_ST, _Color, _EmissionColor;
            float _ArenaNightBlend, _Floor, _TavernActive;
            float4 _TavernFeet[5];

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                float3 normal : TEXCOORD2;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 paint = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                float3 lamp = tex2D(_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    paint = LinearToGammaSpace(paint);
                    lamp = LinearToGammaSpace(lamp);
                #endif
                // Preserve the atlas detail and pull cool, muted surfaces away from the warm porcelain.
                float luma = dot(paint, float3(.213,.715,.072));
                paint = saturate(lerp(luma.xxx, paint, 1.27));
                float lit = TavernLightBand(i.world, i.normal);
                float3 shade = lerp(float3(.61,.56,.70), float3(.28,.30,.52), _ArenaNightBlend);
                float3 light = lerp(float3(.92,.80,.77), float3(.50,.45,.67), _ArenaNightBlend);
                float3 colour = paint * lerp(shade, light, lit);
                if (_Floor > .5 && _TavernActive > .5)
                {
                    float contact = 0;
                    [unroll] for (int k = 0; k < 5; k++)
                    {
                        float3 d = i.world - _TavernFeet[k].xyz;
                        float weight = saturate(1 - dot(d.xz,d.xz) * 4.5 - abs(d.y) * 1.4);
                        contact = max(contact, weight * _TavernFeet[k].w);
                    }
                    colour *= lerp(1, float3(.80,.69,.80), smoothstep(.24,.45,contact));
                }
                return OutputColour(saturate(colour + lamp * float3(1,.89,.64)));
            }
            ENDCG
        }
        Pass
        {
            Name "TAVERNLIGHT"
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdadd_fullshadows
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "Arena_Shader_TavernLighting.cginc"
            float _ArenaNightBlend, _TavernActive, _TavernFill;

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color;
            struct LampVaryings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                half3 normal : TEXCOORD2;
                LIGHTING_COORDS(3,4)
            };

            LampVaryings vert(appdata_full v)
            {
                LampVaryings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                TRANSFER_VERTEX_TO_FRAGMENT(o);
                return o;
            }

            half4 frag(LampVaryings i) : SV_Target
            {
                UNITY_LIGHT_ATTENUATION(atten, i, i.world);
                half3 lightDir = normalize(UnityWorldSpaceLightDir(i.world));
                half incidence = dot(normalize(i.normal), lightDir);
                half3 pigment = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                // Player Ink shares this pass. Keep its existing extra lights outside the room.
                if (_TavernActive < .5)
                {
                    half facing = saturate(incidence * .78 + .22);
                    half band = lerp(facing, smoothstep(.15, .54, facing), .45);
                    return half4(pigment * _LightColor0.rgb * (.065 + .52 * band) * sqrt(atten), 0);
                }
                // A lit pool and a smaller bright centre, with real-time shadow attenuation.
                float energy = atten * saturate(incidence);
                half pool = TavernBand(energy, .045);
                half core = TavernBand(energy, .23);
                half glow = (.12 * pool + .12 * core) * lerp(.75, 1.45, _ArenaNightBlend);
                return half4(pigment * _LightColor0.rgb * glow * _TavernFill, 0);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
