Shader "S/StartRoom/Tavern Skybox"
{
    Properties
    {
        _Timber ("Painted beams", Color) = (.205,.26,.34,1)
        _Panel ("Blue green panels", Color) = (.37,.49,.52,1)
        _Stone ("Arch stone", Color) = (.69,.73,.79,1)
        _Brass ("Brass trim", Color) = (.84,.69,.46,1)
        _Glow ("Lantern glass", Color) = (1,.89,.66,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float3 _Timber, _Panel, _Stone, _Brass, _Glow;
            float _ArenaNightBlend;

            struct Varyings { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; };
            Varyings vert(float4 v : POSITION)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v);
                o.ray = v.xyz;
                return o;
            }

            // Signed distances are measured in metres on the projected wall or ceiling.
            float fillShape(float d)
            {
                float aa = max(.001, .55 * fwidth(d));
                return 1 - smoothstep(-aa, aa, d);
            }
            float stripe(float d, float width) { return fillShape(abs(d) - width); }

            float3 wall(float u, float y, float night)
            {
                float x = abs(frac(u / 4.2) - .5) * 4.2;
                float h = y - 3.62;
                float arch = length(float2(x, max(0,h)));
                float3 wood = _Timber * lerp(.96, .65, smoothstep(3.8,6.4,y));
                float3 c = lerp(wood, _Panel, fillShape(arch - 1.87));
                float3 rim = _Stone * lerp(.64,.93,step(1.66,arch));
                c = lerp(c, rim, stripe(arch - 1.68,.17));
                c = lerp(c, _Brass, stripe(arch - 1.47,.024));

                // Frosted transoms, fan-shaped leading and a lozenge on each window.
                float glass = fillShape(max(arch - 1.34,1.34-y));
                float3 pane = lerp(_Panel * .82, _Stone * 1.10, smoothstep(1.3,4.55,y));
                pane = lerp(pane, _Panel * .46, night);
                float leading = max(stripe(h,.045), stripe(x,.031));
                leading = max(leading, h > 0 ? stripe(x-h,.045) : stripe(x-.68,.026));
                float diamond = x + abs(y-2.51);
                pane = lerp(pane, _Timber, leading);
                pane = lerp(pane, _Panel * lerp(.85,.44,night), fillShape(diamond-.51));
                pane = lerp(pane, _Brass * (1-.28*night), stripe(diamond-.47,.048));
                pane = lerp(pane, _Glow, fillShape(diamond-.14));

                // Wainscoting, square posts, and the continuous cornice.
                c = lerp(c, _Timber, fillShape(y-1.29));
                c = lerp(c, _Panel * .73, fillShape(max(abs(y-.64)-.42, abs(x-.88)-.72)));
                c = lerp(c, _Timber * .72, fillShape(1.86-x));
                c = lerp(c, _Panel * .80, fillShape(1.97-x));
                c = lerp(c, _Timber, max(stripe(y-1.25,.11),stripe(y-5.96,.34)));
                c = lerp(c, _Brass, max(stripe(y-1.32,.027),stripe(y-5.73,.032)));
                c = lerp(c, _Brass * .86, stripe(x+abs(y-5.98)-.18,.045));
                c = lerp(c, wood*.74, fillShape(6.21-y));
                c *= 1 - .48 * night;
                c = lerp(c, pane, glass);

                // Brass wall lights between adjacent arches.
                float2 p = float2(2.1-x, y-3.14);
                float lamp = max(p.x*.94 + abs(p.y)*.39-.232, abs(p.y)-.326);
                c += _Glow * (.11 + .15*night) * saturate(1-length(p*.98));
                c = lerp(c, _Brass*.78, fillShape(lamp-.055));
                c = lerp(c, _Glow, fillShape(lamp));
                return c;
            }

            float3 ceiling(float2 p, float night)
            {
                float2 beam = abs(frac(p / 4.2 + float2(0,.5)) - .5) * 4.2;
                float edge = min(beam.x,beam.y);
                float3 c = _Panel * lerp(.54,.80,smoothstep(.08,1.2,edge));
                c *= .96 + .04 * step(.5,frac(p.x/.7));
                c = lerp(c,_Timber*.70,fillShape(edge-.22));
                c = lerp(c,_Brass*.68,stripe(edge-.175,.024));
                c = lerp(c,_Timber,fillShape(edge-.125));

                // Octagonal central lantern and stepped ceiling rose.
                float2 a = abs(p);
                float r = max(max(a.x,a.y), (a.x+a.y)*.707107);
                c = lerp(c,_Timber,fillShape(r-2.5));
                c = lerp(c,_Brass,stripe(r-2.32,.043));
                c = lerp(c,_Panel,fillShape(r-1.95));
                c = lerp(c,_Brass,stripe(r-1.59,.058));
                c *= 1-.5*night;
                c += _Glow * .18 * saturate(1-r*.38);
                float ribs = min(min(a.x,a.y),abs(a.x-a.y)*.707107);
                c = lerp(c, lerp(_Glow,_Brass*.73,stripe(ribs,.035)),fillShape(r-1.42));
                c = lerp(c, _Brass, fillShape(r-.50));
                return lerp(c, _Glow, fillShape(r-.38));
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Box projection keeps the architecture fixed when walking or climbing upstairs.
                const float3 halfSize = float3(10.5,3.2,12.6);
                float3 eye = clamp(_WorldSpaceCameraPos - float3(0,3.2,0), -halfSize+.01, halfSize-.01);
                float3 d = normalize(i.ray);
                float3 t = (halfSize - sign(d)*eye) / max(abs(d), .00001);
                float3 hit = eye + d * min(t.x,min(t.y,t.z));
                float night = saturate(_ArenaNightBlend);
                float3 c;
                if (t.y < min(t.x,t.z))
                    c = d.y > 0 ? ceiling(hit.xz,night) : _Timber * (.92-.44*night);
                else
                {
                    float u = t.x < t.z ? hit.z+halfSize.z : hit.x+halfSize.x;
                    c = wall(u,hit.y+halfSize.y,night);
                }
                return half4(c,1);
            }
            ENDCG
        }
    }
}
