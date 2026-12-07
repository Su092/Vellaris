Shader "S/StartRoom/Interior"
{
    Properties
    {
        _Color ("Base color", Color) = (1,1,1,1)
        _NightColor ("Night pigment", Color) = (.50,.17,.52,1)
        _ShadeTint ("Shadow tint", Color) = (.81,.67,.76,1)
        [Toggle] _PearlLustre ("Pearl lustre", Float) = 0
        [Toggle] _MesaFrieze ("Painted mesa frieze", Float) = 0
        _EmissionColor ("Emission", Color) = (0,0,0,0)
        _Glossiness ("Smoothness", Range(0,1)) = 0.3
        _Metallic ("Metallic", Range(0,1)) = 0
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #include "../Arena/Arena_Shader_Palette.cginc"
            #include "AutoLight.cginc"

            half4 _Color, _NightColor, _ShadeTint, _EmissionColor;
            half _MesaFrieze, _PearlLustre;
            half _Metallic, _Glossiness;
            float _ArenaNightBlend;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 world : TEXCOORD1;
                SHADOW_COORDS(2)
            };
            Varyings vert(appdata_full v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                TRANSFER_SHADOW(o);
                return o;
            }
            half4 frag(Varyings i, fixed facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.normal) * (facing < 0 ? -1 : 1);
                float lit = LightBand(n, .24);
                float sun = smoothstep(.4, .65, SHADOW_ATTENUATION(i));
                float night = saturate(_ArenaNightBlend);
                float3 dayPigment = _Color.rgb;
                float3 nightPigment = _NightColor.rgb;
                float3 shadeTint = _ShadeTint.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    dayPigment = LinearToGammaSpace(dayPigment);
                    nightPigment = LinearToGammaSpace(nightPigment);
                    shadeTint = LinearToGammaSpace(shadeTint);
                #endif
                float3 colour = lerp(dayPigment, nightPigment, night);
                if (_MesaFrieze > .5)
                {
                    // Carry the painted landscape across the separate wall and window meshes.
                    float along = i.world.x + i.world.z;
                    float ridge = saturate(2.8 * sin(along * 1.24) + .65 * sin(along * 2.1));
                    float height = .74 + .38 * ridge + .06 * sin(along * 2.7);
                    float edge = max(.001, fwidth(i.world.y - height));
                    float paint = 1 - smoothstep(-edge, edge, i.world.y - height);
                    colour = lerp(colour, lerp(float3(.82,.51,.53), float3(.32,.12,.40), night), paint);
                }
                // Window fill keeps face direction readable under the ceiling's cast shadow.
                float side = LightBand(n, -.32);
                float facingLight = .45 * side + .55 * lit;
                float lightLevel = facingLight * lerp(.58, 1, sun);
                colour = lerp(colour * shadeTint, colour, lightLevel);
                if (_PearlLustre > .5)
                {
                    float3 viewNormal = mul((float3x3)UNITY_MATRIX_V, n);
                    float facet = dot(viewNormal, normalize(float3(-.46,.64,.61)));
                    float width = max(.002, fwidth(facet));
                    float sheen = smoothstep(.29 - width, .29 + width, facet);
                    float glint = smoothstep(.94 - width, .94 + width, facet);
                    colour *= lerp(float3(.76,.82,.91), 1, sheen);
                    colour = lerp(colour, float3(.98,.91,.83), glint * .72);
                }
                float3 halfway = normalize(normalize(_WorldSpaceLightPos0.xyz) + normalize(_WorldSpaceCameraPos - i.world));
                colour += lit * sun * _Metallic * .07 * smoothstep(1 - .14 * _Glossiness, 1, dot(n, halfway));
                half4 output = OutputColour(colour);
                // Emitting surfaces keep their local colour as the surrounding daylight falls away.
                output.rgb += _EmissionColor.rgb * lerp(.68, .80, night);
                output.rgb *= _Color.a;
                output.a = _Color.a;
                return output;
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct Varyings { V2F_SHADOW_CASTER; };
            Varyings vert(appdata_base v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 frag(Varyings i) : SV_Target
            {
                clip(_Color.a - .99);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
