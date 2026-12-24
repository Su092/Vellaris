Shader "Battle/Twin Link"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _GameFxFade, _ArenaNightBlend;
            float4 _Poles; // ivory at each end, ribbon width, remaining width scale
            float4 _Current; // time since link, tick duration, length, fade
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }

            // Two tapered brush strokes. Each starts in the glaze of its own bead.
            float4 stroke(float u, float y, float offset, float side, float ivory, float front, float aa)
            {
                float span = max(.01, _Current.z);
                // A rounded leading edge pulls a longer, tapering wake behind it.
                float x = (u-front)*clamp(span,2.0,5.5);
                float weight = smoothstep(0,.10,min(front,1-front));
                float lead = weight * exp2(-x*x*28);
                float trail = weight * exp2(-abs(x)*2.75)*smoothstep(0,.18,-x);
                float inside = smoothstep(0,.21, min(u,1-u)*span);
                float width = (.010 + .022*(1-u) + .040*lead + .022*trail) * (.38+.62*inside) * _Poles.w;
                float v = y - offset;
                // Keep subpixel strokes continuous while conserving their coverage.
                float edgeWidth = max(width, aa);
                float mask = 1-smoothstep(edgeWidth-aa, edgeWidth+aa, abs(v));
                float3 cream = float3(1,.941,.851);
                float3 plum = float3(.357,.220,.329);
                float3 glaze = lerp(plum, cream, ivory);
                float3 accent = lerp(float3(.58,.94,.84),float3(.99,.47,.43),ivory);
                float edge = smoothstep(.18*width, width, v*side);
                float tint = saturate((.46 + .54*edge)*lead + (1.05*edge + .40)*trail);
                float3 color = lerp(glaze,accent,tint);
                float opacity = saturate(.54 + .43*(1-u) + lead + trail) * (width/edgeWidth);
                return float4(color, mask*opacity);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float u = saturate(i.uv.x);
                float y = (i.uv.y-.5)*_Poles.z;
                float aa = clamp(.65*fwidth(y),.002,.035);
                float t = _Current.x;
                float beat = frac(t/(_Current.y*2));
                float span = _Current.z;
                float bow = 4*u*(1-u);
                // Move the crossings down the span; the strands alternate over and under.
                float phase = 7.65*u - 6.6*t + .38*sin(4.4*t);
                float wave, depth;
                sincos(phase, wave, depth);
                float swell = .147 + .018*cos(12.56637*beat);
                float offset = swell * bow * wave * smoothstep(0,1.8,span) * _Poles.w;
                float4 a = stroke(u,y, offset, 1,_Poles.x,beat,aa);
                float4 b = stroke(1-u,y,-offset,-1,_Poles.y,beat,aa);
                float over = smoothstep(-.35,.35,depth);
                float overlap = a.a*b.a;
                float alpha = a.a + b.a - overlap;
                float3 color = (a.rgb*(a.a-overlap*(1-over)) + b.rgb*(b.a-overlap*over))/max(.0001,alpha);
                color *= 1-.12*_ArenaNightBlend;
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color,alpha*_Current.w*(1-_GameFxFade));
            }
            ENDCG
        }
    }
}
