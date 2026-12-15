Shader "S/Battle/Horn Echo Contact"
{
    Properties { [PerRendererData] _Phase ("Echo phase", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off Offset -1,-1
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float _GameFxFade;
            #include "UnityCG.cginc"
            float _Phase;
            float ring(float r,float centre,float aa)
            {
                return 1-smoothstep(.014,.014+aa,abs(r-centre));
            }
            half4 frag(v2f_img i) : SV_Target
            {
                float2 p=i.uv*2-1;
                float r=length(p);
                float a=atan2(p.y,p.x+.000001);
                float t=saturate(_Phase);
                float aa=clamp(fwidth(r),.009,.065);
                float front=.14+.82*(1-(1-t)*(1-t));
                float leading=ring(r,front,aa)*smoothstep(-.86,-.24,cos(3*a+1.4*t));
                float echo=ring(r,front*.70,aa)*smoothstep(-.77,-.16,cos(4*a-2*t+.6));
                float flecks=pow(saturate(cos(8*a+.8*sin(3*a))),18)
                            * (1-smoothstep(.015,.06,abs(r-.89*front)));
                float glow=exp(-r*r/(.007+.024*t))*(1-t);
                float petals=pow(saturate(cos(5*a+3*t)),9)*exp(-12*abs(r-.44*front));
                float fineEcho=ring(r,.44*front,aa)*smoothstep(-.38,.4,cos(3*a-4*t));
                float strength=saturate(.93*leading+.68*echo+.42*fineEcho+flecks+glow+.45*petals)
                              *(1-smoothstep(.45,1,t));
                return half4(lerp(half3(.52,.82,.71),half3(1,.97,.85),saturate(glow+flecks+leading)),strength * (1 - _GameFxFade));
            }
            ENDCG
        }
    }
}
