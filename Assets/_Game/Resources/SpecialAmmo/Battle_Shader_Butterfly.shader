Shader "Battle/Butterfly"
{
    Properties
    {
        _MainTex ("Glaze atlas", 2D) = "white" {}
        _Wing ("Angle, wing growth (1..2), opacity, bank", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Back
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Wing;
            float _GameFxFade;
            struct V { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; fixed4 tag:COLOR; };
            struct F { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 normal:TEXCOORD1; float2 mark:TEXCOORD2; };
            float2 rotatePair(float2 p,float angle)
            {
                float s,c; sincos(angle,s,c);
                return float2(c*p.x-s*p.y,s*p.x+c*p.y);
            }
            F vert(V v)
            {
                F o;
                float3 p=v.vertex.xyz, n=v.normal;
                float side=v.tag.g*2-1;
                float wing=v.tag.r;
                if (_Wing.y < .5)
                {
                    float k=_Wing.x * wing * (v.tag.b*2-1) * lerp(.8,1.0,v.tag.g);
                    p.xy=rotatePair(p.xy+float2(.77,.10),k)-float2(.77,.10);
                    n.xy=rotatePair(n.xy,k);
                    o.mark=float2(wing,saturate((p.x+.8)*.62));
                    p=float3(p.z,p.y,-p.x);
                    n=float3(n.z,n.y,-n.x);
                }
                else
                {
                    float k=-side * wing * _Wing.x;
                    o.mark=float2(wing,abs(p.x));
                    // Grow both petals from their hinges. The exposed jade seed contracts as they open.
                    float growth=saturate(_Wing.y-1);
                    float3 pivot=float3(side*.065,0,.035);
                    float3 body=float3(0,-.06,.09);
                    p=lerp(body+(p-body)*lerp(2.45,1.0,growth),pivot+(p-pivot)*growth,wing);
                    p.xz=rotatePair(p.xz-float2(side*.065,.035),k)+float2(side*.065,.035);
                    n.xz=rotatePair(n.xz,k);
                    p.yz=rotatePair(p.yz,.84);
                    n.yz=rotatePair(n.yz,.84);
                }
                p.xy=rotatePair(p.xy,_Wing.w);
                n.xy=rotatePair(n.xy,_Wing.w);
                o.pos=UnityObjectToClipPos(float4(p,1));
                o.normal=UnityObjectToWorldNormal(n);
                o.uv=v.uv;
                return o;
            }
            fixed4 frag(F i):SV_Target
            {
                float3 n=normalize(i.normal);
                float3 pigment=tex2D(_MainTex,i.uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment=LinearToGammaSpace(pigment);
                #endif
                float3 tip=lerp(float3(1,.965,.84),float3(1,.57,.55),smoothstep(.68,1.01,i.mark.y));
                float3 baseColor=lerp(float3(.38,.74,.55),tip,i.mark.x);
                float3 color=lerp(baseColor,pigment,.40);
                float lit=smoothstep(-.16,.1,dot(n,normalize(float3(-.36,.82,-.42))));
                color*=lerp(float3(.79,.70,.82),float3(1.04,1.03,1.03),lit);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color=GammaToLinearSpace(color);
                #endif
                return fixed4(color,_Wing.z*(1-_GameFxFade));
            }
            ENDCG
        }
    }
}
