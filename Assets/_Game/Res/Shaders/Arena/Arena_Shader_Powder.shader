Shader "S/Outdoor/Powder"
{
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Out { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 col:COLOR; };
            Out vert(appdata_full v)
            {
                Out o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy*2.-1.;
                o.col=v.color;
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float r=dot(i.uv,i.uv);
                return float4(.73,.85,1.,i.col.a*(1.-smoothstep(.2,1.,r)));
            }
            ENDCG
        }
    }
}
