Shader "S/Outdoor/Relief"
{
    Properties
    {
        _Map ("Arena", Float) = 1
        [KeywordEnum(Field, Rock, Basin, Rim)] _Layer ("Surface", Float) = 0
        [HideInInspector] _Src ("Source blend", Float) = 1
        [HideInInspector] _Dst ("Destination blend", Float) = 0
        [HideInInspector] _DepthWrite ("Write Z", Float) = 1
        _Night ("Night", Range(0,1)) = 0
        [ToggleUI] _Snow ("Frontier snow palette", Float) = 0
        [HideInInspector] _IceLevel ("Ice shoreline", Float) = -0.95
        [HideInInspector] _PlayCircle ("Legacy extent", Vector) = (0,0,0,0)
        [HideInInspector] _SnowMap ("Tracks projection", Vector) = (0,0,0,0)
        [HideInInspector] _SnowCover ("Tracks", 2D) = "black" {}
        [HideInInspector] _Shore ("Shore distance", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Off
            Blend [_Src] [_Dst]
            ZWrite [_DepthWrite]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma shader_feature_local _LAYER_FIELD _LAYER_ROCK _LAYER_BASIN _LAYER_RIM
            // LandscapeDayNight blends the field material. The other renderers share
            // materials across the scene and follow the same clock through its global.
            float _Map, _IceLevel;
            #if defined(_LAYER_FIELD)
                #define ARENA_GROUND_DAY_SCALE (_Map == 5 ? .935 : 1.)
            #else
                #define _Night _ArenaNightBlend
            #endif
            #include "../Arena_Shader_FrontierPalette.cginc"
            #include "Arena_Shader_Clouds.cginc"
            float3 _ToneHorizon;
            float4 _SnowMap;
            sampler2D _SnowCover, _Shore;

            struct Vertex
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 tint : COLOR;
                float2 region : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 surface : TEXCOORD2;
            };

            Varyings vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.surface = 0;
                #if defined(_LAYER_ROCK)
                    // Preserve the inverted crystal silhouette. UV1 holds the authored
                    // material slot (0-5 from base to cap, 6 for running water).
                    if (_Map == 2) v.vertex.xz *= 1. - .68 * v.vertex.y * v.vertex.y;
                    float2 radii = _Map >= 6 ? float2(11,58) : float2(8,36);
                    o.surface.xy = float2(v.region.x*8., RadialTint(unity_ObjectToWorld._m03_m23,radii));
                    // Carry headwater distance past the lip. Scroll towards -Z, then down.
                    if (_Map == 4 && o.surface.x>5.5)
                    {
                        o.surface.yz = float2(v.vertex.x,v.vertex.z);
                        float wobble=sin(_Time.y*2.6+v.vertex.x*8.+v.vertex.y*14.);
                        v.vertex.z += .0045*wobble*(1.-smoothstep(.8,1.,v.vertex.y));
                    }
                    // The centre mirror also mirrors UV1 on the steps. Warm stone
                    // modules have matching paint on both halves; prisms use UV1.
                    if (_Map == 5 && v.tint.r > v.tint.b)
                    {
                        bool riser = v.tint.g > .44 && v.tint.b < .37;
                        bool tread = v.tint.g > .90 && v.tint.b < .82;
                        o.surface.x = riser ? 7. : (tread ? 8. : (v.tint.b > .68 ? 5. : 2.));
                        o.surface.z = 4. * (riser ? v.vertex.y : v.vertex.z);
                    }
                #elif defined(_LAYER_RIM)
                    // Only retain the material boundaries in the vertex paint.
                    o.surface.x = dot(v.tint.rgb,float3(.26,.61,.13));
                    o.surface.yz = v.region;
                    if (v.region.x>9.5)
                    {
                        float seed=v.region.y;
                        float pulse=frac(_Time.y*(1.32+.71*seed)+seed*19.);
                        v.vertex.y+=pulse*(1.-pulse)*(1.45+seed*2.2)-.09;
                        v.vertex.xz+=float2(cos(seed*44.),sin(seed*44.))*pulse*.54;
                    }
                #endif
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float Hash(float2 p) { return frac(52.982*frac(dot(p,float2(.06711,.00584)))); }
            float Noise(float2 p)
            {
                float2 f = frac(p);
                p = floor(p);
                f = f*f*(3-2*f);
                return lerp(lerp(Hash(p),Hash(p+float2(1,0)),f.x),
                            lerp(Hash(p+float2(0,1)),Hash(p+1),f.x),f.y);
            }
            float Ridge(float2 p) { return Noise(p)*.59 + Noise(2.43*p+4)*.28 + Noise(p*5.4)*.13; }

            // Four bilinear samples reconstruct a 4x4 cubic B-spline for
            // a smooth surface. Reuse the weights at integer offsets for the two rim samples.
            float SnowDepth(float4 taps, float2 blend)
            {
                float lo=lerp(tex2Dlod(_SnowCover,float4(taps.xy,0,0)).r,
                              tex2Dlod(_SnowCover,float4(taps.zy,0,0)).r,blend.x);
                float hi=lerp(tex2Dlod(_SnowCover,float4(taps.xw,0,0)).r,
                              tex2Dlod(_SnowCover,float4(taps.zw,0,0)).r,blend.x);
                return lerp(lo,hi,blend.y);
            }


            // Hairline cracks follow the low shelf only, using the snow accent.
            float3 FrozenLake(FrontierColours c, float2 p)
            {
                float grain=Ridge(p*.044);
                float2 uv=p*.125+.12*grain;
                float m1=5,m2=5;
                [unroll] for (int x=-1;x<=1;x++)
                [unroll] for (int y=-1;y<=1;y++)
                {
                    float2 cell=floor(uv)+float2(x,y);
                    float a=length(cell+.13+.76*float2(Hash(cell),Hash(cell+8))-uv);
                    m2=min(m2,max(m1,a)); m1=min(m1,a);
                }
                float cracks=(1-smoothstep(0,.03,m2-m1))*smoothstep(.29,.64,grain);
                return lerp(lerp(c.rock,c.floorTint,.66),c.accent,.52*cracks);
            }

            // Use Frontier Ground's three colours, cast shadows and snow deformation.
            float3 FrontierField(Varyings i)
            {
                float2 p=i.world.xz;
                FrontierColours c=FrontierPalette();
                float3 ground=c.floorTint;
                UNITY_BRANCH if (_Snow<.5)
                    ground *= lerp(.927,1.,LightBand(i.normal,.75));
                bool ice = _Snow>.5 && i.world.y < _IceLevel;
                if (ice)
                    ground = FrozenLake(c,p);
                float2 pivot;
                float cover=GroundShadowCoverage(i.world,pivot);
                float shade=RadialTint(pivot,_ArenaShadowRadii);
                ground=lerp(ground,lerp(c.rock,c.floorTint,.34*shade),cover*.82);
                UNITY_BRANCH if (!ice && _Snow>.5 && _SnowMap.w>0.)
                {
                    float2 uv=p*_SnowMap.z+_SnowMap.xy;
                    float texel=_SnowMap.w;
                    float2 cell=uv/texel-.5;
                    float2 f=frac(cell), a=1.-f;
                    float2 w0=a*a*a/6., w3=f*f*f/6.;
                    float2 blend=(1.+3.*f+3.*f*f-2.*f*f*f)/6.;
                    float2 centre=floor(cell)+.5;
                    float4 taps=float4(centre-w0/(1.-blend),centre+1.+w3/blend)*texel;
                    float depth=SnowDepth(taps,blend);
                    // Skip rim samples on untouched snow and fade their contribution at the edge.
                    UNITY_BRANCH if (depth>0.)
                    {
                        float slope=SnowDepth(taps+texel,blend)-SnowDepth(taps-texel,blend);
                        float rim=4.*depth*(1.-depth);
                        float3 trough=ground*float3(.52,.64,.77);
                        ground=lerp(ground,trough,smoothstep(.15,.82,depth));
                        ground+=(.056*rim+.15*slope*smoothstep(0.,.06,depth))*float3(.86,.93,1.);
                    }
                }
                return ground;
            }

            // Vermilion Ground scatters these leaves over ivory in both courtyards.
            float3 Courtyard(float3 ground, Varyings i)
            {
                float2 p = i.world.xz;
                float2 tile = p*.72;
                float3 hash = frac(float3(floor(tile).xyx) * float3(.1031,.1030,.0973));
                hash += dot(hash, hash.yxz+33.33);
                hash = frac((hash.xxy+hash.yxx)*hash.zyx);
                float2 q = frac(tile)-.21-.58*hash.xy;
                float a = atan2(q.y,q.x)+hash.y*6.28;
                float radius = (.052+.038*hash.x)*(.57+.48*pow(abs(cos(a*3.5)),5));
                float aa = max(.001,length(fwidth(p))*.38);
                float leaf = smoothstep(-aa,aa,radius-length(q))*step(.73,hash.z);
                leaf *= 1-smoothstep(.045,.13,aa);
                ground = lerp(ground,ObstacleColour(RadialTint(p,_ArenaShadowRadii),1),leaf);
                return ground;
            }

            float3 CloudTone()
            {
                float3 day = lerp(float3(217,167,152)/255.,_ToneCloud,_ArenaDaylight);
                float3 night = lerp(float3(.45,.17,.47),_MoonCloud,_ArenaDaylight);
                return lerp(lerp(day,night,_Night),float3(.722,.827,.631),_ArenaGreenBlend);
            }

            // Broken planar strokes. Size falls below one pixel at the horizon,
            // where row-based glints should disappear instead of sparkling.
            float Paint(float edge, float aa)
            {
                aa = max(.0001,aa);
                return smoothstep(-aa,aa,edge);
            }
            float WaterSeed(float2 id)
            {
                float3 p = frac(id.xyx*float3(.1031,.1030,.0973));
                p += dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float Stroke(float2 uv, float clock)
            {
                float2 span = fwidth(uv);
                uv.x += WaterSeed(float2(floor(uv.y),41.))*9.;
                float h = WaterSeed(floor(uv));
                float2 q = frac(uv)-.5;
                q.y += (frac(h*13.7)-.5)*.53;
                float phase = sin(6.283*h + clock);
                float d = min(.252+.09*phase+.061*sin(h*51.)-abs(q.x),.098+.045*phase-abs(q.y+.029*q.x)-.17*abs(q.x));
                return Paint(d,.56*max(span.x,span.y)) * smoothstep(.53,.76,h)
                       * (1.-smoothstep(.10,.42,span.y));
            }

            // Colours shared by the headwaters, the lip and the receiving pond.
            float3 Stream(float light)
            {
                return lerp(ObstacleColour(.38,1.),CloudTone(),light);
            }

            float3 Pool(float2 p)
            {
                float t = _Time.y;
                float2 q = (p-float2(.25,44.46))*float2(.72,1.);
                float r = length(q);
                float aa = max(.01,fwidth(r)*.58);
                float phase = r*.45-t*.72;
                float arc = abs(frac(phase)-.5);
                float pulse = Paint(.043-arc,aa*.45);
                // Break the rings into arcs and let them vanish towards the bank.
                float cut = sin(q.x*1.63+t*.87)+cos(q.y*1.92-t*.53);
                pulse *= smoothstep(-.46,.18,cut)*(1.-smoothstep(2.,5.9,r));
                float ripple = Stroke((p-float2(t*.28,-t*.31))*float2(.36,1.03),t*1.84);
                float edge = length((p-float2(0,41.85))*float2(.155,.183));
                float bed = .26+.12*Paint(edge-.69+.043*sin(p.x*1.87+t),aa*.2);
                float contact = length(q*float2(.48,.97))-.105*sin(q.x*5.+t*4.);
                float froth = Paint(1.15-contact,aa);
                float foam = Paint(.84+.17*sin(q.x*3.-t*2.5)-contact,aa);
                return Stream(lerp(bed,.93,max(max(.62*pulse,.53*ripple),.47*froth+.53*foam)));
            }

            float3 Cascade(Varyings i)
            {
                float u = i.surface.y, z = i.surface.z;
                float t = _Time.y;
                float path = i.world.y + i.world.z;
                float lane = u + .021*sin(path*.62+t*2.7+u*5.);
                float aa = max(.001,fwidth(u)*.56);
                float bank = Paint(abs(lane)-.82,aa);
                float seam = Paint(.19-abs(lane+.27),aa);
                float deep = Paint(.09-abs(lane-.47),aa);
                float sheet = .32+.18*seam+.12*bank-.105*deep;
                float jet = Stroke(float2((path+5.7*t)*.124,lane*4.4),t*2.);
                float streak = Stroke(float2((path+4.3*t)*.079+.37,lane*2.38+.42),t*1.5);
                float lip = Paint(.106-abs(z+.34),fwidth(z)*.55);
                float toe = 1.-smoothstep(1.77,2.59,i.world.y+.17*sin(u*12.-t*4.));
                float foam = toe * (1.-step(6.,abs(i.world.x)));
                float3 falling = Stream(lerp(sheet,.93,max(max(.84*jet,.64*streak),max(.49*lip,foam))));
                float shaft = min(distance(i.world.xz,float2(-29.5,39.8)),distance(i.world.xz,float2(60.2,29.5)));
                float3 lower = shaft<7. ? ObstacleColour(.22,0)*.16 : Stream(.74);
                return lerp(lower,falling,smoothstep(-12.,shaft<7. ? 1. : -8.,i.world.y));
            }

            float3 Field(Varyings i)
            {
                float3 colour = 0;
                UNITY_BRANCH if (_Map >= 6) colour = FrontierField(i);
                else
                {
                    colour = GroundSurfaceColour(i.world,i.normal,0);
                    if (_Map == 5) colour = Courtyard(colour,i);
                }
                return colour;
            }

            float3 Rock(Varyings i)
            {
                float3 result = 0;
                float slot = i.surface.x;
                float tint = i.surface.y;
                if (_Map >= 6)
                {
                    // Same light band and distance fade as Frontier Props.
                    FrontierColours c = FrontierPalette();
                    float3 pigment = c.rock;
                    if (_Snow>.5) {
                        if (slot>=3.5) pigment=c.accent;
                        else if (slot>=2.5) pigment=c.floorTint;
                    } else {
                        if (slot<.5 || (slot>1.5 && slot<2.5)) pigment=c.accent;
                        if (slot>=3.5) pigment=c.floorTint;
                    }
                    float3 lit=pigment*lerp(.775,1.,LightBand(i.normal,.42));
                    result = lerp(lit,c.floorTint,tint*.46);
                }
                else
                {
                    float3 ink = ObstacleColour(tint,LightBand(i.normal,.24));
                    float3 stone = GroundColour(LightBand(i.normal,.75),i.world.xz);
                    // Ivory terraces use their original palette slot, with a darker cut face.
                    if (_Map==5 && abs(slot-4.5)<.15)
                        stone*=lerp(.855,1.,smoothstep(.22,.86,i.normal.y));
                    result = ink;
                    if (_Map == 5)
                    {
                        // Keep the warm riser shadow quiet against the red balustrades.
                        if (slot>6.5)
                        {
                            // Four steps per module. Pick out the nosing from either
                            // approach and fade narrow edges before they alias.
                            float footprint = max(.01,fwidth(i.surface.z));
                            float edge = abs(frac(i.surface.z+.5)-.5);
                            float width = slot>7.5 ? .065 : .13;
                            float stripe = saturate((width-edge)/footprint+.5)*(1.-smoothstep(.14,.48,footprint));
                            float shade = slot>7.5 ? stripe*.24 : .22-.18*stripe;
                            result = lerp(stone,ink,shade);
                        }
                        else result = lerp(ink,stone,step(3.5,slot));
                    }
                    if (_Map == 4)
                    {
                        if (slot>5.5)
                        {
                            result = Cascade(i);
                        }
                        else result = lerp(ink,stone,step(2.5,slot));
                    }
                }
                return result;
            }

            float3 Rim(Varyings i)
            {
                float3 result=0;
                // Keep the very same distance ramp, light bands and pigments as the
                // playable rim. The outlying strips run from base to top, so their
                // winding is opposite to that of the caps and the main island.
                float role = i.surface.y;
                bool outland = role>.5 && role<3.5;
                bool crown = role>2.5;
                bool shoulder = role>1.5 && !crown;
                float3 normal = (outland && !crown) ? -i.normal : i.normal;
                float value = i.surface.x;
                if (_Map>=6)
                {
                    FrontierColours c = FrontierPalette();
                    float3 pigment = c.rock;
                    if (outland)
                    {
                        if (crown) pigment = lerp(c.floorTint,c.accent,_Snow);
                        else if (shoulder) pigment = c.floorTint;
                        else if (_Snow<.5 && i.surface.z<.5) pigment = c.accent;
                    }
                    else if (_Snow>.5 && value>.80) pigment = c.accent;
                    else if (_Snow<.5 && value<.35) pigment = c.accent;
                    else if (value>.61) pigment = c.floorTint;
                    float3 lit = pigment*lerp(.775,1.,LightBand(normal,.42));
                    result = lerp(lit,c.floorTint,RadialTint(i.world.xz,float2(11,58))*.46);
                }
                else
                {
                    float band = LightBand(normal,.24);
                    float tint = RadialTint(i.world.xz,float2(8,36));
                    float3 rock = ObstacleColour(tint,band);
                    float3 turf = GroundColour(LightBand(normal,.75),i.world.xz);
                    bool grass = outland ? (crown || (shoulder && _Map!=2)) : value>=.68;
                    result = grass ? turf : rock;
                    if (_Map==4 && role>3.5)
                    {
                        if (role<4.5) result=Pool(i.world.xz);
                        else
                        {
                            float depth=smoothstep(-11.,3.,i.world.y);
                            result=ObstacleColour(.22,band)*(.25+depth*.68);
                            if (role>5.5) result*=.65;
                            if (role>6.5) result=GroundColour(LightBand(i.normal,.75),i.world.xz);
                            if (role>7.5) result=ObstacleColour(RadialTint(i.world.xz,float2(8,36)),band);
                            if (role>8.5)
                            {
                                float t = _Time.y;
                                float flow = Stroke((i.world.zx+float2(t*2.8,0))*float2(.31,1.12),t);
                                result = Stream(.33+.36*flow);
                            }
                            if (role>9.5) result=CloudTone();
                        }
                    }
                }
                return result;
            }

            // Large, widely separated patches leave calm negative space. Both
            // layers drift along the same axis as the banks in the sky.
            float CloudShelf(float2 uv)
            {
                float2 span = fwidth(uv);
                uv.x += 6.*WaterSeed(float2(3.,floor(uv.y)));
                float h = WaterSeed(floor(uv));
                float2 q = frac(uv)-.5;
                q.y += (frac(h*31.)-.5)*.29;
                float d = CloudCut(q.x/(.23+.235*h),q.y/(.14+.146*h),h);
                return Paint(d,max(span.x,span.y)*2.1)*smoothstep(.15,.65,h);
            }
            float3 Basin(float2 p)
            {
                float3 ink=ObstacleColour(1,1);
                float3 haze=lerp(lerp(float3(203,173,151)/255.,_ToneHorizon,_ArenaDaylight),
                                 lerp(float3(.415,.145,.46),_MoonHorizon,_ArenaDaylight),_Night);
                haze=lerp(haze,float3(.796,.847,.608),_ArenaGreenBlend);
                float3 cloud=CloudTone();
                if (_Map>=6)
                {
                    FrontierColours c=FrontierPalette();
                    ink=c.rock;
                    haze=c.floorTint*lerp(1.15,.87,_Snow);
                    cloud=c.floorTint;
                }
                float t = _Time.y;
                float2 wind = float2(.91,.23)*t;
                float dist = distance(p,_WorldSpaceCameraPos.xz);
                float3 water;
                if (_Map==3 || _Map==4 || _Map==6)
                {
                    // Flat reflection planes and a handful of cut-paper highlights.
                    float2 uv = float2(p.x+.24*p.y,p.y-.24*p.x);
                    float plane = CloudShelf((uv-wind*.52)*float2(.016,.044));
                    float wake = Stroke((uv-wind*1.23)*float2(.081,.28),t*1.42);
                    float glint = Stroke((uv-wind*.66+19.)*float2(.155,.55),t*2.21);
                    float3 deep = _Map==6 ? ink : ObstacleColour(.55,1.);
                    water = lerp(deep,haze,(_Map==6 ? .31 : .38)+.14*plane);
                    water = lerp(water,cloud,max(.52*wake,.69*glint));
                    if (_Map==4)
                    {
                        float d=min(length((p-float2(-29.5,39.7))*float2(.7,1)),length((p-float2(60.2,29.5))*float2(.77,1)));
                        water*=lerp(.31,1.,smoothstep(4.4,6.6,d));
                    }
                    if (_Map==3)
                    {
                        float edge = (tex2D(_Shore,p/256.+.5).r-.5)*16.;
                        float along = sin(p.x*.38+p.y*.26-t*.83);
                        float flow = edge+.31*along+.24*sin(p.y*.45+t*1.6);
                        float aa = clamp(fwidth(edge)*.55,.04,.54);
                        float foam = Paint(.48-flow,aa);
                        float crest = Paint(.136-abs(flow-1.52-.42*sin(t*1.73)),aa);
                        water = lerp(water,cloud,.27*(1.-smoothstep(.45,3.2,flow)));
                        water = lerp(water,cloud,max(.91*foam,.74*crest*smoothstep(-.51,.03,along)));
                    }
                }
                else
                {
                    // Islands above a cloud deck. No sea glitter on the cloud deck.
                    float2 q = float2(p.x+.18*p.y,p.y-.18*p.x);
                    float bank = CloudShelf((q-wind)*float2(.008,.016));
                    float drift = CloudShelf((q-wind*1.76+24.)*float2(.015,.033));
                    if (_Map==2) ink = ObstacleColour(.14,0);
                    water = lerp(ink,haze,_Map==2 ? .32 : .47);
                    water = lerp(water,cloud,max(.32*bank,.22*drift));
                    if (_Map==2)
                    {
                        float2 cell = p*.13;
                        float h = WaterSeed(floor(cell));
                        float2 star = abs(frac(cell)-.5);
                        float sparkle = Paint(.074-star.x-.64*star.y,.5*length(fwidth(cell)));
                        water = lerp(water,cloud,step(.77,h)*sparkle*(.59+.32*sin(1.8*t+39.*h)));
                    }
                }
                return lerp(water,haze,.38*smoothstep(100.,275.,dist));
            }

            half4 frag(Varyings i) : SV_Target
            {
                #if defined(_LAYER_BASIN)
                    half4 result=OutputColour(Basin(i.world.xz));
                    float d=distance(i.world,_WorldSpaceCameraPos.xyz);
                    result.a=unity_OrthoParams.w>.5 ? 1. : 1.-smoothstep(176.,410.,d);
                    return result;
                #elif defined(_LAYER_ROCK)
                    return OutputColour(Rock(i));
                #elif defined(_LAYER_RIM)
                    return OutputColour(Rim(i));
                #else
                    return OutputColour(Field(i));
                #endif
            }
            ENDCG
        }
    }
}
