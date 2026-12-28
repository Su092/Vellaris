Shader "Battle/Core Brush"
{
    SubShader
    {
        Tags { "Queue"="Transparent+30" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Cull Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _GameFxFade, _ArenaNightBlend;
            struct Output { float4 pos : SV_POSITION; half4 color : COLOR; };
            Output vert(float4 position : POSITION, half4 color : COLOR)
            {
                Output o;
                o.pos = UnityObjectToClipPos(position);
                color.rgb *= 1-.12*_ArenaNightBlend;
                #ifndef UNITY_COLORSPACE_GAMMA
                    color.rgb = GammaToLinearSpace(color.rgb);
                #endif
                o.color = half4(color.rgb, color.a*saturate(1-_GameFxFade));
                return o;
            }
            half4 frag(Output i) : SV_Target { return i.color; }
            ENDCG
        }
    }
}
