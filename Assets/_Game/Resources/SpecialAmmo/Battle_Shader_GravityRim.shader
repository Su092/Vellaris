Shader "Battle/Gravity Rim"
{
    Properties { [PerRendererData] _RimState ("Angle, pulse, life", Vector) = (0,0,1,0) }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _RimState;
            float _GameFxFade;
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(appdata_base v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }
            float lineMask(float v, float center, float width, float aa)
            {
                return 1 - smoothstep(max(0, width-aa), width+aa, abs(v-center));
            }
            half4 frag(Output i) : SV_Target
            {
                float v = i.uv.y;
                float aa = clamp(.62 * fwidth(v), .004, .105);
                float arc = cos(6.2831853 * i.uv.x - _RimState.x);
                float shine = smoothstep(.944, .999, arc);
                float pulse = _RimState.y;
                float crest = lineMask(v, .693, .037 + .026 * shine, aa);
                float inner = lineMask(v, .398, .020, aa);
                float lip = lineMask(v, .823, .018, aa) * .56;
                float glaze = saturate(max(crest, max(inner * .80, lip)) * (.89 + .13 * shine + .14 * pulse));
                float body = smoothstep(0, .54, v) * (1 - smoothstep(.88, 1, v));
                float3 ink = lerp(float3(.405,.226,.32), float3(.225,.124,.209), smoothstep(.57,.89,v));
                float3 col = lerp(ink, float3(1,.954,.845), glaze);
                float opacity = body * (.52 + .09 * pulse) * (1 - .37 * smoothstep(.74, .91, v)) + glaze * .34;
                #ifndef UNITY_COLORSPACE_GAMMA
                    col = GammaToLinearSpace(col);
                #endif
                return half4(col, saturate(opacity) * _RimState.z * (1 - _GameFxFade));
            }
            ENDCG
        }
    }
}
