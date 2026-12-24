Shader "S/Outdoor/Tumbleweed Shadow"
{
    SubShader
    {
        Tags { "Queue"="Transparent-50" "RenderType"="Transparent" }
        Blend DstColor Zero
        ZWrite Off Cull Off Offset -1,-1
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Varying { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Varying vert(appdata_base v)
            {
                Varying o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy*2-1;
                return o;
            }
            half4 frag(Varying i):SV_Target
            {
                float w=1.-smoothstep(.14,1.,dot(i.uv,i.uv));
                float3 c=lerp(1.,float3(.83,.65,.58),w);
                #ifndef UNITY_COLORSPACE_GAMMA
                    c=GammaToLinearSpace(c);
                #endif
                return half4(c,1);
            }
            ENDCG
        }
    }
}
