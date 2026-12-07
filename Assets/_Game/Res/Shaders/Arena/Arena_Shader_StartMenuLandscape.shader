Shader "S/Arena/Start Menu Landscape"
{
    Properties
    {
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        _Color ("Tint", Color) = (1,1,1,1)
        _Tree ("Canopy shading", Range(0,1)) = 0
        _NightShade ("Night shadow", Color) = (0.38,0.11,0.43,1)
        _NightLight ("Night light", Color) = (0.61,0.23,0.6,1)
        _NightRamp ("Day green channel range", Vector) = (0.52,0.71,0,0)
        [HideInInspector] _GrassGusts ("Grass gusts", Float) = 0
        _WindSeconds ("Wind time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; float2 bend : TEXCOORD1; };
            struct Output { float4 position : SV_POSITION; fixed4 color : COLOR0; };
            fixed4 _Color, _NightShade, _NightLight;
            float4 _NightRamp;
            float _StartMenuNightBlend;
            float _Tree, _WindSeconds, _GrassGusts;
            Output vert(Input v)
            {
                Output o;
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                if (_GrassGusts > 0.5)
                {
                    // The second UV stores bend weights increasing from root to tip.
                    float wave = _WindSeconds * 0.78539816 - world.x * 0.65 + world.z * 0.28;
                    float gust = sin(wave) + 0.27 * sin(2.0 * wave + world.z * 0.5);
                    float sway = 0.8 + 2.1 * gust;
                    v.vertex.x += v.bend.x * sway;
                    v.vertex.y -= v.bend.x * 0.32 * sway;
                    v.vertex.z += v.bend.x * 0.35 * sin(3.0 * wave);
                }
                else
                {
                    float wave = _WindSeconds * 0.78539816 + world.z * 0.36 - world.x * 0.55;
                    v.vertex.x += v.bend.x * (0.62 * sin(wave) + 0.38 * sin(2.0 * wave + world.z));
                }
                o.position = UnityObjectToClipPos(v.vertex);
                float sun = dot(UnityObjectToWorldNormal(v.normal), normalize(float3(-0.55,0.78,-0.3)));
                float shade = lerp(0.943,1.025,smoothstep(0.20,0.33,sun));
                o.color = lerp(v.color, fixed4(shade,shade,shade,1), _Tree) * _Color;
                float tone = saturate((o.color.g - _NightRamp.x) / max(0.001, _NightRamp.y - _NightRamp.x));
                float3 night = lerp(_NightShade.rgb, _NightLight.rgb, tone);
                o.color.rgb = lerp(o.color.rgb, night, _StartMenuNightBlend);
                return o;
            }
            fixed4 frag(Output i) : SV_Target { return i.color; }
            ENDCG
        }
    }
}
