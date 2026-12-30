Shader "Hidden/Tavern/BakeVisibility"
{
    SubShader
    {
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Varyings { float4 pos : SV_POSITION; float3 world : TEXCOORD0; };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float frag(Varyings i) : SV_Target
            {
                return length(i.world - _WorldSpaceCameraPos);
            }
            ENDCG
        }
    }
}
