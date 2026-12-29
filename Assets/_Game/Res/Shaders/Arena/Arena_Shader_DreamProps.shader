Shader "S/Outdoor/Dream Props"
{
    Properties
    {
        _ShadowTint ("Shadow tint", Color) = (0.72,0.81,0.94,1)
        _Threshold ("Band threshold", Range(-1,1)) = 0.24
        _TavernLightBand ("Tavern key-light band", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Arena_Shader_Palette.cginc"
            #include "Arena_Shader_TavernLighting.cginc"
            float _TavernActive, _ArenaNightBlend;
            half4 _ShadowTint;
            float _Threshold;
            struct Attr {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings {
                float4 pos : SV_POSITION;
                half3 color : COLOR0;
                float3 normal : TEXCOORD0;
                float3 world : TEXCOORD1;
            };
            Varyings vert(Attr v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color.rgb;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // The tavern has point lights only. Keep treads readable even under a frontal lamp.
                if (_TavernActive > .5)
                {
                    float key = TavernLightBand(i.world, i.normal);
                    float lit = .45 * key + .55 * saturate(normalize(i.normal).y);
                    half3 tint = lerp(_ShadowTint.rgb, half3(1,1,1), lit);
                    tint *= lerp(half3(1,1,1), half3(.63,.65,.87), _ArenaNightBlend);
                    return half4(i.color * tint, 1);
                }
                float band = LightBand(i.normal, _Threshold);
                return half4(i.color * lerp(_ShadowTint.rgb, half3(1,1,1), band), 1);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
