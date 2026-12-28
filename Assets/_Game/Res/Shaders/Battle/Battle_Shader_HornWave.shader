Shader "S/Battle/Horn Pressure Wave"
{
    Properties
    {
        [PerRendererData] _WaveMask ("Surviving wavefront", 2D) = "white" {}
        [PerRendererData] _WavePhase ("Ripple phase", Float) = 0
        [PerRendererData] _Progress ("Lifetime fraction", Range(0,1)) = 0
        [PerRendererData] _WaveAge ("Flight seconds", Float) = 0
        [PerRendererData] _FrontDepth ("Curvature", Float) = 1.15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Cull Back ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        CGINCLUDE
        #include "UnityCG.cginc"
        float _GameFxFade, _Progress, _WavePhase, _WaveAge, _FrontDepth;
        sampler2D _WaveMask;

        struct WaveVertex
        {
            float4 pos : SV_POSITION;
            float2 mask : TEXCOORD0;
            half4 color : COLOR;
        };

        WaveVertex band(appdata_base v, float layer, float radius, float width, float weight)
        {
            // The delivered C ring is tilted around Y. Resolve its in-plane
            // and depth coordinates without editing the shared FBX or its UVs.
            float2 axis = float2(.590996,.806674);
            float2 ring = float2(dot(v.vertex.xz,axis),v.vertex.y);
            float axial = dot(v.vertex.xz,float2(-axis.y,axis.x));
            float2 dir = normalize(ring);
            float across = (length(ring)-.886)/.051;
            float a = atan2(dir.y,dir.x);
            float phase = _WavePhase-layer*1.65;
            float pulse = sin(3*a+phase)*.013 + sin(5*a-phase*.82)*.007;
            float swell = sin(phase*1.5)*.012;
            // Every band follows the same curved front as HornWave.Sweep.
            float2 p = dir*(radius+pulse+swell+width*across);
            float z = -_FrontDepth*dot(p,p) + axial*(1-.17*layer);
            WaveVertex o;
            o.pos = UnityObjectToClipPos(float3(p,z));
            o.mask = p*.5+.5;
            float start = layer*.052;
            float entry = layer==0 ? 1 : smoothstep(start,start+.065,_WaveAge);
            float fade = 1-smoothstep(.80,1-.035*layer,_Progress);
            float highlight = pow(saturate(.5+.5*cos(2*a+phase*.74)),6);
            float ridge = smoothstep(-.6,.42,across);
            float3 jade = lerp(float3(.57,.81,.77),float3(.67,.84,.80),layer*.5);
            float3 ivory = float3(1,.975,.90);
            // Keep a readable porcelain rim while letting the scene show through the glaze.
            float opacity = lerp(.42,.72,ridge);
            float3 pigment = lerp(jade,ivory,saturate(ridge*(1-.22*layer)+highlight*.28));
            #ifndef UNITY_COLORSPACE_GAMMA
                pigment = GammaToLinearSpace(pigment);
            #endif
            // Split the reflections, not the occlusion mask. The front stays continuous.
            float crest = smoothstep(.25,.94,cos(3*a-phase*1.21+layer*1.4));
            float arc = lerp(layer < .5 ? .80 : .46,1,crest);
            pigment = lerp(pigment,ivory,.65*crest);
            pigment = lerp(pigment, jade*.84, .42*(1-crest)*(1-ridge));
            opacity = min(.96, opacity+.23*crest);
            if (layer>1.5) arc *= smoothstep(-.9,-.18,cos(4*a+phase*.7));
            o.color = half4(pigment,opacity*weight*entry*fade*arc);
            return o;
        }
        WaveVertex tail(appdata_base v) { return band(v,2,.916,.046,.51); }
        WaveVertex echo(appdata_base v) { return band(v,1,.713,.051,.74); }
        WaveVertex front(appdata_base v) { return band(v,0,.495,.074,1); }

        half4 frag(WaveVertex i) : SV_Target
        {
            half coverage = smoothstep(.36,.80,tex2D(_WaveMask,i.mask).r);
            i.color.a *= coverage*(1-_GameFxFade);
            return i.color;
        }
        ENDCG

        Pass
        {
            Name "Tail"
            CGPROGRAM
            #pragma vertex tail
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            Name "Echo"
            CGPROGRAM
            #pragma vertex echo
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            Name "Front"
            CGPROGRAM
            #pragma vertex front
            #pragma fragment frag
            ENDCG
        }
    }
}
