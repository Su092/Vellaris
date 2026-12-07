Shader "S/StartRoom/Portal"
{
    Properties
    {
        _Ellipse ("Local center and inverse radii", Vector) = (0,0,1,1)
        _Porcelain ("Porcelain", Color) = (.985,.973,.95,1)
        _Current ("Current", Color) = (.78,.84,.83,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _Ellipse;
            half4 _Porcelain, _Current;
            float _ArenaNightBlend;
            struct Varyings { float4 vertex : SV_POSITION; float2 disc : TEXCOORD0; };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                float2 p = (v.vertex.xy - _Ellipse.xy) * _Ellipse.zw;
                // Extend the mesh to cover drifting crests and detached wisps.
                float2 margin = .14 * smoothstep(.75, 1, length(p)) * p;
                v.vertex.xy += margin / _Ellipse.zw;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.disc = p + margin;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float radial = length(i.disc);
                if (radial > .78)
                {
                    float a = atan2(i.disc.y, i.disc.x);
                    float drift = a + .25*sin(2*a - .62*t);
                    float swell = sin(3*drift + .83*t);
                    float ripple = sin(7*drift - 1.12*t + .7*sin(a + .43*t));
                    float contour = .966 + .053*swell + .030*ripple + .012*sin(11*a + .71*t);
                    float gap = radial - contour;

                    // Short arcs lift off a few crests and taper back into the rim.
                    float lift = smoothstep(.25, .97, sin(3*a - .85*t + 1.3*sin(2*a + .39*t)));
                    float wisp = .013*lift - abs(gap - .048*lift);
                    clip(max(-gap, wisp));
                }
                float2 p = i.disc + .024 * float2(sin(3*i.disc.y + t), cos(3*i.disc.x - t));
                float r = length(p);
                float angle = atan2(p.y, p.x + 1e-6);
                float phase = 2*angle + 7*sqrt(max(r,.001)) + 1.4*t;
                float width = smoothstep(.04,.3,r) * (1 - smoothstep(.74,.98,r));
                float ribbon = cos(phase + .22*sin(2*angle - t)) - (1.02 - .38*width);
                float edge = max(fwidth(ribbon)*.6,.001);
                float mask = smoothstep(-edge,edge,ribbon) * smoothstep(.04,.10,r);
                half3 porcelain = lerp(_Porcelain.rgb, _Current.rgb, mask);
                return half4(porcelain * lerp(half3(1,1,1), half3(.77,.72,.83), _ArenaNightBlend), 1);
            }
            ENDCG
        }
    }
}
