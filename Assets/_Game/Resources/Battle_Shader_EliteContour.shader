Shader "Hidden/Battle/Elite Silhouette"
{
    SubShader
    {
        CGINCLUDE
        #include "../Res/Shaders/Arena/Arena_Shader_Palette.cginc"
        float _EliteSilhouetteId, _ArenaNightBlend;
        float4 _EliteSilhouetteStep;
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
            float different = 0;
            [unroll] for (int i = 0; i < 8; i++)
            {
                float2 offset = round(directions[i] * radius) * texel;
                float id = tex2D(_EliteSilhouetteMask, clamp(uv + offset, .5 * texel, 1 - .5 * texel)).r;
                different = max(different, abs(id - _EliteSilhouetteId));
            }
            clip(different - .5);
            // Move the highlight along the rim without shifting the silhouette or its depth.
            float seconds = _EliteSilhouetteStep.w;
            float phase = uv.y * 2.5 + uv.x * .35 - seconds * (boss ? .80 : .55);
            float wave = .5 + .5 * sin(6.2831853 * phase);
            float3 coral = EnemyEyeCoral(_ArenaNightBlend);
            float3 low = boss ? float3(212, 35, 54) : coral * .88;
            float3 high = boss ? float3(255, 152, 93) : lerp(coral, float3(255, 140, 105), .65);
            return OutputColour(lerp(low, high, wave) / 255.);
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
