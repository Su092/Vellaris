Shader "S/Outdoor/Map08 Ground" {
    Properties {
        _Night ("Night blend", Range(0,1)) = 0
        [NoScaleOffset] _Map08Sun ("Baked canopy transmission", 2D) = "white" {}
        [HideInInspector] _Map08SunProjection ("Sun slope and inverse span", Vector) = (0,0,0,0)
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        Pass {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Arena_Shader_Map08Sun.cginc"
            struct Varyings {float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1;};
            Varyings vert(float4 pos:POSITION,float3 normal:NORMAL){
                Varyings o; o.pos=UnityObjectToClipPos(pos);
                o.normal=UnityObjectToWorldNormal(normal); o.world=mul(unity_ObjectToWorld,pos).xyz; return o;
            }
            half4 frag(Varyings i):SV_Target {
                return OutputColour(Map08Floor(i.world,i.normal,0));
            }
            ENDCG
        }
    }
}