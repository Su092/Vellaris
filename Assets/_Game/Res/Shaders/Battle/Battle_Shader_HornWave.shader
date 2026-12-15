Shader "S/Battle/Horn Pressure Wave"
{
    Properties
    {
        [PerRendererData] _WaveMask ("Surviving wavefront", 2D) = "white" {}
        [PerRendererData] _WavePhase ("Ripple phase", Float) = 0
        [PerRendererData] _Progress ("Lifetime fraction", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float _GameFxFade;
            #include "UnityCG.cginc"
            sampler2D _WaveMask;
            float _Progress, _WavePhase;

            // Move each crest across the curved surface so the cover mask stays in world alignment.
            float ring(float2 p, float radius, float phase, float width)
            {
                float t = phase + .48*sin(.69*phase);
                float2 offset = float2(sin(t) + .37*sin(1.81*t), cos(1.27*t) + .33*sin(2.07*t));
                float2 q = p - .022*offset;
                float angle = atan2(q.y, q.x + .000001);
                float ripple = .014*sin(3*angle + t) + .009*sin(5*angle - 1.35*t);
                float d = abs(length(q) - radius + ripple);
                float aa = clamp(fwidth(length(q)), .007, .065);
                float crest = 1 - smoothstep(width, width + aa, d);
                float glow = exp(-48*d);
                return (.84*crest + .16*glow) * (.88 + .12*cos(2*angle + .58*t));
            }

            half4 frag(v2f_img i) : SV_Target
            {
                float2 p = i.uv*2-1;
                float rear = ring(p, .92, _WavePhase*.83 + 4.7, .014);
                float middle = ring(p, .68, _WavePhase*1.19 + 12.3, .012);
                float leading = ring(p, .42, _WavePhase*1.47 + 1.9, .010);
                float strength = .92*rear + .74*middle + .69*leading;
                float coverage = smoothstep(.25,.75,tex2D(_WaveMask,i.uv).r);
                float3 tint = lerp(float3(.68,.88,.78), float3(1,.965,.84), saturate(rear+.7*leading));
                return half4(tint, (1 - _GameFxFade) * strength * coverage * saturate(1-_Progress));
            }
            ENDCG
        }
    }
}
