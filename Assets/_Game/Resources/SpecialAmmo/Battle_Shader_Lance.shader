Shader "Battle/Lance"
{
    Properties
    {
        _Flash ("Contact, progress, defeated, wall", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _GameFxFade;
            float4 _Flash;
            struct V { float4 vertex:POSITION; };
            struct F { float4 pos:SV_POSITION; float3 local:TEXCOORD0; };
            F vert(V v)
            {
                F o;
                o.local=v.vertex.xyz;
                {
                    float4 p=mul(UNITY_MATRIX_MV,float4(0,0,0,1));
                    p.xy+=v.vertex.xz*length(unity_ObjectToWorld._m00_m10_m20);
                    o.pos=mul(UNITY_MATRIX_P,p);
                }
                return o;
            }

            fixed4 frag(F i):SV_Target
            {
                float3 c;
                float alpha;
                float3 ivory=float3(1,.974,.84);
                float3 jade=float3(.12,.63,.58);
                float3 gold=float3(1,.72,.24);
                {
                    // A cut diamond at the contact point. The two detached chips appear only on defeat.
                    float t=_Flash.y;
                    float2 uv=i.local.xz*2;
                    float2 a=abs(float2(.94*uv.x-.342*uv.y,.342*uv.x+.94*uv.y));
                    float d=a.x*1.25+a.y+5.8*a.x*a.y;
                    float core=1-smoothstep(.73,.83,d);
                    float2 chip=abs(a-float2(.36+.23*t,.42+.15*t));
                    float shards=(1-smoothstep(.105,.14,chip.x*1.6+chip.y))*_Flash.z;
                    alpha=max(core,shards)*(1-smoothstep(.27,1,t));
                    c=lerp(ivory,lerp(jade,gold,_Flash.z),smoothstep(.32,.72,d));
                    c=lerp(c,float3(.8,.93,.9),_Flash.w*.46);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    c=GammaToLinearSpace(c);
                #endif
                return fixed4(c,alpha*(1-_GameFxFade));
            }
            ENDCG
        }
    }
}
