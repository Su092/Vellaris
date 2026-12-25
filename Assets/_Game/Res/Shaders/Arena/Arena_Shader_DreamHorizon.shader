Shader "S/Outdoor/Dream Horizon"
{
    Properties
    {
        [KeywordEnum(Moon,Ocean,Sprout)] _Skyline ("Skyline", Float) = 0
        _Night ("Night blend", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _SKYLINE_MOON _SKYLINE_OCEAN _SKYLINE_SPROUT
            #include "Arena_Shader_Palette.cginc"
            float3 _ToneZenith, _ToneHorizon, _ToneCloud, _ToneFarHills, _ToneCliffLight, _ToneCliffShade;
            struct Varyings { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; };
            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(vertex);
                o.ray = vertex.xyz;
                return o;
            }

            // Material previews and reflection probes may render without the scene's camera callback.
            float3 tone(float3 day, float3 fallback, float3 night, float3 green)
            {
                return lerp(lerp(lerp(fallback,day,_ArenaDaylight),night,saturate(_Night)),green,_ArenaGreenBlend);
            }

            float mask(float inside, float aa) { return smoothstep(-aa,aa,inside); }
            float oval(float2 p, float2 radii)
            {
                return (1.0 - length(p / radii)) * min(radii.x,radii.y);
            }

            // A curved leaf, tapered where it meets the stem.
            float leaf(float2 p, float2 axis, float width, float arch)
            {
                float len = length(axis);
                float2 u = axis / len;
                float t = dot(p,u) / len;
                float bend = saturate(4*t*(1-t));
                float h = dot(p,float2(-u.y,u.x)) - arch*bend;
                return min(min(t,1-t)*len, width*sqrt(bend)*(.55+.68*t)-abs(h));
            }

            // Repeating cells have an integer period around the full panorama.
            float2 hillCell(float turns, float count, float offset)
            {
                float coord = frac(turns+offset)*count;
                float seed = frac(sin(floor(coord)*31.417+4.72)*1374.19);
                return float2((frac(coord)-.5+(seed-.5)*.12)*(2*UNITY_PI/count),seed);
            }

            #if defined(_SKYLINE_MOON)
            float3 moonRidge(float3 sky, float turns, float y, float aa, float3 hill, float3 accent, float3 rim)
            {
                float2 cell = hillCell(turns,7,.091);
                float peak = .132 + .077*cell.y;
                float slope = smoothstep(0,.397,abs(cell.x));
                float crest = lerp(peak,.012,slope);
                float radius = .025+.018*cell.y;
                float2 p = float2(cell.x,y-peak+.014);
                float cut = length(p)-radius;
                float3 shade = lerp(hill,accent,.62*mask(radius-length(p+float2(.010,-.003)),aa));
                shade = lerp(shade,rim,.37*mask(radius-length(p-float2(.006,.001)),aa));
                return lerp(sky,shade,mask(min(crest-y,cut),aa));
            }
            #endif

            #if defined(_SKYLINE_SPROUT)
            float3 sproutHills(float3 sky, float turns, float y, float aa, float3 light, float3 shade)
            {
                float2 cell = hillCell(turns,8,.059);
                float h = .083 + .061*cell.y;
                float w = .158 + .073*cell.y;
                float x = cell.x;
                float hill = oval(float2(x,max(0,y+.018)),float2(w,h+.018));
                float lit = oval(float2(x+w*.24,max(0,y+.004)),float2(w*.94,h+.019));
                float3 rock = lerp(shade,light,mask(lit,aa));
                float scale = .65+.29*cell.y;
                float2 p = float2(x,y-h+.005)/scale;
                float stem = min(.003-abs(p.x-.17*p.y),min(p.y,.025-p.y));
                p -= float2(.004,.022);
                float left = leaf(p,float2(-.040,.015),.009,-.005);
                float right = leaf(p,float2(.044,.021),.010,.006);
                float plant = max(stem,max(left,right))*scale;
                float3 foliage = lerp(shade,light,.55*mask(p.y-abs(p.x)*.45,aa));
                sky = lerp(sky,foliage,mask(plant,aa));
                return lerp(sky,rock,mask(hill,aa));
            }
            #endif
            #if defined(_SKYLINE_OCEAN)
            float canopy(float2 p, float s)
            {
                p /= s;
                float trunk = min(.003-abs(p.x),min(p.y,.039-p.y));
                float cap = min(oval(p-float2(0,.039),float2(.026,.021)),p.y-.033);
                return max(trunk,cap)*s;
            }

            float3 whale(float3 sky, float3 ray, float aa, float3 light, float3 shade, float3 meadow)
            {
                // Project in a fixed tangent plane to keep the silhouette coherent across cube faces.
                const float3 forward = float3(-.058,.276,.9594);
                const float3 right = float3(.9982,0,.0603);
                float depth = dot(ray,forward);
                if (depth < .88) return sky;
                float2 p = float2(dot(ray,right),dot(ray,cross(forward,right))) / (.69*depth);
                p.x += .5;
                p.y *= 1.126;
                if (abs(p.y)>.30 || abs(p.x-.5)>.55) return sky;
                aa /= .69*depth;

                // A small island on the back, with three umbrella trees.
                float trees = max(canopy(p-float2(.297,.116),1),
                              max(canopy(p-float2(.376,.112),.70),canopy(p-float2(.409,.108),.53)));
                sky = lerp(sky,lerp(shade,light,.53),mask(trees,aa));
                float island = oval(float2(p.x-.345,p.y-.069+.12*(p.x-.345)),float2(.259,.061));
                sky = lerp(sky,meadow,mask(island,aa));

                // Shelves of blue stone beneath the floating island.
                float shelf = max(oval(p-float2(.315,-.106),float2(.116,.043)),
                              max(oval(p-float2(.539,-.088),float2(.084,.035)),
                                  oval(p-float2(.428,-.142),float2(.047,.035))));
                float3 stone = lerp(shade,light,mask(shelf-.011,aa)*.51+.18);
                sky = lerp(sky,stone,mask(shelf,aa));

                float t = saturate(p.x/.936);
                float spine = .018-.056*t-.016*t*t+.157*pow(t,9);
                float radius = sqrt(saturate(4*t*(1-t)))*(.182-.155*t);
                float body = min(min(p.x,.936-p.x),radius-abs(p.y-spine));
                float2 root = p-float2(.906,.051);
                float tail = max(leaf(root,float2(.123,.103),.035,.017),
                                 leaf(root,float2(-.071,.090),.031,.011));
                float stripe = spine+.005-.029*t+.012*cos(t*5.8);
                float3 skin = lerp(shade,light,mask(p.y-stripe,aa));
                skin = lerp(skin,lerp(shade,light,.88),mask(tail-.006,aa));
                sky = lerp(sky,skin,mask(max(body,tail),aa));

                float2 finPoint = p-float2(.432,-.102);
                float2 finAxes = float2(dot(finPoint,float2(.886,-.464)),dot(finPoint,float2(.464,.886)));
                finAxes.y += .009*cos(finAxes.x*21);
                float fin = oval(finAxes,float2(.122,.053));
                float3 flipper = lerp(shade,light,mask(fin-.003+.068*finPoint.y,aa)*.92);
                sky = lerp(sky,flipper,mask(fin,aa));
                float beads = min(length(p-float2(.267,-.188))-.013,length(p-float2(.214,-.153))-.008);
                beads = min(beads,min(length(p-float2(.395,-.223))-.010,length(p-float2(.681,-.112))-.010));
                return lerp(sky,lerp(shade,light,.5),mask(-beads,aa));
            }
            #endif

            half4 frag(Varyings i) : SV_Target
            {
                float3 ray = normalize(i.ray);
                float a = atan2(ray.x,ray.z);
                float turns = a/(2*UNITY_PI);
                float y = ray.y;
                // Ray derivatives are continuous even across the atan2 wrap.
                float aa = max(.00035,.74*max(length(ddx(ray)),length(ddy(ray))));

                // sRGB, like the terrain. The regular game and scene cameras supply the authored palette.
                #if defined(_SKYLINE_MOON)
                    const float3 top = float3(.616,.663,.871), ridge = float3(.678,.616,.851);
                    const float3 baseTone = float3(.725,.718,.875), model = float3(.439,.349,.847);
                #elif defined(_SKYLINE_OCEAN)
                    const float3 top = float3(.647,.800,.918), ridge = float3(.643,.741,.878);
                    const float3 baseTone = float3(.753,.808,.914), model = float3(.333,.616,.867);
                #else
                    const float3 top = float3(.675,.894,.875), ridge = float3(.647,.863,.824);
                    const float3 baseTone = float3(.796,.906,.906), model = float3(.208,.663,.706);
                #endif
                float3 horizon = tone(_ToneHorizon,baseTone,lerp(float3(.415,.145,.46),_MoonHorizon,_ArenaDaylight),float3(.796,.847,.608));
                float3 zenith = tone(_ToneZenith,top,lerp(float3(.22,.047,.33),_MoonZenith,_ArenaDaylight),float3(.396,.686,.565));
                float3 cloud = tone(_ToneCloud,lerp(baseTone,1,.35),lerp(float3(.51,.22,.55),_MoonCloud,_ArenaDaylight),float3(.722,.827,.631));
                float3 distant = tone(_ToneFarHills,lerp(baseTone,ridge,.75),lerp(float3(.33,.112,.398),_MoonFarHills,_ArenaDaylight),float3(.639,.757,.553));
                float3 light = tone(_ToneCliffLight,ridge,lerp(float3(.292,.092,.366),_MoonCliffLight,_ArenaDaylight),float3(.569,.702,.482));
                float3 shade = tone(_ToneCliffShade,lerp(ridge,model,.20),lerp(float3(.248,.065,.329),_MoonCliffShade,_ArenaDaylight),float3(.486,.635,.435));
                float3 ink = tone(_ToneNearShade,model,lerp(float3(.191,.042,.30),_MoonNearShade,_ArenaDaylight),float3(.30,.55,.42));
                float3 meadow = tone(_ToneGroundLight,float3(.91,.74,.89),lerp(float3(.54,.207,.56),_MoonGroundLight,_ArenaDaylight),float3(.88,.832,.54));
                float3 col = lerp(horizon,zenith,smoothstep(-.018,.50,y));
                float windY, width;

                #if defined(_SKYLINE_MOON)
                    windY = .282 + .062*sin(2*a-1.32) + .017*cos(4*a+.7);
                    width = .004+.0035*cos(3*a+.5);
                    float second = .355+.091*sin(2*a+.42);
                    float trails = mask(width-abs(y-windY),aa)*smoothstep(.001,.005,width);
                    trails += mask(.004-abs(y-second),aa)*saturate(.44+.58*cos(3*a-.37));
                    col = lerp(col,cloud,trails*.30);
                    float back = .081+.042*cos(9*a+2)+.018*sin(16*a-.8);
                    col = lerp(col,lerp(distant,horizon,.33),mask(back-y,aa));
                    col = moonRidge(col,turns,y,aa,lerp(light,distant,.5),ink,meadow);
                    float front = .042+.025*sin(10*a-.9)+.012*cos(18*a);
                    col = lerp(col,shade,mask(front-y,aa));
                #elif defined(_SKYLINE_OCEAN)
                    windY = .331+.055*sin(3*a-1.10)+.019*sin(9*a+.15);
                    width = .009+.007*sin(5*a+.8);
                    float wake = mask(width-abs(y-windY),aa);
                    wake += .82*mask(width*.65-abs(y-windY+.031+.012*sin(7*a)),aa);
                    col = lerp(col,cloud,.38*wake*smoothstep(-.7,.2,sin(2*a-.8)));
                    float back = .082+.025*sin(8*a-.7)+.012*sin(17*a)+.007*cos(29*a);
                    float front = .043+.018*cos(13*a+.5)+.012*sin(23*a);
                    col = lerp(col,distant,mask(back-y,aa));
                    col = lerp(col,lerp(light,shade,.56),mask(front-y,aa));
                    float3 highlight = tone(_ToneNearLight,float3(.52,.72,.88),lerp(float3(.36,.137,.46),_MoonNearLight,_ArenaDaylight),float3(.57,.728,.47));
                    col = whale(col,ray,aa,highlight,ink,meadow);
                #else
                    windY = .292+.056*sin(3*a-.65)+.014*sin(6*a+1.2);
                    width = .024+.022*cos(4*a-1.52);
                    col = lerp(col,cloud,.32*mask(width-abs(y-windY),aa)*smoothstep(.001,.011,width));
                    float back = .065+.024*cos(10*a)+.019*sin(19*a);
                    col = lerp(col,distant,mask(back-y,aa));
                    col = sproutHills(col,turns,y,aa,lerp(light,shade,.56),lerp(shade,ink,.32));
                float front = .012+.013*sin(12*a-.3)+.008*cos(17*a);
                col = lerp(col,shade,mask(front-y,aa));
                #endif
                #ifndef UNITY_COLORSPACE_GAMMA
                    col = GammaToLinearSpace(col);
                #endif
                return half4(col,1);
            }
            ENDCG
        }
    }
}
