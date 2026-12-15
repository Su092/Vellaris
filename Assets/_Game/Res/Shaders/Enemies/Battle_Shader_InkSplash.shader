Shader "S/Battle/Ink Splash"
{
    Properties { _Opacity ("Opacity", Range(0,1)) = 1 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Back
            ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float _GameFxFade;
            #include "../Arena/Arena_Shader_Palette.cginc"
            float _Opacity, _ArenaNightBlend;

            struct Input { float4 vertex : POSITION; float4 color : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; float sheen : TEXCOORD0; };

            Varyings vert(Input v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.sheen = v.color.r;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 ink = lerp(float3(45,24,42), float3(30,16,44), _ArenaNightBlend);
                ink += float3(-14,12,-13) * _ArenaGreenBlend;
                ink += smoothstep(.70,.78,i.sheen) * float3(29,15,23);
                half4 c = OutputColour(ink / 255.0);
                c.a = _Opacity * (1 - _GameFxFade);
                return c;
            }
            ENDCG
        }
    }
}
