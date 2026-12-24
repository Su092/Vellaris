Shader "Hidden/Arena/SnowPrint"
{
    Properties { _MainTex ("Previous", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Blend One One
            BlendOp Max
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Out { float4 pos:SV_POSITION; float4 mark:TEXCOORD0; };
            Out vert(float4 p:POSITION,float4 mark:TEXCOORD0)
            {
                Out o;
                o.pos=float4(p.xy*2.-1.,.5,1.);
                #if UNITY_UV_STARTS_AT_TOP
                    o.pos.y=-o.pos.y;
                #endif
                o.mark=mark;
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float2 q=float2(i.mark.x,max(0.,abs(i.mark.y)-i.mark.w));
                float falloff=i.mark.w>0. ? smoothstep(.32,1.,length(q)) : smoothstep(.23,1.,dot(q,q));
                float depth=i.mark.z*(1.-falloff);
                // Only refresh the timer where the stamp actually touches the snow.
                return half4(depth,step(.5/255.,depth),0.,0.);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Refill;
            half4 frag(v2f_img i):SV_Target
            {
                float2 snow=tex2D(_MainTex,i.uv).rg;
                float remaining=max(0.,snow.g-_Refill);
                // Shallow and deep prints fade together over the final 30% of their lifetime.
                float fade=min(remaining,.3)/max(min(snow.g,.3),1./255.);
                return half4(snow.r*fade,remaining,0.,0.);
            }
            ENDCG
        }
    }
}
