Shader "S/Battle/Resonant Beam"
{
    SubShader
    {
        Tags { "Queue"="Transparent-1" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            // A lightly tinted core preserves its hue over warm scenery. The spill adds soft light.
            Blend One OneMinusSrcAlpha, Zero One
            Cull Back ZWrite Off ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _GameFxFade;
            struct Varyings { float4 pos : SV_POSITION; float2 profile : TEXCOORD0; float2 strand : TEXCOORD1; };
            Varyings vert(appdata_base v)
            {
                float z = saturate(v.vertex.z);
                float lengthWS = length(unity_ObjectToWorld._m02_m12_m22);
                // Anchor both ends and keep the original mid-beam motion.
                float s = z * clamp(lengthWS, 1, 22);
                float t = _Time.y;
                float envelope = 4*z*(1-z) * saturate(lengthWS);
                float2 wobble = float2(sin(2.13*s-11*t)+.47*sin(4.31*s+18.7*t+.4),
                                       sin(1.71*s+13.3*t+1.8)+.42*sin(3.57*s-21.1*t));
                float2 center = wobble * (.92 * envelope);
                float2 eye = ObjSpaceViewDir(float4(center,z,1)).xy;
                float2 across = dot(eye,eye) > 1e-6 ? normalize(float2(-eye.y,eye.x)) : float2(1,0);
                Varyings o;
                // Scale the light profile independently of the mid-beam wobble.
                const float beamScale = 3.0;
                float2 radial = v.vertex.xy * 2.60;
                // Gather near the muzzle and point of contact to avoid a blunt end cap.
                float ends = smoothstep(0, .085, min(z,1-z));
                v.vertex.xy = radial * beamScale * lerp(.16,1,ends) + center;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.profile = float2(dot(radial,across), z * lengthWS);
                // Project the full travelling helix, including its far side.
                float sn, cs;
                sincos(1.46*s - 7.4*t, sn, cs);
                float2 orbit = float2(cs,sn);
                o.strand = float2(dot(orbit,across),dot(orbit,float2(across.y,-across.x)));
                return o;
            }
            float band(float offset, float radius, float pixelSq)
            {
                float r2 = radius * radius;
                float spread = r2 + pixelSq;
                return exp2(-offset*offset/spread) * sqrt(r2/spread);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float u = i.profile.x;
                float pixel = min(fwidth(u),2.0);
                float pixelSq = .14*pixel*pixel;
                float flow = .5 + .5*cos(1.95*i.profile.y - 14*_Time.y);
                float pulse = flow*flow;
                float depth = i.strand.y;
                float x = abs(u);
                float body = band(u,.415,pixelSq);
                float axis = band(u-.035*i.strand.x, .105+.034*pulse, pixelSq);
                float shoulder = sqrt(saturate(1-u*u/.55));
                float side = saturate(.5+.5*u/.72);
                // Keep the strand lit through the back arc and both tapered ends.
                // Filter across the strand itself, including its slope in projection.
                float offset = u-.78*i.strand.x;
                float strandPixel = min(fwidth(offset),2.0);
                float sheen = band(offset,.095,.14*strandPixel*strandPixel)
                            * lerp(.78,1.0,smoothstep(-1.0,1.0,depth));
                float halo = exp2(-.86*x*x) * (1-smoothstep(1.62,2.40,x));

                // Round mint body, narrow luminous thread and continuous edge light.
                half3 shade = lerp(half3(.38,.63,.65),half3(.54,.77,.72),side);
                half3 jade = lerp(shade,half3(.645,.795,.755),shoulder*shoulder);
                half3 pearl = half3(.885,.965,.88);
                half3 mist = half3(.32,.64,.61);
                half3 glint = half3(.78,.945,.88);
                #ifndef UNITY_COLORSPACE_GAMMA
                    jade = GammaToLinearSpace(jade);
                    pearl = GammaToLinearSpace(pearl);
                    mist = GammaToLinearSpace(mist);
                    glint = GammaToLinearSpace(glint);
                #endif
                const half peakAlpha = .95;
                half coreAlpha = peakAlpha * body;
                half spill = (.15+.068*pulse)*halo;
                half curl = (.48+.23*pulse)*sheen;
                half3 color = lerp(jade,pearl,axis*(.76+.24*pulse));
                half3 light = color * coreAlpha + mist * spill;
                half opacity = coreAlpha + .50 * spill;
                light = lerp(light, glint, curl);
                opacity = lerp(opacity, 1, curl);
                // Paired glints run along the existing helix, narrowing toward the point of contact.
                float packet = pow(saturate(flow),6);
                float runner = band(x-.56, .123+.105*packet, pixelSq) * (.23+.70*packet);
                light = lerp(light, lerp(mist,pearl,packet), runner);
                opacity = lerp(opacity,1,runner);
                light *= peakAlpha / max(peakAlpha, opacity);
                return half4(light,min(peakAlpha, opacity)) * saturate(1-_GameFxFade);
            }
            ENDCG
        }
    }
}
