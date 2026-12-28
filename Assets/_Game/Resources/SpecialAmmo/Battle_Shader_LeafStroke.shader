Shader "Battle/Twin Leaf Stroke"
{
    Properties { _LeafState ("Jade, mode, fade, progress", Vector) = (0,0,1,0) }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _LeafState;
            float _GameFxFade;
            struct V { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            F vert(V v)
            {
                F o;
                o.uv = v.uv;
                o.pos = UnityObjectToClipPos(v.vertex);
                if (_LeafState.y > .5)
                {
                    float3 center = UnityObjectToViewPos(float3(0,0,0));
                    center.xy += v.vertex.xz * length(unity_ObjectToWorld._m00_m10_m20);
                    o.pos = mul(UNITY_MATRIX_P, float4(center,1));
                }
                return o;
            }
            float cover(float d)
            {
                float aa = max(fwidth(d)*.55,.001);
                return 1 - smoothstep(-aa,aa,d);
            }
            fixed4 frag(F i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float3 milk = float3(1,.949,.79);
                float3 jade = float3(.63,.81,.54);
                float3 base = lerp(milk,jade,_LeafState.x);
                float3 color = base;
                float alpha;
                if (_LeafState.y < .5)
                {
                    // A translucent wash around a narrow coloured core, without a dark rim.
                    float x = saturate(i.uv.x);
                    // UV runs from the oldest sample to the leaf stem.
                    float cycle = 6.283185*(1.4*(1-x)-_LeafState.w*3.6+.42*_LeafState.x);
                    float run = .5+.5*cos(cycle);
                    float edge = abs(p.y-.28*(1-x)*sin(cycle))/(.57+.42*run);
                    float aa = min(.48, .42*fwidth(p.y));
                    float wash = 1 - smoothstep(.04, 1.0 + aa, edge);
                    float core = 1 - smoothstep(.06, .57 + aa, edge);
                    float feather = (.57*wash + .38*core) * (1-smoothstep(.85,1.,edge));
                    float flow = smoothstep(.02,.95,x);
                    color = lerp(base, lerp(float3(1,.99,.91), float3(.75,.93,.66), _LeafState.x), (.30+.64*run)*core);
                    alpha = feather * (.28*x + .72*sqrt(flow)) * _LeafState.z * (.76+.24*run);
                }
                else
                {
                    float t = _LeafState.w;
                    float open = 1-(1-t)*(1-t);
                    float pair = step(1.5,_LeafState.y);
                    float r = .15 + open*.61;
                    float dots = 0;
                    [unroll] for (int k=0;k<5;k++)
                    {
                        float angle = k*1.256637 + _LeafState.x*.6 + .34;
                        float2 axis = float2(cos(angle),sin(angle));
                        float2 q = p + float2(0,t*t*.17);
                        q = float2(dot(q,axis)-r*(.81+.13*cos(3.7*k)),dot(q,float2(-axis.y,axis.x)));
                        q /= float2(.195,.085)*(1-.76*t)*(1-.25*pair);
                        float d = length(float2(q.x,q.y*(1-.38*q.x)))-1;
                        dots = max(dots,cover(d));
                    }
                    alpha = max(dots,cover(length(p)-.20*(1-open)));
                    if (pair > .5)
                    {
                        // Two curved tapered strokes frame a single four-point glint.
                        float2 a = p * (p.y<0 ? -1 : 1);
                        float x = (a.x + .12 - .21*open)/(.42+.22*open);
                        float y = a.y - (.09+.35*open) + .17*x*x - .09*x;
                        float stroke = cover(abs(y)-.069*(1-x*x)*(1-.6*t))*cover(abs(x)-.99);
                        color = lerp(color,p.y<0 ? float3(.51,.78,.50) : milk,stroke);
                        float2 s = sqrt(abs(p*float2(1.1,.82)));
                        float star = cover(s.x+s.y-sqrt(.24+.34*sin(3.14159*sqrt(t))-.19*t));
                        color = lerp(color,float3(1,1,.96),star);
                        alpha = max(max(stroke,star),dots);
                    }
                    alpha *= 1-smoothstep(.56,1,t);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return fixed4(color, alpha * (1-_GameFxFade));
            }
            ENDCG
        }
    }
}
