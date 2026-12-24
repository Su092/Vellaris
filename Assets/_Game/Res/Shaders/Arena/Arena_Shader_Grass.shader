Shader "S/Outdoor/Grass Cards"
{
    Properties
    {
        _Night ("Night blend",Range(0,1))=0
        _WindStrength ("Tip travel (metres)",Range(0,.1))=.08
        _BrushStrength ("Player bend (metres)",Range(0,.2))=.2
        [NoScaleOffset] _Map08Sun ("Baked canopy transmission", 2D) = "white" {}
        [HideInInspector] _Map08SunProjection ("Sun slope and inverse span", Vector) = (0,0,0,0)
        _WindSpeed ("Wind speed",Float)=1.65
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma shader_feature_local _CORAL_MEADOW
            #ifdef _CORAL_MEADOW
            #include "Arena_Shader_Map08Sun.cginc"
            #else
            #include "Arena_Shader_Palette.cginc"
            #endif
            float _WindStrength,_WindSpeed,_BrushStrength;
            float4 _BrushPoints[24], _BrushBounds;
            float _BrushCount;
            struct Input { float4 pos:POSITION; float2 uv:TEXCOORD0; float4 wind:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 pos:SV_POSITION; float3 groundPoint:TEXCOORD0; float3 groundNormal:TEXCOORD1; float height:TEXCOORD2; };

            float2 PlayerBrush(float3 root, float3 right, float x)
            {
                // Only grass along the recent path needs to evaluate the individual contacts.
                UNITY_BRANCH
                if (_BrushCount < .5 || any(root.xz < _BrushBounds.xy) || any(root.xz > _BrushBounds.zw))
                    return 0;
                float2 bend = 0;
                [loop] for (int i = 0; i < (int)_BrushCount; ++i)
                {
                    float3 delta = root - _BrushPoints[i].xyz;
                    float falloff = saturate(1 - dot(delta,delta));
                    float side = dot(delta.xz,right.xz) + x * .65;
                    bend += float2(side * 2.2, .6) * falloff * falloff * _BrushPoints[i].w;
                }
                return float2(clamp(bend.x,-1,1), -.6 * saturate(bend.y)) * _BrushStrength;
            }

            Varyings vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 root=unity_ObjectToWorld._m03_m13_m23;
                float scale=length(unity_ObjectToWorld._m00_m10_m20);
                float3 toEye=_WorldSpaceCameraPos-root;
                float3 facing=unity_OrthoParams.w>.5 || dot(toEye,toEye)<1e-6 ? UNITY_MATRIX_V[2].xyz : normalize(toEye);
                float3 right=cross(float3(0,1,0),facing);
                right=dot(right,right)<1e-6 ? UNITY_MATRIX_V[0].xyz : normalize(right);
                float3 up=normalize(cross(facing,right));
                float phase=dot(root.xz,float2(.73,.41))-_Time.y*_WindSpeed;
                float wind=(sin(phase)+.24*sin(phase*1.73+root.x)) * _WindStrength * v.wind.r;
                float x=(v.uv.x-.5)*.72;
                float2 brush=PlayerBrush(root,right,x)*v.wind.r;
                float3 world=root+scale*(right*(x+wind+brush.x)+up*(v.uv.y*.54+brush.y));
                Varyings o;
                o.pos=UnityWorldToClipPos(world);
                // Matrix Y carries the interpolated terrain normal; the billboard still faces the camera.
                o.groundNormal=normalize(unity_ObjectToWorld._m01_m11_m21);
                float2 offset=world.xz-root.xz;
                float surfaceY=root.y+.012-dot(o.groundNormal.xz,offset)/max(.01,o.groundNormal.y);
                o.groundPoint=float3(world.x,surfaceY,world.z);
                o.height=v.uv.y;
                return o;
            }

            half4 frag(Varyings i):SV_Target
            {
                float tipAccent=.85*smoothstep(.08,.72,i.height);
                #ifdef _CORAL_MEADOW
                return OutputColour(Map08Floor(i.groundPoint,i.groundNormal,tipAccent));
                #else
                return OutputColour(GroundSurfaceColour(i.groundPoint,i.groundNormal,tipAccent));
                #endif
            }
            ENDCG
        }
    }
}
