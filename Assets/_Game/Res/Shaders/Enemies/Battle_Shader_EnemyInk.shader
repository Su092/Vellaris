Shader "S/Battle/Enemy Ink"
{
    Properties
    {
        _MainTex ("Body and eye atlas", 2D) = "black" {}
        [PerRendererData] _StatusInk ("Burn, plague, frost, frozen", Vector) = (0,0,0,0)
        [PerRendererData] _BossSignal ("Glint strength, awakened, time, ground Y", Vector) = (0,0,0,0)
        _Liquid ("Liquid finish", Range(0,1)) = 0
        [PerRendererData] _HitFlash ("Hit flash", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float _GameFxFade, _SplashEffect;
            #include "../Arena/Arena_Shader_Palette.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _StatusInk, _BossSignal;
            float _Liquid, _ArenaNightBlend, _HitFlash;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 world : TEXCOORD2;
                float3 local : TEXCOORD3;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.local = v.vertex.xyz;
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Screen-door fade retains the opaque depth pass and shared character materials.
                if (_GameFxFade > 0 && _SplashEffect > .5)
                    clip(frac(52.982 * frac(dot(i.pos.xy, float2(.06711056, .00583715)))) - _GameFxFade);
                float3 atlas = tex2D(_MainTex, i.uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    atlas = LinearToGammaSpace(atlas);
                #endif

                // The ten atlases share a charcoal body, lighter plates and coral eyes.
                float plate = saturate((atlas.b * 255.0 - 40.0) / 32.0) * (1.0 - _Liquid);
                float eye = saturate((atlas.r - atlas.b + 0.015) / 0.69) * (1.0 - _Liquid);
                float3 n = normalize(i.normal);
                float lit = LightBand(n, 0.23);
                float3 dayShade = lerp(float3(39,23,38), float3(53,30,48), plate);
                float3 dayLight = lerp(float3(59,35,53), float3(84,47,69), plate);
                float3 nightShade = lerp(float3(27,15,40), float3(42,23,58), plate);
                float3 nightLight = lerp(float3(53,32,71), float3(78,48,93), plate);
                float3 shade = lerp(dayShade, nightShade, _ArenaNightBlend);
                float3 light = lerp(dayLight, nightLight, _ArenaNightBlend);
                shade += (lerp(float3(29,37,33),float3(40,48,41),plate) - dayShade) * _ArenaGreenBlend;
                light += (lerp(float3(47,58,49),float3(65,77,62),plate) - dayLight) * _ArenaGreenBlend;
                float3 colour = lerp(shade, light, lit);

                // Give only the burst fragments a small, tinted wet glint.
                float3 halfDir = normalize(normalize(UnityWorldSpaceViewDir(i.world)) + normalize(_WorldSpaceLightPos0.xyz));
                float glint = smoothstep(0.94, 0.97, dot(n, halfDir)) * lit;
                colour += _Liquid * glint * float3(36,21,34);
                // Restrict pigment to the body, leaving the eye atlas readable.
                float frost = max(_StatusInk.z, _StatusInk.w);
                float3 frostLight = lerp(float3(164,205,216), float3(60,132,206), frost);
                float3 frostShade = lerp(float3(88,131,164), float3(43,76,151), frost);
                colour = lerp(colour, lerp(frostShade, frostLight, lit), saturate(frost*1.35));
                float icyEdge = pow(1-saturate(abs(dot(n,normalize(UnityWorldSpaceViewDir(i.world))))),3);
                colour = lerp(colour, float3(211,240,243), _StatusInk.w*(.18+.78*icyEdge));
                if (_StatusInk.w > 0)
                {
                    float3 q = i.local * 2.8;
                    float facet = abs(frac(q.x*.72 + q.y*1.24 + q.z*.41 + abs(frac(q.z+.3*q.x)-.5)*1.15)-.5);
                    float seam = 1-smoothstep(.008,.032+fwidth(facet),facet);
                    colour = lerp(colour, float3(190,228,241), .58*seam);
                }
                if (_StatusInk.x + _StatusInk.y > 0)
                {
                    float3 p = i.local * 5.5;
                    float heat = sin(p.x*2.7 + p.z*1.7 + sin(p.y*2.2-_Time.y*6));
                    float ember = smoothstep(.42,.93,heat) * (.55+.2*sin(p.y*3-_Time.y*8));
                    colour = lerp(colour, lerp(float3(178,77,66),float3(255,188,117),lit),ember*_StatusInk.x);
                    float3 cell = frac(p*1.1+.22)-.5;
                    float mottles = 1-smoothstep(.16,.34,length(cell));
                    colour = lerp(colour, lerp(float3(112,117,132), float3(172,213,176),lit),
                        _StatusInk.y*(.16+.82*mottles));
                }
                // Apply dusk dimming before adding the coral eye colour.
                colour *= lerp(1.0, .85, _ArenaNightBlend);
                float3 eyeCoral = EnemyEyeCoral(_ArenaNightBlend);
                colour = lerp(colour, eyeCoral, eye);
                if (_BossSignal.y > .5 && _BossSignal.x > 0)
                {
                    // Only the moving reflection adds light. Keep the eyes and base ink intact.
                    float edge = pow(1-saturate(abs(dot(n,normalize(UnityWorldSpaceViewDir(i.world))))),3.7);
                    float height = i.world.y - _BossSignal.w;
                    float wave = height*.76 + .13*i.local.x + .047*sin(i.local.y*4+i.local.x*3) - _BossSignal.z*.82;
                    float d = abs(frac(wave)-.5);
                    float aa = min(.022, fwidth(wave)*.5);
                    float streak = 1-smoothstep(.006,.026+aa,d);
                    float halo = 1-smoothstep(.014,.085+aa,d);
                    float glint = (.64+.36*sqrt(edge))*(1-eye)*_BossSignal.x;
                    colour += (float3(218,22,12)*streak + float3(74,2,1)*halo)*glint;
                }
                float3 flash = lerp(float3(255,128,115), float3(255,239,210), lit);
                colour = lerp(colour, flash, smoothstep(0.0, 0.8, _HitFlash));
                return OutputColour(colour / 255.0);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
