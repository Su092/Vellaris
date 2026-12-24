Shader "Battle/Dash Dust"
{
    Properties { [HideInInspector] _Night ("Night blend", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "../../Res/Shaders/Arena/Arena_Shader_Palette.cginc"
            float _GameFxFade;
            struct Input
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float3 contact : TEXCOORD1;
                float3 groundNormal : NORMAL;
                float4 settings : COLOR;
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 contact : TEXCOORD1;
                float3 groundNormal : TEXCOORD2;
                float3 seedAgeAlpha : TEXCOORD3;
            };
            Output vert(Input v)
            {
                Output o;
                float3 view = UnityObjectToViewPos(v.vertex);
                float fade = smoothstep(.32, 1.05, -view.z);
                view.xy += v.uv * v.settings.x * float2(1.23, .93);
                o.pos = mul(UNITY_MATRIX_P, float4(view, 1));
                o.uv = v.uv;
                o.contact = v.contact;
                o.groundNormal = v.groundNormal;
                o.seedAgeAlpha = float3(v.settings.yz, v.settings.w * fade);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                float seed = i.seedAgeAlpha.x;
                float age = i.seedAgeAlpha.y;
                float2 p = i.uv;
                p.x += (seed - .5) * p.y * .38;
                // Overlapping soft lobes break up the edge as each puff disperses.
                float2 a = p + float2(.35, .08);
                float2 b = p - float2(.32, .02);
                float2 c = p - float2(.22 * (seed - .5), .19 + .08 * age);
                float d = min(dot(a,a) * 3.5, min(dot(b,b) * 3.9, dot(c,c) * 2.6));
                float mask = (1 - smoothstep(.30 - .25 * age, 1.18, d)) * smoothstep(-.75, -.18, p.y);
                float3 soil = GroundSurfaceColour(i.contact, i.groundNormal, 0);
                float scatter = .28 + .19 * smoothstep(-.4,.5,p.y) + .075 * seed;
                half4 col = OutputColour(lerp(soil, float3(1,1,1), scatter));
                col.a = mask * i.seedAgeAlpha.z * (1 - _GameFxFade);
                return col;
            }
            ENDCG
        }
    }
}
