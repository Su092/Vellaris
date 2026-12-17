Shader "S/Outdoor/Station Guide"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Vertex { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; float across : TEXCOORD0; half4 color : COLOR; };
            Varyings vert(Vertex v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.across = v.uv.y * 2 - 1;
                o.color = v.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float r = abs(i.across);
                float core = 1 - smoothstep(.14,.43,r);
                float halo = 1 - smoothstep(.18,1,r);
                half shine = .52h * (1 - smoothstep(0, .13, r));
                return half4(lerp(i.color.rgb, half3(1,1,1), shine), i.color.a * (.69*core + .23*halo));
            }
            ENDCG
        }
    }
}
