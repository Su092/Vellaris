Shader "S/Outdoor/Map08 Props" {
    Properties {
        _NearRadius ("Near distance",Float) = 19
        _FarRadius ("Haze distance",Float) = 79
        [HideInInspector] _ArenaMotion ("Motion phase and enable", Vector) = (0,0,0,0)
        _Night ("Night blend",Range(0,1)) = 0
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        Pass {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "Arena_Shader_Map08Palette.cginc"
            #define ARENA_GROVE
            #include "Arena_Shader_PropMotion.cginc"
            float _NearRadius,_FarRadius;
            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 motion : TEXCOORD2;
                float2 response : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolator {float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float3 uvFog:TEXCOORD1;};
            Interpolator vert(Vertex v){
                UNITY_SETUP_INSTANCE_ID(v);
                v.pos.xyz += ArenaPropOffset(v.motion, v.response);
                Interpolator o;
                o.pos=UnityObjectToClipPos(v.pos);
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.uvFog=float3(v.uv,RadialTint(mul(unity_ObjectToWorld,v.pos).xz,float2(_NearRadius,_FarRadius)));
                return o;
            }
            half4 frag(Interpolator i):SV_Target {
                GroveColors c=CoralPalette();
                float2 tile=floor(i.uvFog.xy*8);
                float slot=tile.x+tile.y*8;
                float3 pigment=c.stem;
                if(tile.y==1 || tile.y==4) pigment=c.cap;
                if(tile.y==2) pigment=c.gill;
                if(tile.y==3) pigment=lerp(c.stem,c.mist,.15+.048*tile.x);
                float shade=LightBand(i.normal,.42);
                pigment*=lerp(.864,1.,shade)*(.874+.036*tile.x);
                float3 farTint=lerp(c.stem,c.mist,.82);
                return OutputColour(lerp(pigment,farTint,i.uvFog.z*.92));
            }
            ENDCG
        }
    }
}