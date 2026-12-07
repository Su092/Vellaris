Shader "Battle/Special Ammo Palette"
{
    Properties { _Tint ("Tint", Color) = (1,1,1,1)
                 _LightGlaze ("Laser glaze", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Tint;
            half _LightGlaze;
            struct a { float4 vertex: POSITION; float3 normal: NORMAL; fixed4 color: COLOR; fixed3 shade: TEXCOORD1; fixed3 middle: TEXCOORD2; };
            struct v { float4 pos: SV_POSITION; float3 normal: TEXCOORD0; fixed4 color: COLOR; fixed3 shade: TEXCOORD1; fixed3 middle: TEXCOORD2; };
            v vert(a i)
            {
                v o;
                o.pos = UnityObjectToClipPos(i.vertex);
                o.normal = UnityObjectToWorldNormal(i.normal);
                o.color = i.color;
                o.shade = i.shade;
                o.middle = i.middle;
                return o;
            }
            fixed4 frag(v i) : SV_Target
            {
                half facing = .5 + .5 * dot(normalize(i.normal), half3(-.43, .73, -.52));
                fixed3 ink = lerp(i.shade, i.middle, smoothstep(.49, .58, facing));
                fixed3 pigment = lerp(ink, i.color.rgb, smoothstep(.72, .79, facing) * i.color.a);
                pigment = lerp(i.color.rgb, pigment, i.color.a);
                half tone = dot(pigment, half3(.30,.55,.15));
                fixed3 glaze = lerp(fixed3(.53,.77,.72), fixed3(1,.965,.84), smoothstep(.13,.80,tone));
                pigment = lerp(pigment, glaze, _LightGlaze);
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = GammaToLinearSpace(pigment);
                #endif
                return fixed4(pigment * _Tint.rgb, 1);
            }
            ENDCG
        }
    }
}
