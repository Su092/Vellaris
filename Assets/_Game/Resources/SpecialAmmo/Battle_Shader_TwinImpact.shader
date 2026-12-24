Shader "Battle/Twin Impact"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+5" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _GameFxFade, _ArenaNightBlend;
            float4 _TwinHit; // phase, glaze A, glaze B, event
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }

            float3 glaze(float ivory) { return lerp(float3(.357,.220,.329),float3(1,.941,.851),ivory); }
            float3 spot(float ivory) { return lerp(float3(.58,.94,.84),float3(.99,.47,.43),ivory); }

            // Match the four concave points of the painted fish marking.
            float star(float2 p, float size)
            {
                float2 q = abs(p);
                float d = q.x + q.y + 4.2*q.x*q.y/max(.001,size) - size;
                float edge = max(.003,.62*fwidth(d));
                return 1-smoothstep(-edge,edge,d);
            }

            // A continuous swept brushstroke with a coloured inner lip and a fine tail.
            float4 wake(float2 p, float radius, float thick, float ivory)
            {
                float r = length(p);
                float2 dir = p/max(.001,r);
                float taper = smoothstep(-.18,.96,dir.y + .27*dir.x);
                float width = thick * taper;
                float d = r - radius + .105*dir.x;
                float aa = max(.003,.65*fwidth(d));
                float mask = (1-smoothstep(width-aa,width+aa,abs(d))) * saturate(width/aa);
                float trim = (1-smoothstep(-.52*width, .10*width+.001,d)) * smoothstep(-.5,.7,dir.x);
                return float4(lerp(glaze(ivory),spot(ivory),trim),mask);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = saturate(_TwinHit.x);
                float a = _TwinHit.y, b = _TwinHit.z;
                float direct = 1-step(1.5,_TwinHit.w);
                float burst = step(2.5,_TwinHit.w);
                float2 p = 2*i.uv - 1;
                float opening = 1-(1-t)*(1-t);
                float push = smoothstep(0,.16,t);
                float fade = 1-smoothstep(.46,1,t);
                float flash = (.46+.54*push)*(1-smoothstep(.20,.68,t));
                float s,c;
                sincos(.35 + (1.45+.92*burst)*opening + (1-a)*.62,s,c);
                float2 q = p * float2(1,1.09+.26*burst);
                q = float2(c*q.x-s*q.y,s*q.x+c*q.y);
                float radius = lerp(.235,.82,opening);
                float thick = (.056+.044*push+.024*burst)*(1-.83*t);
                float4 one = wake(q,radius,thick,a);
                float4 two = wake(-q,radius-.05*direct,thick*(1-.50*direct),b);
                float4 layer = one.a > two.a ? one : two;
                float alpha = layer.a * fade;
                float3 color = layer.rgb * alpha;

                float size = (.36+.105*direct+.065*burst)*flash;
                float2 centre = p*float2(1.06,.90);
                float mark = star(centre,size)*flash;
                float inner = star(centre,size*.54);
                float3 fill = lerp(glaze(a),spot(a),inner);
                color = lerp(color,fill,mark);
                alpha += mark*(1-alpha);

                // Tiny matching flecks split away as the central star recedes.
                float2 split = float2(.26+.48*opening,.10+.17*opening);
                float fleck = (.045+.045*burst)*fade;
                float l = star(q-split,fleck)*fade*push;
                float r = star(q+split,fleck*.78)*fade*push;
                color = lerp(lerp(color,spot(a),l),spot(b),r);
                alpha += (l+r)*(1-alpha);
                float3 pigment = color/max(alpha,.0001) * (1-.12*_ArenaNightBlend);
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = GammaToLinearSpace(pigment);
                #endif
                return half4(pigment,1) * (alpha*(1-_GameFxFade));
            }
            ENDCG
        }
    }
}
