Shader "Battle/Porcelain Energy Stroke"
{
    Properties { _Petal ("Particle brush", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float _GameFxFade;
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            half _Petal;
            Output vert(Input v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float edge = lerp(abs(p.y), dot(p,p), _Petal);
                float aa = max(fwidth(edge), .018);
                half alpha = 1 - smoothstep(1-aa,1+aa,edge);
                fixed3 rim = lerp(fixed3(.51,.77,.72), i.color.rgb, _Petal);
                fixed3 ivory = lerp(fixed3(1,.965,.83), i.color.rgb, _Petal * .76);
                fixed3 pigment = lerp(ivory,rim,smoothstep(.54-aa,.54+aa,edge));
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = GammaToLinearSpace(pigment);
                #endif
                return fixed4(pigment,alpha*i.color.a * (1 - _GameFxFade));
            }
            ENDCG
        }
    }
}
