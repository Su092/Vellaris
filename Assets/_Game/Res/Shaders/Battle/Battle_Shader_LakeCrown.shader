Shader "Battle/Lake Crown"
{
    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back
            ZWrite On
            Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "../Arena/Arena_Shader_Palette.cginc"
            float _GameFxFade, _ArenaNightBlend;
            struct Output
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 view : TEXCOORD1;
                float2 lipCrease : TEXCOORD2;
            };
            Output vert(appdata_full v)
            {
                Output o;
                // Expand both faces of the raised lip, leaving the footprint fixed.
                float raised = smoothstep(.045,.16,v.vertex.y);
                float crease = saturate(v.texcoord1.x);
                float lip = raised * (1 - smoothstep(.015,.16,crease));
                v.vertex.xyz += v.normal * (.012 * lip);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.view = WorldSpaceViewDir(v.vertex);
                o.lipCrease = float2(lip * smoothstep(-.42,.86,v.normal.y), crease);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                // Match the character's warm porcelain and lavender shadow bands.
                float3 n = normalize(i.normal);
                float3 light = lerp(float3(1,.98,.97), float3(.89,.86,.99), _ArenaNightBlend);
                float3 shade = lerp(float3(.79,.72,.79), float3(.55,.51,.68), _ArenaNightBlend);
                light += float3(-.02,.02,-.09) * _ArenaGreenBlend;
                shade += float3(-.06,.07,-.13) * _ArenaGreenBlend;
                float porcelain = lerp(.99,.50,.17) * lerp(1,.90,_ArenaNightBlend);
                float lit = LightBand(n,.23);
                float3 glaze = porcelain * lerp(shade,light,.12 + .88 * lit);
                float hollow = smoothstep(.10,.82,i.lipCrease.y);
                glaze = lerp(glaze,porcelain * shade * .92,hollow * .62);
                float lip = smoothstep(.06,.52,i.lipCrease.x);
                float glint = smoothstep(.89,.99,dot(n,normalize(normalize(i.view)+normalize(_WorldSpaceLightPos0.xyz))));
                glaze = lerp(glaze,light,saturate(.80 * lip + .26 * glint));
                if (_GameFxFade > 0)
                    clip(frac(52.982 * frac(dot(i.pos.xy,float2(.06711056,.00583715)))) - _GameFxFade);
                return OutputColour(glaze);
            }
            ENDCG
        }
    }
}
