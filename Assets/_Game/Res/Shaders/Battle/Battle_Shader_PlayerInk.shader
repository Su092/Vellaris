Shader "S/Battle/Player Ink"
{
    Properties
    {
        [HideInInspector] _TavernLightBand ("Tavern key-light band", Range(0,1)) = 1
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
            #include "Battle_Shader_Porcelain.cginc"

            float4 _MainTex_ST, _ImpactTint;
            float _HandProjectionY, _WaterCrownGlaze, _FirstPersonHands;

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
                float3 light;
                float3 colour = ShadePorcelain(i.uv, i.normal, i.viewAndCrease.xyz, i.viewAndCrease.w, _WaterCrownGlaze, light);
                if (_TavernActive > .5) return OutputColour(colour);
                return OutputColour(colour * _ImpactTint.rgb);
            }
            ENDCG
        }
        UsePass "S/Arena/Tavern/TAVERNLIGHT"
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
