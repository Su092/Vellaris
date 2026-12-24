Shader "Battle/Dew Bubble"
{
    Properties
    {
        _Style ("Film, ivory, jade", Float) = 0
        _DewFloor ("Ground normal and compression", Vector) = (0,1,0,0)
        _DewState ("Contact direction and compression", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+3" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float _Style, _GameFxFade;
            float4 _DewState, _DewFloor;
            struct V { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct F { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; float3 view : TEXCOORD1; };

            F vert(V v)
            {
                F o;
                if (_Style < .5)
                {
                    float3 axis = _DewState.xyz;
                    float k = _DewState.w;
                    float side = dot(v.vertex.xyz, axis);
                    float3 lateral = v.vertex.xyz - axis * side;
                    v.vertex.xyz += k * (.39 * lateral - axis * (side + max(side,0) * .65));
                    v.normal += axis * (k * dot(v.normal, axis) * 1.65);

                    // Flatten along the actual slope normal and spread the lower half.
                    // Keep combat contacts independent of this visual deformation.
                    float3 up = _DewFloor.xyz;
                    float press = _DewFloor.w;
                    float height = dot(up, v.vertex.xyz);
                    float3 plane = v.vertex.xyz - up * height;
                    float width = press * (.23 - .13 * height);
                    // Stretch from the foot on recoil so the lower edge stays planted.
                    float low = press >= 0 ? max(-1.026, height * .77 - .455)
                                           : height - .46 * (height + 1);
                    v.vertex.xyz += plane * width + up * ((low - height) * press);
                    v.normal += up * (press * (.63 * dot(up,v.normal) - .12));
                }
                if (_Style > .5)
                    v.vertex.xz *= 1 - .42 * v.normal.y;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal));
                o.view = -UnityObjectToViewPos(v.vertex.xyz);
                return o;
            }

            float fill(float d)
            {
                float w = max(.001, fwidth(d) * .55);
                return 1 - smoothstep(-w, w, d);
            }

            fixed4 frag(F i) : SV_Target
            {
                // Matte film: a constant contour and a lightly tinted transparent centre.
                float facing = saturate(dot(normalize(i.normal), normalize(i.view)));
                float edge = fill(facing - .265);
                float seam = fill(facing - .37);
                float3 jade = float3(.33,.71,.67);
                float3 color = lerp(float3(.79,.93,.90),jade,seam);
                color = lerp(color,float3(.93,.96,.84),edge);
                float alpha = max(.065 + .095 * (1 - facing), max(.46 * seam, .88 * edge));
                if (_Style > .5)
                {
                    color = _Style > 1.5 ? float3(.28,.82,.75) : float3(1,.946,.76);
                    alpha = .97;
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return fixed4(color, alpha * (1-_GameFxFade));
            }
            ENDCG
        }
    }
}
