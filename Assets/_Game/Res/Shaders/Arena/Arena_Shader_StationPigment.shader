Shader "S/Outdoor/Station Pigment"
{
    Properties { _MainTex ("Palette", 2D) = "white" {} 
         [PerRendererData] _Signal ("Shop indicator", Float) = 0
         _Color ("Pigment", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Arena_Shader_Palette.cginc"

            sampler2D _MainTex;
            float4 _Color;
            float _ArenaNightBlend, _Signal;
            struct Varyings { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.uv = v.texcoord.xy;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 pigment = tex2D(_MainTex,i.uv).rgb * _Color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = LinearToGammaSpace(pigment);
                #endif
                float3 light = lerp(float3(1,.975,.95), float3(.86,.81,.95), _ArenaNightBlend);
                float3 shade = lerp(float3(.83,.73,.79), float3(.59,.52,.71), _ArenaNightBlend);
                shade += float3(-.05,.05,-.09) * _ArenaGreenBlend;
                light += float3(-.025,.01,-.065) * _ArenaGreenBlend;
                float3 paint = pigment * lerp(shade, light, LightBand(i.normal, .23));
                // The four indicators occupy cell (2,0) in the eight-column atlas.
                float2 cell = floor(i.uv * 8.0);
                float mask = (cell.x == 2.0 && cell.y == 0.0) ? 1.0 : 0.0;
                float t = saturate(_Signal);
                float3 signal = lerp(paint, float3(.88,.32,.76), t);
                signal += float3(.27,.42,.24) * (4.0*t*(1.0-t) + max(0.0, _Signal-1.0));
                return OutputColour(lerp(paint, signal, mask));
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
