Shader "S/Outdoor/Frontier Ground"
{
    Properties
    {
        _Snow ("Snow", Float) = 0
        [HideInInspector] _SnowCover ("Tracks", 2D) = "black" {}
        [HideInInspector] _SnowMap ("World XZ to UV", Vector) = (0,0,0,0)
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
            #include "Arena_Shader_FrontierPalette.cginc"
            float4 _PlayCircle, _SnowMap;
            sampler2D _SnowCover;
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

            // Four bilinear samples reconstruct a 4x4 cubic B-spline for
            // a smooth surface. Reuse the weights at integer offsets for the two rim samples.
            float SnowDepth(float4 taps, float2 blend)
            {
                float lo=lerp(tex2Dlod(_SnowCover,float4(taps.xy,0,0)).r,
                              tex2Dlod(_SnowCover,float4(taps.zy,0,0)).r,blend.x);
                float hi=lerp(tex2Dlod(_SnowCover,float4(taps.xw,0,0)).r,
                              tex2Dlod(_SnowCover,float4(taps.zw,0,0)).r,blend.x);
                return lerp(lo,hi,blend.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p=i.world.xz;
                FrontierColours c=FrontierPalette();
                float3 ground=c.floorTint;
                UNITY_BRANCH if (_Snow<.5)
                    ground *= lerp(.927,1.,LightBand(i.normal,.75));
                float2 pivot;
                float cover=GroundShadowCoverage(i.world,pivot);
                float shade=RadialTint(pivot,_ArenaShadowRadii);
                ground=lerp(ground,lerp(c.rock,c.floorTint,.34*shade),cover*.82);
                UNITY_BRANCH if (_Snow>.5 && _SnowMap.w>0.)
                {
                    float2 uv=p*_SnowMap.z+_SnowMap.xy;
                    float texel=_SnowMap.w;
                    float2 cell=uv/texel-.5;
                    float2 f=frac(cell), a=1.-f;
                    float2 w0=a*a*a/6., w3=f*f*f/6.;
                    float2 blend=(1.+3.*f+3.*f*f-2.*f*f*f)/6.;
                    float2 centre=floor(cell)+.5;
                    float4 taps=float4(centre-w0/(1.-blend),centre+1.+w3/blend)*texel;
                    float depth=SnowDepth(taps,blend);
                    // Skip rim samples on untouched snow and fade their contribution at the edge.
                    UNITY_BRANCH if (depth>0.)
                    {
                        float slope=SnowDepth(taps+texel,blend)-SnowDepth(taps-texel,blend);
                        float rim=4.*depth*(1.-depth);
                        float3 trough=ground*float3(.52,.64,.77);
                        ground=lerp(ground,trough,smoothstep(.15,.82,depth));
                        ground+=(.056*rim+.15*slope*smoothstep(0.,.06,depth))*float3(.86,.93,1.);
                    }
                }
                float offset = length(i.world.xz - _PlayCircle.xy) - _PlayCircle.z;
                float pixel = max(.001, fwidth(offset));
                // A 16 cm stripe on the ground, with subpixel coverage for the overview.
                float halfWidth = max(.08, min(.5 * pixel, .25));
                float coverage = saturate((halfWidth + .5 * pixel - abs(offset)) / pixel);
                coverage = min(coverage, 2 * halfWidth / pixel) * step(.001, _PlayCircle.z);
                return OutputColour(lerp(ground, lerp(c.rock,c.floorTint,.36), coverage));
            }
            ENDCG
        }
    }
}
