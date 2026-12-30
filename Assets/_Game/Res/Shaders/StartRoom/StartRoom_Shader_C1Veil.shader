Shader "S/StartRoom/C1 Vortex"
{
    Properties
    {
        _Porcelain ("Porcelain", Color) = (.998,.976,.946,1)
        _Current ("Lilac current", Color) = (.636,.595,.778,1)
        [HideInInspector] _BattleExit ("Frameless exit", Float) = 0
        [HideInInspector] _MapPalette ("Destination map palette", Float) = 0
        [HideInInspector] _MainTex ("UI", 2D) = "white" {}
        [HideInInspector] _Transit ("Portal overlay", Float) = 0
        [HideInInspector] _Origin ("Portal origin and radii", Vector) = (.5,.5,.2,.35)
        [HideInInspector] _Expand ("Expansion", Float) = 0
        [HideInInspector] _Reveal ("Outward dissolve", Float) = 0
        [HideInInspector] _Clock ("Unscaled time", Float) = 0
        [HideInInspector] _PortalNight ("Departure light", Float) = 0
        [HideInInspector] _DepthWrite ("Depth write", Float) = 1
        [HideInInspector] _DepthTest ("Depth test", Float) = 4
        [HideInInspector] _Src ("Source blend", Float) = 1
        [HideInInspector] _Dst ("Destination blend", Float) = 0
        _Speed ("Flow speed", Range(0,2)) = 1
        _TimeOffset ("Time offset", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry+15" "RenderType"="TransparentCutout" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite [_DepthWrite]
            ZTest [_DepthTest]
            Blend [_Src] [_Dst]
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "StartRoom_Shader_C1Hover.cginc"

            half4 _Porcelain, _Current;
            float _ArenaNightBlend, _TimeOffset, _Speed, _BattleExit, _MapPalette;

            float _Transit, _Clock, _Expand, _Reveal, _PortalNight;
            float4 _Origin;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 p : TEXCOORD0;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                if (_Transit > .5)
                {
                    o.pos = UnityObjectToClipPos(v.vertex);
                    o.p = ComputeScreenPos(o.pos).xy / o.pos.w;
                    return o;
                }
                // Unit quad in the C1 prefab, measured in frame-local metres.
                o.p = v.vertex.xy * float2(1.4,3.3) + float2(0,1.6);
                if (_BattleExit < .5) v.vertex.y += C1Hover(_Time.y + _TimeOffset) / 3.3;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            // Filter thin highlights and let them vanish as they become subpixel.
            float band(float field, float width)
            {
                float aa = max(fwidth(field)*.56,.001);
                return smoothstep(-aa,aa,field + width)*saturate(width/aa);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = (_Time.y + _TimeOffset) * _Speed;
                float2 p = i.p;
                float alpha = 1, foam = 0;
                if (_Transit > .5)
                {
                    t = _Clock * _Speed;
                    float2 aspect = float2(_ScreenParams.x / _ScreenParams.y, 1);
                    // Radiate from the interacted gate, even in an off-centre shoulder view.
                    float radius = length(max(_Origin.xy, 1-_Origin.xy)*aspect);
                    float spread = smoothstep(0,1,_Expand) * max(0,radius*1.18-min(_Origin.z,_Origin.w));
                    float2 size = _Origin.zw + spread;
                    float2 delta = (p - _Origin.xy)*aspect;
                    float2 n = delta / size;
                    float theta = atan2(n.y,n.x+1e-6);
                    float edge = .04*sin(4*theta-1.5*t) + .024*cos(7*theta+t) + .012*sin(11*theta-t);
                    alpha = smoothstep(0,.13,_Expand) * (1-smoothstep(.966,1.02,length(n)-edge));
                    // Sweep away the middle first. A curling lip and wisps break up the retreating edge.
                    float r0 = length(delta)/radius;
                    float spin = theta + 1.9*r0 - .75*t;
                    float noise = .055*sin(5*spin+t) + .027*sin(9*spin-1.3*t) + .009*cos(21*spin+2*t);
                    float front = r0 - lerp(-.18,1.23,smoothstep(0,1,_Reveal)) + noise*saturate(r0*4);
                    float ribbon = (1-smoothstep(.003,.022,abs(front+.088))) * smoothstep(-.5,.8,sin(7*spin));
                    alpha *= max(smoothstep(-.026,.025,front),ribbon);
                    foam = 1-smoothstep(.0,.115,abs(front));
                    clip(alpha-.001);
                    p = n*float2(.54,1.395) + float2(0,1.55);
                }
                float x = abs(p.x);
                float side = .472 + .106*smoothstep(.18,1.07,p.y) - x;
                float roof = (3.108 - p.y - 1.165*x)*.65;
                float2 disc = (p-float2(0,1.55))/float2(.48,1.31);
                float a = atan2(disc.y,disc.x+1e-6);
                float flow = 1.48*t + .64*sin(.91*t) + .31*sin(1.69*t+.8);
                float drift = a + .23*sin(2*a-.42*flow);
                float wave = .022*sin(3*drift+.83*t) + .013*sin(7*drift-.84*flow+.7*sin(a+.43*t));
                float bottom = p.y - .012 - .006*sin(16*p.x+flow) - .004*cos(22*p.x-1.2*t);
                float gap = max(.049 + wave - min(side,roof), -bottom);
                // Leave a margin for travelling crests and detached streaks on the battle quad.
                if (_BattleExit > .5 || _Transit > .5)
                {
                    float2 oval = (p - float2(0,1.55)) / float2(.54,1.395);
                    float ripple = .044*sin(4*drift-.93*flow) + .025*cos(7*a+1.34*t)
                                 + .015*sin(11*a-.78*flow);
                    gap = .54*(length(oval) - 1.0 - ripple);
                }
                float lift = smoothstep(.25,.97,sin(3*a-.85*t+1.3*sin(2*a+.39*t)));
                float wisp = .010*lift - abs(gap-.036*lift);
                if (_Transit < .5) clip(min(bottom,max(-gap,wisp)));
                else gap = min(gap,-.012);

                // Compress the centre less than the tails in the tall arch.
                float2 q = disc + float2(.079*sin(.83*t),.056*cos(1.17*t));
                q += .044*float2(sin(4*disc.y+.73*flow),cos(3*disc.x-t));
                if (_BattleExit > .5 || _Transit > .5)
                    q = lerp(disc,q,smoothstep(.04,.48,length(disc)));
                q.y *= 1.0 + .5*(1-smoothstep(0,.92,dot(q,q)));
                float r = length(q);
                float angle = atan2(q.y,q.x+1e-6);
                float turn = log2(1 + 3.6*r);
                float eddy = sin(3*angle - 5*r - .65*t);
                float phase = 2*angle + (7.55 + .38*sin(.67*t))*turn + flow;
                phase += .29*eddy + .23*sin(angle+.91*t);
                float fade = smoothstep(.042,.18,r)*smoothstep(.008,.115,-gap);
                float fan = .5+.5*sin(angle+6*r+.74*t);
                float tail = smoothstep(.08,.46,r)*(1-smoothstep(.73,1.25,r));

                // Broad folded currents, fine tracing lines and a second, slower curl.
                float waveFront = cos(phase);
                float broad = band(waveFront-1,.16 + (.49+.36*fan)*tail);
                float fillet = band(cos(phase-1.52-.43*fan)-1,.034+.06*fan);
                float glint = band(cos(phase+.72+.76*tail)-1,.061+.15*fan);
                float thread = 3*angle + 9.43*turn + .71*flow + .56*eddy;
                float strand = band(cos(thread)-1,.035+.16*(1-fan));
                float curl = smoothstep(-.97,.94,cos(phase-.88));

                float night = saturate(_Transit > .5 ? _PortalNight : _ArenaNightBlend);
                half3 ivory = _Porcelain.rgb * lerp(half3(1,1,1),half3(.96,.944,.99),night);
                half3 lilac = _Current.rgb * lerp(half3(1,1,1),half3(.71,.74,.92),night);
                half3 rose = lerp(half3(.955,.81,.797),half3(.82,.69,.77),night);
                if (_MapPalette > .5)
                {
                    rose = lerp(lilac,ivory,.54);
                    ivory = lerp(ivory,half3(1,1,1),.20);
                }
                half3 shine = half3(1,.997,.974);
                half3 tint = lerp(lilac,rose,.44+.37*sin(2.7*p.y + 2.2*p.x + .56*t));
                half3 col = lerp(ivory,tint,fade*(.12+.38*curl));
                col = lerp(col,tint,fade*broad*(.55+.38*fan));
                col = lerp(col,lilac,.55*fade*fillet*tail);
                col = lerp(col,shine,fade*(.33+.65*tail)*max(glint,strand));
                col = lerp(col,shine,1-smoothstep(.025,.19,r));

                float rim = 1-smoothstep(.0,.16,-gap);
                col = lerp(col,lilac,rim*(.68+.17*sin(5*drift-flow)));
                half3 crest = shine;
                if (_MapPalette > .5)
                    crest = lerp(lilac,shine,.5+.45*sin(5*drift-flow));
                col = lerp(col,crest,smoothstep(-.029,-.009,gap));
                col = lerp(col,shine,.85*foam);
                return half4(col,alpha);
            }
            ENDCG
        }
    }
}
