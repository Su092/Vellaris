Shader "S/UI/Menu Dew Focus"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        _FocusTime ("Seconds selected", Float) = -1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 tint : COLOR; };
            float _FocusTime;

            // Distance to a triangular core with circular fillets at all three corners.
            float roundedArrow(float2 p)
            {
                p.y = abs(p.y);
                float2 top = float2(-0.26, 0.45);
                float2 side = float2(0.78, -0.45);
                float2 fromTop = p - top;
                float2 nearest = top + side * saturate(dot(fromTop, side) / dot(side, side));
                float sideDistance = length(p - nearest);
                float backDistance = length(float2(p.x - top.x, max(fromTop.y, 0.0)));
                bool inside = p.x >= top.x && dot(fromTop, float2(-side.y, side.x)) <= 0.0;
                return min(sideDistance, backDistance) * (inside ? -1.0 : 1.0) - 0.14;
            }
            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.tint = v.color;
                return o;
            }

            fixed4 frag(Varyings i) : SV_Target
            {
                float2 p = 2.0 * i.uv - 1.0;
                float arrow = roundedArrow(p);
                if (_FocusTime < 0.0)
                {
                    float coverage = saturate(0.5 - arrow / max(fwidth(arrow), 0.001));
                    return fixed4(0.52, 0.94, 0.80, coverage) * i.tint;
                }

                float t = smoothstep(0.20, 0.64, _FocusTime);
                float wave = (_FocusTime - 0.64) * (2.0 * UNITY_PI / 1.60);
                // A slow lift, squash and travelling side ripple, like the arena dew pearl.
                p.y -= 0.085 * sin(wave);
                float stretch = 1.0 + 0.095 * sin(wave - 0.6);
                p *= float2(stretch, 1.0 / stretch);
                p.x -= 0.10 * (p.y * p.y - 0.2) * sin(wave + p.y * 2.8);
                float bead = length(p) - 0.70;
                float dist = lerp(arrow, bead, t);
                float coverage = saturate(0.5 - dist / max(fwidth(dist), 0.001));

                float3 mint = float3(0.52, 0.94, 0.80);
                float3 shade = float3(0.34, 0.69, 0.59);
                // One flat shadow follows the surface instead of a fixed glossy highlight.
                float edge = length((p - float2(-0.18, 0.25)) * float2(0.94, 1.0)) - 0.73;
                float aa = max(fwidth(edge), 0.001);
                float3 color = lerp(mint, shade, t * smoothstep(-aa, aa, edge));
                return fixed4(color, coverage * i.tint.a);
            }
            ENDCG
        }
    }
}
