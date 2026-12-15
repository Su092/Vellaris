Shader "S/Battle/Resonant Beam"
{
    SubShader
    {
        Tags { "Queue"="Geometry+11" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float _GameFxFade;
            #include "UnityCG.cginc"
            struct Varyings { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; float3 view : TEXCOORD1; };
            Varyings vert(appdata_base v)
            {
                float z = saturate(v.vertex.z);
                float lengthWS = length(unity_ObjectToWorld._m02_m12_m22);
                float s = z * clamp(lengthWS, 1, 22);
                float t = _Time.y;
                float envelope = 4*z*(1-z) * saturate(lengthWS);
                float2 wobble = float2(sin(2.13*s-11*t)+.47*sin(4.31*s+18.7*t+.4),
                                       sin(1.71*s+13.3*t+1.8)+.42*sin(3.57*s-21.1*t));
                v.vertex.xy += wobble * (2.8 * envelope);
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                float3 view = WorldSpaceViewDir(v.vertex);
                float3 axis = normalize(unity_ObjectToWorld._m02_m12_m22);
                o.view = view - axis * dot(view,axis);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // Screen-door fade retains the opaque depth pass and shared character materials.
                if (_GameFxFade > 0)
                    clip(frac(52.982 * frac(dot(i.pos.xy, float2(.06711056, .00583715)))) - _GameFxFade);
                half facing = abs(dot(normalize(i.normal),(i.view * rsqrt(max(dot(i.view,i.view),1e-8)))));
                half3 glaze = lerp(half3(.69,.85,.77),half3(1,.98,.87),smoothstep(.08,.64,facing));
                #ifndef UNITY_COLORSPACE_GAMMA
                    glaze = GammaToLinearSpace(glaze);
                #endif
                return half4(glaze,1);
            }
            ENDCG
        }
    }
}
