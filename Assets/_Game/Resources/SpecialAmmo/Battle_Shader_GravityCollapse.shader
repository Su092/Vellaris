Shader "Battle/Gravity Collapse"
{
    Properties { [PerRendererData] _CollapsePhase ("Collapse phase", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent+75" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        // Unity shares the named grab between simultaneous collapses in the same camera frame.
        GrabPass { "_GravityCollapseScene" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _GravityCollapseScene;
            float _CollapsePhase, _GameFxFade;
            struct Output { float4 pos : SV_POSITION; float2 local : TEXCOORD0; float4 screen : TEXCOORD1; float2 halfSpan : TEXCOORD2; };
            Output vert(appdata_base v)
            {
                Output o;
                float4 center = mul(UNITY_MATRIX_MV, float4(0,0,0,1));
                float diameter = length(unity_ObjectToWorld._m00_m10_m20);
                center.xy += v.vertex.xy * diameter;
                o.pos = mul(UNITY_MATRIX_P,center);
                o.local = v.vertex.xy * 2;
                o.screen = ComputeGrabScreenPos(o.pos);
                o.halfSpan = .25 * diameter * float2(UNITY_MATRIX_P._m00, abs(UNITY_MATRIX_P._m11));
                #if UNITY_UV_STARTS_AT_TOP
                    o.halfSpan.y *= -1;
                #endif
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                float phase = saturate(_CollapsePhase);
                float r = length(i.local);
                clip(1 - r);
                float pulse = sin(phase * UNITY_PI);
                float mask = 1 - smoothstep(.28, 1, r);
                float2 whirl = float2(-i.local.y, i.local.x);
                float2 bend = (i.local * .34 + whirl * .29) * pulse * mask;
                float2 uv = (i.screen.xy + bend * i.halfSpan) / i.screen.w;
                half3 scene = tex2D(_GravityCollapseScene, saturate(uv)).rgb;
                return half4(scene, (1-_GameFxFade)*smoothstep(0,.22,pulse)*mask);
            }
            ENDCG
        }
    }
}
