Shader "S/Outdoor/Vermilion"
{
    Properties
    {
        _NearRadius ("Near distance", Float) = 8
        _FarRadius ("Haze distance", Float) = 36
        [HideInInspector] _ArenaMotion ("Motion phase and enable", Vector) = (0,0,0,0)
        _Night ("Night blend", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.0
            #include "Arena_Shader_Palette.cginc"
            #define ARENA_MAPLE
            #include "Arena_Shader_PropMotion.cginc"
            float _NearRadius, _FarRadius;
            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 surface : TEXCOORD1;
                float4 motion : TEXCOORD2;
                float2 response : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float2 tintAndStone : TEXCOORD1;
                float2 worldXZ : TEXCOORD2;
            };
            Varyings vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v.pos.xyz += ArenaPropOffset(v.motion, v.response);
                Varyings o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.normal = UnityObjectToWorldNormal(v.normal);
                float tint = RadialTint(unity_ObjectToWorld._m03_m23,float2(_NearRadius,_FarRadius));
                // UV1 only selects the palette. Both surfaces follow the standard arena light bands.
                o.tintAndStone = float2(tint,step(.5,v.surface.x));
                o.worldXZ = mul(unity_ObjectToWorld,v.pos).xz;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 red = ObstacleColour(i.tintAndStone.x,LightBand(i.normal,.24));
                float3 ivory = GroundColour(LightBand(i.normal,.75),i.worldXZ);
                return OutputColour(lerp(red,ivory,i.tintAndStone.y));
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
