Shader "S/Battle/Player Ink"
{
    Properties
    {
        [PerRendererData] _ImpactTint ("Impact tint", Vector) = (1,1,1,1)
        _MainTex ("Body and eye atlas", 2D) = "white" {}
        [HideInInspector] _Color ("Lamp tint", Color) = (.57,.57,.60,1)
        [HideInInspector] _TavernFill ("Room lamp strength", Float) = .32
        _PorcelainGrey ("Porcelain grey mix", Range(0, 1)) = 0
        [PerRendererData] _DewFinish ("Dew splash glaze", Range(0,1)) = 0
        [PerRendererData] _WaterCrownGlaze ("Water crown glaze", Float) = 0
        [PerRendererData] _HandProjectionY ("Hand projection scale", Float) = 0
        [PerRendererData] _FirstPersonHands ("First person hands", Float) = 0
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
            float _GameFxFade, _SplashEffect;
            #include "../Arena/Arena_Shader_Palette.cginc"
            #include "../Arena/Arena_Shader_TavernLighting.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST, _ImpactTint;
            float _HandProjectionY, _DewFinish, _WaterCrownGlaze, _FirstPersonHands, _ArenaNightBlend, _PorcelainGrey;
            float _TavernActive;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 viewAndCrease : TEXCOORD2;
            };

            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // Reserve near-camera depth for the hands while retaining their own depth order.
                if (_FirstPersonHands > .5)
                {
                    if (_HandProjectionY > 0)
                        o.pos.xy *= _HandProjectionY / abs(UNITY_MATRIX_P._m11);
                    o.pos.z = lerp(UNITY_NEAR_CLIP_VALUE * o.pos.w, o.pos.z, .015);
                }
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.viewAndCrease = float4(WorldSpaceViewDir(v.vertex), v.texcoord1.x);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Screen-door fade retains the opaque depth pass and shared character materials.
                if (_GameFxFade > 0 && _SplashEffect > .5)
                    clip(frac(52.982 * frac(dot(i.pos.xy, float2(.06711056, .00583715)))) - _GameFxFade);
                float3 pigment = tex2D(_MainTex, i.uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = LinearToGammaSpace(pigment);
                #endif
                // Only the light porcelain in the atlas picks up the neutral grey.
                float luminance = dot(pigment, float3(.2126, .7152, .0722));
                float porcelain = smoothstep(.60, .85, luminance);
                pigment = lerp(pigment, float3(.5, .5, .5), porcelain * _PorcelainGrey);
                if (_TavernActive > .5)
                {
                    float3 world = _WorldSpaceCameraPos - i.viewAndCrease.xyz;
                    float key = TavernLightBand(world, i.normal);
                    float3 shadow = lerp(float3(.692,.636,.765), float3(.533,.473,.64), _ArenaNightBlend);
                    float3 cream = lerp(float3(.947,.897,.934), float3(.897,.823,.897), _ArenaNightBlend);
                    return OutputColour(pigment * lerp(shadow, cream, key));
                }
                pigment *= lerp(1.0, .90, porcelain * _ArenaNightBlend);
                float lit = LightBand(i.normal, .23);
                float3 shade = lerp(float3(.79,.72,.79), float3(.55,.51,.68), _ArenaNightBlend);
                float3 light = lerp(float3(1,.98,.97), float3(.89,.86,.99), _ArenaNightBlend);
                shade += float3(-.06,.07,-.13) * _ArenaGreenBlend;
                light += float3(-.02,.02,-.09) * _ArenaGreenBlend;
                float3 colour = pigment * lerp(shade, light, lit);
                if (_WaterCrownGlaze > .5)
                {
                    float3 n = normalize(i.normal);
                    float3 l = normalize(_WorldSpaceLightPos0.xyz);
                    float diffuse = smoothstep(-.65, .85, dot(n, l));
                    float3 halfVector = normalize(normalize(i.viewAndCrease.xyz) + l);
                    float glint = smoothstep(.86, .985, dot(n, halfVector));
                    colour = pigment * lerp(.86 * shade, light, diffuse) * (1 - .15 * i.viewAndCrease.w);
                    colour = lerp(colour, light, .43 * glint);
                }
                else if (_DewFinish > 0)
                {
                    // Keep the same porcelain bands as the projectile, with a small specular glint.
                    float3 halfVector = normalize(normalize(i.viewAndCrease.xyz) + normalize(_WorldSpaceLightPos0.xyz));
                    float shine = smoothstep(.95, .99, dot(normalize(i.normal), halfVector));
                    colour = lerp(colour, light, shine * _DewFinish);
                }
                return OutputColour(colour * _ImpactTint.rgb);
            }
            ENDCG
        }
        UsePass "S/Arena/Tavern/TAVERNLIGHT"
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
