Shader "Battle/Meteor Accents"
{
    Properties { _Meteor ("Mode and progress", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Meteor;
            float _GameFxFade;
            struct V { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct F { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float2 local:TEXCOORD1; };
            F vert(V v)
            {
                F o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv;
                o.local=v.vertex.xz*2;
                return o;
            }
            fixed4 frag(F i):SV_Target
            {
                float t=_Meteor.y;
                float3 cream=float3(1,.98,.79);
                float3 jade=float3(.16,.66,.56);
                float3 gold=float3(1,.72,.29);
                float3 c=cream;
                float alpha=1;
                float d=abs(i.uv.y*2-1);
                if (_Meteor.x<.5)
                {
                    float accent=smoothstep(.87,.99,cos(i.uv.x*25.13274));
                    float band=smoothstep(.03,.14,abs(frac(i.uv.x*4-t*.25)-.5));
                    float aa=max(fwidth(d),.04);
                    float w=.36+.16*t+.21*accent;
                    c=lerp(lerp(cream,gold,accent*.8),jade,smoothstep(w-aa,w+aa,d));
                    alpha=(1-smoothstep(1-aa,1+aa,d))*(.86+.14*t-.16*(1-band));
                }
                else if (_Meteor.x<1.5)
                {
                    float y=i.uv.x;
                    // Use the existing falling plume. The wake stretches and crests as descent accelerates.
                    float travel=6.283185*(1.7*y-2.8*t);
                    float ripple=sin(travel);
                    float run=.5+.5*cos(travel);
                    float width=(1-y*.90)*(.65+.28*run+.08*t);
                    float center=.26*y*ripple;
                    float x=abs(2*i.uv.y-1-center)/max(.03,width);
                    c=lerp(cream,lerp(gold,float3(.48,.87,.71),saturate(y*2)),smoothstep(.19+.18*run,.60+.17*run,x));
                    alpha=(1-smoothstep(.66,1.02,x))*(1-smoothstep(.21+.24*run,1,y))*smoothstep(0,.08,y);
                }
                else if (_Meteor.x<2.5)
                    c=lerp(cream,gold,smoothstep(.55,.93,length(i.local)));
                else
                {
                    float r=length(i.local);
                    alpha=(1-smoothstep(.8,1,r))*lerp(1,smoothstep(.42,.76,r),saturate(t*4))*(1-t)*.78;
                    c=lerp(cream,gold,smoothstep(.48,.82,r));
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
