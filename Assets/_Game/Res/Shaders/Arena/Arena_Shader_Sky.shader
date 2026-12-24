Shader "S/Outdoor/Procedural Sky"
{
    Properties { [Toggle] _Night ("Night", Float) = 0 }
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
            #include "UnityCG.cginc"
            float _Night, _ArenaGreenBlend;
            float _ArenaTonePreview, _ArenaDaylight;
            float3 _ToneZenith, _ToneHorizon, _ToneCloud, _ToneFarHills, _ToneCliffLight, _ToneCliffShade;
            float3 SkyTone(float3 day, float3 night, float3 green, float3 preview)
            {
                if (_ArenaTonePreview > .5) return preview;
                return lerp(lerp(lerp(day / 255., preview, _ArenaDaylight), night, saturate(_Night)),green / 255.,_ArenaGreenBlend);
            }
            struct Interpolators { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; };
            Interpolators vert(float4 vertex : POSITION)
            {
                Interpolators o;
                o.pos = UnityObjectToClipPos(vertex);
                o.ray = vertex.xyz;
                return o;
            }

            float randomCell(float x) { return frac(sin(x*31.417+4.72)*1374.19); }

            // Work in turns: wrapped cell IDs keep the skyline continuous at the azimuth seam.
            float mesa(float turns, float count, float seed, float scale, out float facet)
            {
                float x = frac(turns + seed*.013)*count;
                float cell = floor(x);
                float h = randomCell(cell+seed);
                float w = randomCell(cell+seed+19);
                float p = frac(x)-lerp(.35,.65,w);
                float width = lerp(.11,.26,w);
                float side = (1.0-smoothstep(width,width+.12,abs(p)));
                float shoulder = (1.0-smoothstep(width+.06,width+.22,abs(p)));
                facet = smoothstep(-width*.39,-width*.36,p + .025*sin(cell));
                return scale * ((.05+.16*h*h)*side + (.015+.030*w)*shoulder);
            }

            float cover(float y, float edge)
            {
                float delta = edge-y;
                float aa = max(.00055,fwidth(delta));
                return smoothstep(-aa,aa,delta);
            }

            fixed4 frag(Interpolators i) : SV_Target
            {
                float3 ray = normalize(i.ray);
                float a = atan2(ray.x,ray.z);
                float turns = a / (2*UNITY_PI);
                float y = ray.y;
                float3 horizon = SkyTone(float3(203,173,151),float3(.415,.145,.46),float3(203,216,155),_ToneHorizon);
                float3 zenith = SkyTone(float3(211,133,121),float3(.22,.047,.33),float3(101,175,144),_ToneZenith);
                float3 col = lerp(horizon,zenith,smoothstep(-.035,.73,y));

                // One broad wind-swept bank dissolves at its ends like a flat painted shape.
                float wind = .37 + .032*sin(3*a+.4) + .022*cos(5*a);
                float depth = .014 + .020*cos(2*a-.7) + .011*sin(7*a);
                float cloud = cover(abs(y-wind), depth) * smoothstep(.002,.015,depth);
                col = lerp(col,SkyTone(float3(217,167,152),float3(.45,.17,.47),float3(184,211,161),_ToneCloud),cloud*.36);

                float face;
                float farHeight = .069 + .028*sin(3*a-.4) + .016*cos(7*a)
                                + mesa(turns,11,15,.77,face);
                float3 farTone = SkyTone(float3(207,153,153),float3(.33,.112,.398),float3(163,193,141),_ToneFarHills);
                col = lerp(col,farTone,cover(y,farHeight));

                float nearHeight = .004 + .018*cos(5*a+.7) + .011*sin(9*a)
                                 + mesa(turns,8,38,1.16,face);
                // A thin asymmetric spur breaks up the wider, low mesas.
                float spurAxis = atan2(sin(a+.47),cos(a+.47));
                float spurFoot = 1.0-smoothstep(.045,.12,abs(spurAxis));
                float spurCap = 1.0-smoothstep(.023,.041,abs(spurAxis+.008));
                float spur = .026 + .089*spurFoot + .193*spurCap;
                if (spur > nearHeight && spurFoot > .001)
                {
                    nearHeight = spur;
                    face = smoothstep(-.016,-.013,spurAxis);
                }
                float3 rockLight = SkyTone(float3(210,143,138),float3(.292,.092,.366),float3(145,179,123),_ToneCliffLight);
                float3 rockShade = SkyTone(float3(212,124,131),float3(.248,.065,.329),float3(124,162,111),_ToneCliffShade);
                col = lerp(col,lerp(rockLight,rockShade,face),cover(y,nearHeight));
                #ifndef UNITY_COLORSPACE_GAMMA
                    col = GammaToLinearSpace(col);
                #endif
                return fixed4(col,1);
            }
            ENDCG
        }
    }
}
