Shader "Battle/Twin Leaf Glaze"
{
    Properties
    {
        [HideInInspector] _TavernLightBand ("Tavern key-light band", Range(0,1)) = 1
        _MainTex ("Glaze atlas", 2D) = "white" {}
        [PerRendererData] _LeafFlex ("Twist, bend, sweep, cup", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "../../Res/Shaders/Arena/Arena_Shader_Palette.cginc"
            #include "../../Res/Shaders/Arena/Arena_Shader_TavernLighting.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST, _LeafFlex;
            float _ArenaNightBlend, _TavernActive;
            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 world : TEXCOORD2;
            };

            Output vert(appdata_base v)
            {
                // Local +X is the porcelain stem. It rolls rigidly with the trail anchor.
                float u = saturate((.74 - v.vertex.x) / 1.80);
                float w = u*u*(3-2*u);
                float dw = -6*u*(1-u)/1.80;
                float s, c;
                sincos(_LeafFlex.x*w, s, c);
                float2x2 rot = float2x2(c,-s,s,c);
                float2 rotated = mul(rot, v.vertex.yz);
                float2 arc = float2(0,4*_LeafFlex.w);
                v.vertex.yz = rotated + w*(_LeafFlex.yz + (1-w)*arc);
                // Apply the inverse transpose of the varying twist/bend to preserve glaze shading.
                float2 slope = dw*(_LeafFlex.x*float2(-rotated.y, rotated.x) + _LeafFlex.yz + (1-2*w)*arc);
                float2 n = mul(rot,v.normal.yz);
                float3 normal = float3(v.normal.x-dot(n,slope), n);
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(normal);
                o.uv = TRANSFORM_TEX(v.texcoord,_MainTex);
                return o;
            }

            half4 frag(Output i) : SV_Target
            {
                float3 pigment = tex2D(_MainTex,i.uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = LinearToGammaSpace(pigment);
                #endif
                float3 n = normalize(i.normal);
                if (_TavernActive > .5)
                {
                    float3 shadow = lerp(float3(.80,.72,.80),float3(.59,.51,.70),_ArenaNightBlend);
                    float3 cream = lerp(float3(1,.975,.94),float3(.95,.86,.90),_ArenaNightBlend);
                    return OutputColour(pigment * lerp(shadow,cream,TavernLightBand(i.world,n)));
                }
                float porcelain = smoothstep(.60,.85,dot(pigment,float3(.2126,.7152,.0722)));
                pigment *= lerp(1,.90,porcelain*_ArenaNightBlend);
                float3 shade = lerp(float3(.79,.72,.79),float3(.55,.51,.68),_ArenaNightBlend);
                float3 light = lerp(float3(1,.98,.97),float3(.89,.86,.99),_ArenaNightBlend);
                shade += float3(-.06,.07,-.13)*_ArenaGreenBlend;
                light += float3(-.02,.02,-.09)*_ArenaGreenBlend;
                return OutputColour(pigment * lerp(shade,light,LightBand(n,.23)));
            }
            ENDCG
        }
    }
}
