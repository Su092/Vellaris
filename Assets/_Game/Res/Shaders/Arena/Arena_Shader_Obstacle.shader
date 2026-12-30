Shader "S/Outdoor/Procedural Obstacle"
{
    Properties
    {
        _NearRadius ("Pink radius (metres)", Float) = 8
        _FarRadius ("Midtone radius (metres)", Float) = 36
        [HideInInspector] _ArenaMotion ("Motion phase and enable", Vector) = (0,0,0,0)
        _Night ("Night blend", Range(0,1)) = 0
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
            #include "Arena_Shader_Palette.cginc"
            #define ARENA_CLASSIC
            #include "Arena_Shader_PropMotion.cginc"
            float _NearRadius, _FarRadius;
            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float4 motion : TEXCOORD2;
                float2 response : TEXCOORD3;
            };
            struct Varyings { float4 pos : SV_POSITION; float tint : TEXCOORD0; float3 normal : TEXCOORD1; };

            Varyings vert(Vertex v)
            {
                v.pos.xyz += ArenaPropOffset(v.motion, v.response);
                Varyings o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.tint = RadialTint(unity_ObjectToWorld._m03_m23,float2(_NearRadius,_FarRadius));
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return OutputColour(ObstacleColour(i.tint,LightBand(i.normal,.24)));
            }
            ENDCG
        }
    }
}
