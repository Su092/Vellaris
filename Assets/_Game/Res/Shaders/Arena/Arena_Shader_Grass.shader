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
            float4 _GustA[35], _GustB[35], _GustShape[35], _GustBounds;
            float _GustCount;

            // Impulse response of a damped blade, with a smaller reverse swing and a soft stop.
            float spring(float age)
            {
                float t = saturate(age/.56);
                return sin(t*9.6)*(1-t)*(1-t)*1.44;
            }

            float2 Gust(float3 root, float3 right, float x, float scale)
            {
                UNITY_BRANCH
                if (_GustCount < .5 || any(root.xz < _GustBounds.xy) || any(root.xz > _GustBounds.zw))
                    return 0;
                float2 response = 0;
                [loop] for (int i=0; i<(int)_GustCount; ++i)
                {
                    float4 a=_GustA[i], b=_GustB[i], shape=_GustShape[i];
                    float radius=shape.x;
                    float2 span=b.xz-a.xz;
                    float f=saturate(dot(root.xz-a.xz,span)/max(.00001,dot(span,span)));
                    float3 delta=root-lerp(a.xyz,b.xyz,f);
                    float d2=dot(delta.xz,delta.xz);
                    if (d2 >= radius*radius) continue;
                    float d=sqrt(d2)/radius;
                    float age=lerp(a.w,b.w,f);
                    float force;
                    float2 outward=delta.xz*rsqrt(max(.0036,d2));
                    if (shape.z < .5)
                    {
                        // A low pass parts the grass and carries it forward. High shots miss the canopy.
                        float gap=abs(delta.y+.28*scale);
                        float proximity=1-smoothstep(.08,.36*scale+.49*radius,gap);
                        float2 along=span*rsqrt(max(.00001,dot(span,span)));
                        outward=.78*outward+.53*along;
                        force=spring(age+.022)*proximity*(1-smoothstep(.12,1,d));
                    }
                    else
                    {
                        float contact=1-smoothstep(.33*radius+.18,.84*radius+.29,abs(delta.y));
                        if (shape.z < 1.5)
                        {
                            // An expanding front arrives later at distant roots. No instantaneous whole-disk flattening.
                            float arrived=age-shape.w*(1-sqrt(max(0,1-d)));
                            if (arrived <= 0) continue;
                            force=spring(arrived)*contact*(1-smoothstep(.52,1,d));
                        }
                        else
                        {
                            force=(1-smoothstep(.0,.31,age))*contact*(1-smoothstep(.24,1,d));
                        }
                    }
                    float signedForce=force*shape.y;
                    float lean=dot(outward,right.xz)+.29*x;
                    response.x+=lean*signedForce;
                    response.y+=abs(shape.y)*force*(.78+.22*abs(lean));
                }
                return float2(.35*clamp(response.x,-1,1),-.335*clamp(response.y,-.21,1));
            }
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
                float2 brush=PlayerBrush(root,right,x);
                brush+=Gust(root,right,x,scale);
                brush=clamp(brush,float2(-.41,-.39),float2(.41,.10))*v.wind.r;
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
