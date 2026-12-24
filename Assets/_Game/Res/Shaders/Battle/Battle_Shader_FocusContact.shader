Shader "S/Battle/Resonant Contact"
{
    Properties
    {
        [PerRendererData] _FocusHit ("Focus hit", Float) = 0
        [PerRendererData] _Phase ("Pulse phase", Range(0,1)) = 0
        [PerRendererData] _RingInk ("Ring ink", Vector) = (.50,.77,.65,1)
        [PerRendererData] _CoreInk ("Core ink", Vector) = (1,.95,.82,1)
    }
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
            float _Phase, _FocusHit;
            half4 _RingInk, _CoreInk;
            half4 frag(v2f_img i) : SV_Target
            {
                float2 p = i.uv*2-1;
                float r = length(p);
                float t = saturate(_Phase);
                float wave = .16+.77*(1-(1-t)*(1-t));
                float aa = max(.014, fwidth(r));
                float angle = atan2(p.y,p.x+.000001);
                float arcs = smoothstep(-.72,-.2,cos(3*angle+2*t));
                float ring = (1-smoothstep(.018,.018+aa,abs(r-wave))) * arcs;
                float echo = (1-smoothstep(.011,.011+aa,abs(r-wave*.69))) * .5;
                float rays = pow(saturate(cos(7*angle+.7*sin(3*angle))),14)
                          * smoothstep(.12,.27,r) * (1-smoothstep(.30,.67,r+t*.24));
                float core = exp(-r*r*24)*(1-t);
                float alpha = saturate(ring*.87+echo+rays+core) * (1-smoothstep(.38,1,t));
                if (_FocusHit > .5)
                {
                    half3 jade = half3(.62,.82,.77);
                    half3 glaze = half3(1,.965,.875);
                    #ifndef UNITY_COLORSPACE_GAMMA
                        jade = GammaToLinearSpace(jade);
                        glaze = GammaToLinearSpace(glaze);
                    #endif
                    float heat = exp(-r*r*17);
                    float fire = saturate(.84*heat+.34*ring+.24*rays);
                    return half4(lerp(jade,glaze,heat),fire*(1-smoothstep(.48,1,t))*(1-_GameFxFade));
                }
                return half4(lerp(_RingInk.rgb,_CoreInk.rgb,saturate(core+rays+echo)),alpha * (1 - _GameFxFade));
            }
            ENDCG
        }
    }
}
