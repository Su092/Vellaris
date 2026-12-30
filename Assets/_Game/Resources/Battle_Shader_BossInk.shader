Shader "S/Battle/Boss Ink"{
 SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent"}
 Pass {
 Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
 CGPROGRAM
 #include "UnityCG.cginc"
 #pragma vertex vert
 #pragma fragment frag
 struct payload{ float4 pos:SV_POSITION; float4 ink:COLOR; };
 payload vert(float4 p:POSITION,float4 c:COLOR){payload o;o.pos=UnityObjectToClipPos(p);o.ink=c;return o;}
 fixed4 frag(payload i):SV_Target{return i.ink;}
 ENDCG
 }
 }
}