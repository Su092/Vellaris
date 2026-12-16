Shader "S/Arena/Tavern"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [NoScaleOffset] _EmissionMap ("Lamp mask", 2D) = "black" {}
        [HDR] _EmissionColor ("Lamp intensity", Color) = (0,0,0,0)
        [Toggle] _Floor ("Ground surface", Float) = 0
        _NearRadius ("Pink radius (metres)", Float) = 8
        _FarRadius ("Midtone radius (metres)", Float) = 36
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            // The tavern keeps independent atlas materials. Follow LandscapeDayNight's global clock.
            #define _Night _ArenaNightBlend
            #include "Arena_Shader_Palette.cginc"
            sampler2D _MainTex, _EmissionMap;
            float4 _MainTex_ST, _Color, _EmissionColor;
            float _NearRadius, _FarRadius, _Floor;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float tint : TEXCOORD3;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.tint = RadialTint(unity_ObjectToWorld._m03_m23, float2(_NearRadius, _FarRadius));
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
                // Retain the atlas patterns and contrast within the arena's two-tone palette.
                float value = dot(paint, float3(.299,.587,.114));
                float3 pigment;
                if (_Floor > .5)
                    pigment = GroundSurfaceColour(i.world, i.normal, 0);
                else
                {
                    float lit = LightBand(i.normal, .24);
                    pigment = lerp(ObstacleColour(i.tint, lit), GroundColour(lit, i.world.xz),
                                   smoothstep(.36, .90, value));
                }
                float3 colour = pigment * (.55 + .70 * value);
                colour += (paint - value) * lerp(.33, .16, _Night);
                return OutputColour(saturate(colour + lamp * lerp(.35, .78, _Night)));
            }
            ENDCG
        }
    }
}
