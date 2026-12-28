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
            float4 _WakeFlow; // local phase, flexibility, glaze tint, enable
            fixed4 Wake(float2 uv, float alpha)
            {
                float u = saturate(uv.x);
                float y = uv.y*2-1;
                float beat = _WakeFlow.x;
                float bend = _WakeFlow.y;
                float tint = _WakeFlow.z;
                // The leading edge stays on the socket. Each wave arrives later towards the tip.
                float phase = 6.283185*(1.26*u-beat);
                float wave = sin(phase);
                float run = saturate(.5+.5*cos(phase+.6));
                run *= run;
                float drift = bend*u*(1.55-.55*u)*(.69*wave+.19*sin(phase*1.6+.9*beat));
                float taper = (1-u)*(.98+.58*u);
                float halfWidth = .27*taper*(.76+1.14*run);
                float dist = abs(y-drift);
                float aa = clamp(.6*fwidth(y-drift),.009,.56);
                float edge = max(aa,halfWidth);
                float mask = (1-smoothstep(edge-aa,edge+aa,dist))*halfWidth/edge;
                float rim = smoothstep(.30*edge,.97*edge,dist);
                float3 milk = float3(1,.965,.83);
                float3 jade = float3(.51,.77,.72);
                float3 outer = lerp(jade,float3(.96,.66,.49),saturate(tint)*.74);
                float3 core = lerp(milk,float3(1,.995,.93),run);
                if (tint < 0)
                {
                    core = lerp(float3(.24,.14,.25),float3(.36,.24,.38),run);
                    outer = lerp(float3(.41,.27,.38),jade,run*.72);
                }
                float3 pigment = lerp(core,outer,saturate(rim+.34*(1-run)));
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = GammaToLinearSpace(pigment);
                #endif
                return fixed4(pigment,mask*alpha*(.72+.28*run)*(1-.54*u*u)*(1-_GameFxFade));
            }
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
                if (_WakeFlow.w > .5) return Wake(i.uv,i.color.a);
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
