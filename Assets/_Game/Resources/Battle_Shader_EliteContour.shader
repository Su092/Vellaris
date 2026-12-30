Shader "Hidden/Battle/Elite Silhouette"
{
    SubShader
    {
        CGINCLUDE
        #include "../Res/Shaders/Arena/Arena_Shader_Palette.cginc"
        float _EliteSilhouetteId, _ArenaNightBlend;
        float4 _EliteSilhouetteStep, _BossContourCenter;
        sampler2D _EliteSilhouetteMask;

        float4 vert(appdata_base v) : SV_POSITION { return UnityObjectToClipPos(v.vertex); }
        float mask(float4 pos : SV_POSITION) : SV_Target { return _EliteSilhouetteId; }

        half4 edge(float4 pos : SV_POSITION) : SV_Target
        {
            float2 texel = _EliteSilhouetteStep.xy;
            float2 uv = pos.xy * texel;
            const float2 directions[8] = {
                float2(1,0), float2(-1,0), float2(0,1), float2(0,-1),
                float2(.707,.707), float2(-.707,.707), float2(.707,-.707), float2(-.707,-.707)
            };
            bool boss = _EliteSilhouetteId < 0;
            float radius = _EliteSilhouetteStep.z * (boss ? 1.55 : 1.0);
            float lift = 0;
            if (boss)
            {
                // Anchor the rising crests to the boss as the camera moves.
                float2 p = uv;
                #if UNITY_UV_STARTS_AT_TOP
                    p.y = 1 - p.y;
                #endif
                p = (p - _BossContourCenter.xy) / (texel * _EliteSilhouetteStep.z);
                float t = _EliteSilhouetteStep.w;
                float rise = p.y * .24 - t * 3.2;
                float curl = sin(p.x * .63 + .8 * sin(rise));
                float crest = saturate(.45 + .4 * curl + .3 * sin(rise + p.x * .21));
                float pulse = .5 + .5 * sin(t * 1.8 + .035 * p.x);
                lift = 2.6 * _EliteSilhouetteStep.z * crest * crest * smoothstep(.38, 1., pulse);
            }
            float different = 0;
            [unroll] for (int i = 0; i < 8; i++)
            {
                // Sample below the pixel so the lower rim grows upward into tapered tongues.
                float2 dir = directions[i];
                float down = dir.y;
                #if !UNITY_UV_STARTS_AT_TOP
                    down = -down;
                #endif
                float2 offset = round(dir * (radius + lift * saturate(.45 + down))) * texel;
                float id = tex2D(_EliteSilhouetteMask, clamp(uv + offset, .5 * texel, 1 - .5 * texel)).r;
                different = max(different, abs(id - _EliteSilhouetteId));
            }
            clip(different - .5);
            return OutputColour(EnemyEyeCoral(_ArenaNightBlend) / 255.);
        }
        ENDCG

        Pass
        {
            ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment mask
            ENDCG
        }
        Pass
        {
            // Only visible body pixels can receive ink. A wall cannot acquire a contour.
            ZTest LEqual
            ZWrite Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment edge
            ENDCG
        }
    }
}
