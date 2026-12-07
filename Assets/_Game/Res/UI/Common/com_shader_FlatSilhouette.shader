Shader "Battle/UI/Flat Silhouette"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Coverage ("Alpha coverage", Float) = 1
        [HideInInspector] _CardUV ("Card sprite UV bounds", Vector) = (0,0,1,1)
        [HideInInspector] _CardInset ("Inner contour UV inset", Vector) = (0,0,0,0)
        [HideInInspector] _CardEdge ("Selected edge", Color) = (0.12,0.43,0.34,1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ CHEST_CARD_EDGE
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct Vertex
            {
                float4 position : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Interpolators
            {
                float4 position : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 localPosition : TEXCOORD1;
            };
            sampler2D _MainTex;
            float4 _ClipRect;
            float _Coverage;
            float4 _CardUV, _CardInset;
            fixed4 _CardEdge;

            Interpolators vert(Vertex v)
            {
                Interpolators o;
                o.position = UnityObjectToClipPos(v.position);
                o.color = v.color;
                o.uv = v.uv;
                o.localPosition = v.position.xy;
                return o;
            }

            fixed4 frag(Interpolators i) : SV_Target
            {
                fixed4 ink = i.color;
                fixed silhouette = saturate(tex2D(_MainTex, i.uv).a * _Coverage);
                #ifdef CHEST_CARD_EDGE
                // Sample the same rounded sprite inside a smaller rectangle. The band
                // between the contours follows the card's nine-slice and hover deformation.
                float2 inner = (i.uv - _CardUV.xy - _CardInset.xy)
                    / (_CardUV.zw - _CardUV.xy - 2 * _CardInset.xy);
                float2 sampleUV = lerp(_CardUV.xy, _CardUV.zw, saturate(inner));
                fixed fill = saturate(tex2D(_MainTex, sampleUV).a * _Coverage);
                fill *= all(inner >= 0) && all(inner <= 1);
                ink.rgb = lerp(_CardEdge.rgb, ink.rgb, fill);
                #endif
                ink.a *= silhouette;
                #ifdef UNITY_UI_CLIP_RECT
                ink.a *= UnityGet2DClipping(i.localPosition, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(ink.a - 0.001);
                #endif
                return ink;
            }
            ENDCG
        }
    }
}
