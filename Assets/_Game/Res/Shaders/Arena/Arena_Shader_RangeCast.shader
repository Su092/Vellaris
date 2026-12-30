Shader "Hidden/Tavern/RangeCast"
{
    SubShader
    {
        Pass
        {
            Cull Off ZTest Always ZWrite Off
            Blend One One
            BlendOp Max
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Arena_Shader_RangeProjection.cginc"

            float _CasterFloor;
            struct Varyings { float4 position : SV_POSITION; float height : TEXCOORD0; };

            Varyings vert(appdata_base v)
            {
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                Varyings o;
                o.position = float4(TavernShadowUV(world, _CasterFloor) * 2 - 1, .5, 1);
                #if UNITY_UV_STARTS_AT_TOP
                    o.position.y = -o.position.y;
                #endif
                o.height = world.y - 4.4 * _CasterFloor;
                return o;
            }

            float frag(Varyings i) : SV_Target { clip(3.1 - i.height); return i.height; }
            ENDCG
        }
    }
}

