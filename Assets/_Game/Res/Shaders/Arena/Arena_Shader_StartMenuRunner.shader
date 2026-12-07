Shader "S/Arena/Start Menu Runner"
{
    Properties
    {
        _MainTex ("Body atlas", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _StartMenuNightBlend;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag(Varyings i) : SV_Target
            {
                float3 pigment = tex2D(_MainTex, i.uv).rgb;
                float band = smoothstep(.22, .28, dot(normalize(i.normal), normalize(float3(-.55,.78,-.3))));
                float3 day = pigment * lerp(float3(.82,.73,.79), float3(1,.97,.93), band);
                float3 night = pigment * lerp(float3(.52,.36,.58), float3(.79,.60,.82), band);
                // Carry the mesa haze through the dark ink as well as the porcelain.
                day = lerp(day, float3(.86,.55,.59), .34);
                night = lerp(night, float3(.38,.16,.45), .33);
                return fixed4(lerp(day, night, _StartMenuNightBlend), 1);
            }
            ENDCG
        }
    }
}
