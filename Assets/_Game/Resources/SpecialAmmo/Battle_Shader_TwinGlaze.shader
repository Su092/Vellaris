Shader "Battle/Twin Glaze"
{
    Properties
    {
        _MainTex ("Fish atlas", 2D) = "white" {}
        _Style ("Fish polarity, shot polarity x2, or fusion (0)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "../../Res/Shaders/Arena/Arena_Shader_Palette.cginc"
            sampler2D _MainTex;
            float4 _ResonanceStroke;
            float _Style, _GameFxFade, _ArenaNightBlend;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 view : TEXCOORD2;
                half white : TEXCOORD3;
            };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                if (abs(_Style) == 1)
                {
                    // The two source poses are opposite. Carry the stroke towards the fork
                    // in fish-local space, leaving the head and painted star steady.
                    float2 spine = _Style * float2(.914, -.407);
                    float2 across = float2(-spine.y, spine.x);
                    float along = dot(v.vertex.xy, spine);
                    float height = dot(v.vertex.xy, across);
                    float u = along - .62 * height;
                    float tail = smoothstep(-.26, .78, u);
                    float fork = smoothstep(.32, .53, u);
                    float beat = _Time.y * 13.3 + .65 * sin(_Time.y * 4.19);
                    float wave = beat - 3.1 * u;
                    float2 fin = float2(along - .446, height + .03) * fork;
                    float flex = .31 * sin(beat - 2.35);
                    float2 bend = float2(-fin.y, fin.x) * sin(flex) + fin * (cos(flex) - 1);
                    v.vertex.xy += spine * bend.x + across * (bend.y + .098 * tail * sin(wave));
                    v.vertex.z += .125 * tail * cos(wave);

                    // During resonance the stroke travels from the shoulder into the two fins.
                    float power = _ResonanceStroke.x;
                    float kick = _ResonanceStroke.y - 3.5 * u;
                    float body = smoothstep(-.52, .56, u);
                    float flick = .36 * sin(_ResonanceStroke.y - 2.6);
                    float2 curl = float2(-fin.y, fin.x) * sin(flick) + fin * (cos(flick) - 1);
                    v.vertex.xy += power * (across * (.18 * body * sin(kick) + curl.y) + spine * curl.x);
                    v.vertex.z += power * .10 * body * cos(kick);
                }
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.view = WorldSpaceViewDir(v.vertex);
                o.white = _Style == 0 ? v.color.r : step(0,_Style);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                if (_GameFxFade > 0)
                    clip(frac(52.982 * frac(dot(i.pos.xy,float2(.06711,.00584)))) - _GameFxFade);
                // Match the base swatches of the two fish in the original projectile atlas.
                float3 ink = float3(91,56,84)/255.0;
                float3 ivory = float3(255,240,217)/255.0;
                float3 pigment = lerp(ink,ivory,i.white);
                if (abs(_Style) == 1)
                {
                    pigment = tex2D(_MainTex,i.uv).rgb;
                    #ifndef UNITY_COLORSPACE_GAMMA
                        pigment = LinearToGammaSpace(pigment);
                    #endif
                }
                float3 n = normalize(i.normal);
                float3 v = normalize(i.view);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float band = LightBand(n,.23);
                float3 shade = lerp(float3(.72,.68,.79),float3(.99,.98,.96),band);
                float rim = pow(1-saturate(dot(v,n)),3);
                float shine = smoothstep(.967,.986,dot(normalize(l+v),n));
                float3 color = pigment*shade*(1-.14*_ArenaNightBlend);
                if (i.white < .5) return OutputColour(color);
                color = lerp(color,float3(.82,1,.97),.22*rim);
                return OutputColour(lerp(color,1,.76*shine));
            }
            ENDCG
        }
    }
}
