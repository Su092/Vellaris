Shader "S/Outdoor/Vermilion Ground"
{
    Properties
    {
        _DayBrightness ("Day ground brightness", Range(0.75,1)) = 0.935
        _Night ("Night blend", Range(0,1)) = 0
        [HideInInspector] _PlayCircle ("Play area centre XZ and radius", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma target 3.0
            #pragma fragment frag
            float _DayBrightness;
            #define ARENA_GROUND_DAY_SCALE _DayBrightness
            #include "Arena_Shader_Palette.cginc"
            float4 _PlayCircle;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; };
            struct Varyings { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };

            Varyings vert(Vertex v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.world = mul(unity_ObjectToWorld,v.pos).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 ground = GroundSurfaceColour(i.world,i.normal,0);
                // Keep the scattered leaves on the shared terrain shading.
                float2 p = i.world.xz;
                float2 tile = p*.72;
                float3 hash = frac(float3(floor(tile).xyx) * float3(.1031,.1030,.0973));
                hash += dot(hash, hash.yxz+33.33);
                hash = frac((hash.xxy+hash.yxx)*hash.zyx);
                float2 q = frac(tile)-.21-.58*hash.xy;
                float a = atan2(q.y,q.x)+hash.y*6.28;
                float radius = (.052+.038*hash.x)*(.57+.48*pow(abs(cos(a*3.5)),5));
                float aa = max(.001,length(fwidth(p))*.38);
                float leaf = smoothstep(-aa,aa,radius-length(q))*step(.73,hash.z);
                leaf *= 1-smoothstep(.045,.13,aa);
                ground = lerp(ground,ObstacleColour(RadialTint(p,_ArenaShadowRadii),1),leaf);
                float offset = length(i.world.xz - _PlayCircle.xy) - _PlayCircle.z;
                float pixel = max(.001, fwidth(offset));
                // A 16 cm stripe on the ground, with subpixel coverage for the overview.
                float halfWidth = max(.08, min(.5 * pixel, .25));
                float coverage = saturate((halfWidth + .5 * pixel - abs(offset)) / pixel);
                coverage = min(coverage, 2 * halfWidth / pixel) * step(.001, _PlayCircle.z);
                return OutputColour(lerp(ground, float3(.56,.56,.56), coverage));
            }
            ENDCG
        }
    }
}
