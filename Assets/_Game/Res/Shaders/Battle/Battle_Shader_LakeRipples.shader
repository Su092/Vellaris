Shader "Battle/Lake Ripples"
{
    Properties { [HideInInspector] _WaterAge("Seconds", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Offset -1, -1
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "../Arena/Arena_Shader_Palette.cginc"
            float _WaterAge, _GameFxFade, _ArenaNightBlend;

            struct Input { float4 vertex : POSITION; float3 delta : TEXCOORD0; float4 stamp : TEXCOORD1; float4 shape : TEXCOORD2; };
            struct Output { float4 pos : SV_POSITION; float3 delta : TEXCOORD0; float4 stamp : TEXCOORD1; float4 shape : TEXCOORD2; };
            Output vert(Input v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.delta = v.delta;
                o.stamp = v.stamp;
                o.shape = v.shape;
                o.stamp.x = _WaterAge - v.stamp.x;
                if (o.stamp.x < 0 || o.stamp.x >= v.stamp.y) o.pos = float4(2,2,2,1);
                return o;
            }

            float crest(float r, float radius, float width, float aa)
            {
                return 1 - smoothstep(width-aa, width+aa, abs(r-radius));
            }

            // Normalised distance from a round, pear, lobed or twin-pool contour.
            float contour(float2 p, float4 shape, float style)
            {
                float2 q = float2(dot(p,shape.zw), dot(p,float2(-shape.w,shape.z))) / shape.x;
                q.y /= shape.y;
                float d = length(q);
                float2 unit = q / max(.0001,d);
                if (style < .5) return d;
                if (style < 1.5) return length(float2(q.x,q.y*(1.15+.48*clamp(q.x,-1,1))));
                if (style < 2.5)
                {
                    float lobes = unit.x*(4*unit.x*unit.x-3);
                    return d / (.85+.12*lobes+.045*unit.y);
                }
                float left = length(q+float2(.26,.03))/.71;
                float right = length(q-float2(.49,.08))/.49;
                float k = saturate(.5+.5*(left-right)/.34);
                return lerp(left,right,k)-.34*k*(1-k);
            }

            // Add angles as unit vectors, with no angle seam or per-pixel trig.
            float2 turn(float2 a, float2 b)
            {
                return float2(a.x*b.x-a.y*b.y, a.x*b.y+a.y*b.x);
            }

            float mainContour(float2 p, float4 shape, float style)
            {
                float radius = length(p);
                float2 phase = shape.zw;
                float2 u = turn(p / max(radius,.0001),phase);
                float2 u2 = turn(u,u);
                float2 u3 = turn(u2,u);
                float2 u5 = turn(u3,u2);
                float2 u8 = turn(u5,u3);
                float2 u13 = turn(u8,u5);
                // Mix broad asymmetry, smaller bays and a few split tips.
                // Phase and orientation stay fixed while the mark dries.
                float broad = style < .5 ? u2.x + .35*u.y :
                              style < 1.5 ? u.y - .56*u3.y :
                              style < 2.5 ? u3.x + .44*u.x :
                              u2.y - .58*turn(u2,u2).x;
                float bays = .68*turn(u5,phase).y + .44*turn(u8,phase.yx).x;
                float tips = .29*u13.y + .16*turn(u13,u5).x;
                float field = .54*broad + bays + tips;
                float profile = field * rsqrt(.22 + field*field);
                float edge = shape.x + profile * shape.y;
                return radius / edge;
            }

            fixed4 frag(Output i) : SV_Target
            {
                float t = i.stamp.x;
                float life = i.stamp.y;
                float seed = 3*i.shape.z + 4*i.shape.w;
                float2 p = i.delta.xz;
                float r = length(i.delta);
                float d = i.stamp.w > .5 ? mainContour(p,i.shape,i.stamp.z) : contour(p,i.shape,i.stamp.z);
                float edgeAA = max(.002,.64*fwidth(d));
                float aa = max(.001, .67*fwidth(r));
                float2 dir = p / max(length(p), .001);
                float glint = saturate(.5 + .5*sin(dir.x*7 + dir.y*4 + seed + t*1.8));
                // Retract the contour at the end of each stamp's life.
                float remaining = 1 - smoothstep(.76,1,t/life);
                float wave, foam, filled, shine;
                if (i.stamp.w > .5)
                {
                    float wet = smoothstep(0,.22,t) * remaining;
                    filled = step(d,wet) * step(abs(i.delta.y),.53);
                    // The blast crest stays at 100% even when it crosses solid glaze.
                    float lead = 1 - pow(1 - saturate(t/.36),2);
                    wave = crest(r,lead,.012,aa)*(1-smoothstep(.29,.52,t))*(.55+.45*glint);
                    foam = crest(r,lead-.034,.025,aa)*(1-smoothstep(.15,.55,t));
                    float rim = crest(d,wet,.034,edgeAA)*(.34+glint);
                    shine = filled * (rim*.78 + .18*glint);
                }
                else
                {
                    float spread = smoothstep(0,.115,t);
                    float edge = (.36+.64*spread)*remaining;
                    filled = step(d,edge);
                    shine = filled * crest(d,edge*.78,.087,edgeAA)*smoothstep(.35,.95,glint)*spread;
                    wave = 0;
                    foam = crest(r,.29+.61*saturate(t/.22),.055,aa)*(1-smoothstep(.06,.25,t));
                }
                float alpha = max(filled, saturate(wave*.92 + foam*.36));
                clip(alpha - .001);
                // Match the original Qingci white glaze on the illuminated water droplets.
                float3 light = lerp(float3(1,.98,.97), float3(.89,.86,.99), _ArenaNightBlend);
                light += float3(-.02,.02,-.09) * _ArenaGreenBlend;
                float porcelain = lerp(.99,.50,.17) * lerp(1,.90,_ArenaNightBlend);
                float glimmer = saturate(wave*1.7+foam*.32+shine);
                half4 col = OutputColour(light * lerp(porcelain,1,glimmer));
                // Match the projectile's screen-door transition during scene fades.
                if (_GameFxFade > 0)
                    clip(frac(52.982 * frac(dot(i.pos.xy, float2(.06711056, .00583715)))) - _GameFxFade);
                col.a = alpha;
                return col;
            }
            ENDCG
        }
    }
}
