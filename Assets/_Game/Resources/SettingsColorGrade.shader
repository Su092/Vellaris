Shader "Hidden/S/SettingsColorGrade"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Exponent, _Saturation;

            half4 frag(v2f_img i) : SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv);
                half luma = dot(c.rgb, half3(.2126, .7152, .0722));
                c.rgb = pow(max(lerp(luma.xxx, c.rgb, _Saturation), 0), _Exponent);
                return c;
            }
            ENDCG
        }
    }
}
