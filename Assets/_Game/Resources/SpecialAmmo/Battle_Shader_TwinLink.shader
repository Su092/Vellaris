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
                float v=y-offset;
                float k=smoothstep(.0,.11,min(front,1-front))*smoothstep(.42,1.5,span);
                float narrow=lerp(.35,1.0,sqrt(saturate(_Poles.w)));
                float x=(u-front)*span/narrow;
                float z=saturate((.13-x)/.4);
                float body=sqrt(saturate(1-pow(abs(z*2-1),2)))*(1.26-.74*z);
                float endcap=smoothstep(0,.11,min(u,1-u)*span);
                float tail=smoothstep(.18,.39,-x)*(1-smoothstep(.39,.52,-x));
                float channel=(.022+.018*(1-u))*lerp(.35,1,endcap);
                float width=max(channel*(1-.75*tail*k),(.094*body+.008)*k)*narrow;
                float fin=.087*tail*k*narrow;
                float edge=max(aa,width);
                float mask=1-smoothstep(edge-aa,edge+aa,abs(v));
                float fork=(1-smoothstep(max(.004,fin*.30)-aa,max(.004,fin*.30)+aa,abs(abs(v)-fin*.90)))*smoothstep(.01,.68,tail)*k;
                float3 cream=float3(1,.954,.823), plum=float3(.248,.145,.252);
                float3 base=lerp(plum,cream,ivory);
                float3 accent=lerp(float3(.39,.89,.80),float3(.98,.42,.37),ivory);
                float brush=saturate((.12+.60*smoothstep(.06*width,.64*width,v*side))*body*k + tail*.19*k);
                float3 col=lerp(base,accent,brush);
                float2 starD=abs(float2(x-.023,v/narrow));
                float sparkle=sqrt(starD.x)+sqrt(starD.y);
                float eye=(1-smoothstep(.206,.22+aa*.75,sparkle))*k;
                col=lerp(col,lerp(float3(.67,1,.92),float3(.90,.29,.29),ivory),eye);
                float opacity=saturate(.76+.24*(1-u)+body*k);
                return float4(col,max(fork,mask*width/edge)*opacity);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float u = saturate(i.uv.x);
                float y = (i.uv.y-.5)*_Poles.z;
                float aa = clamp(.65*fwidth(y),.002,.035);
                float t = _Current.x;
                float beat = frac(t/1.06);
                float span = _Current.z;
                float bow = 4*u*(1-u);
                // Move the crossings down the span; the strands alternate over and under.
                float phase = 7.65*u - 6.6*t + .38*sin(4.4*t);
                float wave, depth;
                sincos(phase, wave, depth);
                float swell = .152 + .016*cos(6.283185*beat);
                float offset = swell * bow * wave * smoothstep(0,1.8,span) * sqrt(saturate(_Poles.w));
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
