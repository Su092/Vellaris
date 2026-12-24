Shader "S/Battle/Horn Echo Contact"
{
    Properties
    {
        [PerRendererData] _Phase ("Echo phase", Range(0,1)) = 0
        [PerRendererData] _WallBreak ("Wall contact", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" }
        Cull Off ZWrite Off Offset -1,-1
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _GameFxFade, _Phase, _WallBreak;
            half4 frag(v2f_img i) : SV_Target
            {
                float2 p = i.uv*2-1;
                float r = length(p);
                float a = atan2(p.y,p.x+.000001);
                float t = saturate(_Phase);
                float aa = max(.006,.65*fwidth(r));
                float open = 1-(1-t)*(1-t);
                float edge = .13+.78*open;
                float arc = 1-smoothstep(.025-aa,.025+aa,abs(r-edge));
                float breakup = cos(3*a+1.35*t)+.35*sin(5*a-.8*t);
                float flash = (1-smoothstep(.055,.28,r))*(1-smoothstep(.02,.27,t));
                float alpha;
                if (_WallBreak>.5)
                {
                    // Fracture into short arcs on the contacted face. No hit flash.
                    float shards = smoothstep(-.32+.98*t,.16+.98*t,breakup+.22*sin(9*a));
                    alpha = arc*shards*(1-smoothstep(.26,1,t))*.78;
                    flash = 0;
                }
                else
                {
                    float broken = smoothstep(-.88+.57*t,-.42+.57*t,breakup);
                    alpha = saturate(flash + arc*broken*(1-smoothstep(.28,1,t)));
                }
                float glaze = saturate(.58+.4*breakup+flash);
                float3 color = lerp(float3(.61,.84,.79),float3(1,.975,.90),glaze);
                alpha *= lerp(.52,.78,glaze);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color,alpha*(1-_GameFxFade));
            }
            ENDCG
        }
    }
}
