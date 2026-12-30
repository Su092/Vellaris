Shader "S/Outdoor/Frontier Props"
{
    Properties
    {
        _MainTex ("Palette", 2D) = "white" {}
        _Snow ("Snow", Float) = 0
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
            #include "Arena_Shader_FrontierPalette.cginc"
            #define ARENA_FRONTIER
            #include "Arena_Shader_PropMotion.cginc"
            float _NearRadius, _FarRadius;
            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 surface : TEXCOORD0;
                float4 motion : TEXCOORD2;
                float2 response : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 uvTint : TEXCOORD1;
            };
            Varyings vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v.pos.xyz += ArenaPropOffset(v.motion, v.response);
                Varyings o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.normal = UnityObjectToWorldNormal(v.normal);
                float tint = RadialTint(unity_ObjectToWorld._m03_m23,float2(_NearRadius,_FarRadius));
                o.uvTint = float3(v.surface,tint);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // Existing palette UVs are constant within a slot. Use the slot as a material ID.
                float2 tile = floor(i.uvTint.xy*8.);
                float slot = tile.y*8.+tile.x;
                FrontierColours c=FrontierPalette();
                float3 pigment=c.rock;
                if (_Snow>.5)
                {
                    if (slot>=8 && slot<16) pigment=c.accent;
                    if ((slot>=24 && slot<32) || (slot>=40 && slot<=42)) pigment=c.accent;
                }
                else
                {
                    if (slot>=16) pigment=c.accent;
                    if ((slot>=23 && slot<=31) || slot>=40) pigment=c.floorTint;
                }
                // Stronger top/side separation keeps snow caps and mesa silhouettes readable.
                float band=LightBand(i.normal,.42);
                float3 tint=pigment*lerp(.775,1.,band);
                return OutputColour(lerp(tint,c.floorTint,i.uvTint.z*.46));
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
