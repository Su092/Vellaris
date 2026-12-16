Shader "S/Arena/Tavern"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [NoScaleOffset] _EmissionMap ("Lamp mask", 2D) = "black" {}
        [HDR] _EmissionColor ("Lamp intensity", Color) = (0,0,0,0)
        [Toggle] _Floor ("Ground surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Arena_Shader_Palette.cginc"
            sampler2D _MainTex, _EmissionMap;
            float4 _MainTex_ST, _Color, _EmissionColor;
            float _ArenaNightBlend, _Floor;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                float3 normal : TEXCOORD2;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 paint = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                float3 lamp = tex2D(_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    paint = LinearToGammaSpace(paint);
                    lamp = LinearToGammaSpace(lamp);
                #endif
                // Scale brightness only, so both light bands keep the original atlas hues.
                float lit = LightBand(i.normal, _Floor > .5 ? .75 : .24);
                float brightness = lerp(.82, 1, lit) * lerp(1, .62, _ArenaNightBlend);
                if (_Floor > .5)
                {
                    float2 pivot;
                    brightness *= 1 - .28 * GroundShadowCoverage(i.world, pivot);
                }
                return OutputColour(saturate(paint * brightness + lamp));
            }
            ENDCG
        }
    }
}
