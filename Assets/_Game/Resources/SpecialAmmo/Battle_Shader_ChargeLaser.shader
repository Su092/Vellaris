Shader "Battle/Charge Laser"
{
    Properties { _LaserState ("Laser state", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha, Zero One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local __ CHARGING
            #include "UnityCG.cginc"
            float4 _LaserState;
            float _SolidLimit;
            float _MuzzleCone;
            float _GameFxFade;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                #ifdef CHARGING
                    float3 pos = UnityObjectToViewPos(float3(0,0,0));
                    float extent = length(unity_ObjectToWorld._m00_m10_m20);
                    pos.xy += v.vertex.xz*extent;
                    o.pos = mul(UNITY_MATRIX_P, float4(pos,1));
                #else
                    o.pos = UnityObjectToClipPos(v.vertex);
                #endif
                o.uv = v.texcoord.xy;
                return o;
            }
            half3 tint(half3 rgb)
            {
                #ifndef UNITY_COLORSPACE_GAMMA
                    return GammaToLinearSpace(rgb);
                #else
                    return rgb;
                #endif
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 ivory = tint(half3(1,.945,.775));
                half3 jade = tint(half3(.44,.79,.76));
                half3 mist = tint(half3(.77,.98,.94));
                float age = _LaserState.x;
                float charge = _LaserState.y;
                #ifdef CHARGING
                    // One camera-facing brush. The five points follow the moving muzzle.
                    float2 p = i.uv * 2 - 1;
                    float r = length(p);
                    float size = _LaserState.z;
                    float t = _LaserState.w;
                    float d = r / size;
                    float aa = max(fwidth(r),.004);
                    float ball = (1-smoothstep(size-aa,size+aa,r))*.93;
                    float glow = exp2(-1.42*d*d)*(1-smoothstep(.72,1,r));
                    float rim = exp2(-190*(d-.93)*(d-.93));
                    float sparkle = saturate(1-length(p/size-float2(-.31,.34)) * 3.2);
                    half3 color = lerp(jade,mist,saturate(.74-.64*d-.2*p.y/size));
                    color = lerp(color,ivory,saturate(.74*exp2(-4*d*d)+rim*.75+sparkle));
                    float dots = 0;
                    [unroll] for(int j=0;j<5;j++)
                    {
                        float k = frac(age*1.76+j*.381);
                        float a = j*2.40+age*.78+k*.35;
                        float sn,cs;
                        sincos(a,sn,cs);
                        float2 relative = p-float2(cs,sn)*lerp(.89,size*.85,k);
                        float w = .025+.012*charge;
                        dots += exp2(-dot(relative,relative)/(w*w))*saturate(k*7)*(1-k*k*k);
                    }
                    float wave = saturate(t/.28);
                    float gap = abs(r-lerp(.19,.94,wave*(2-wave)));
                    float ring = (1-smoothstep(.007,.024+aa,gap))*(1-wave*wave)*step(0,t);
                    float ink = saturate(dots*lerp(.94,.32,step(0,t))+.86*ring);
                    float alpha = ball+(1-ball)*(.30*glow+ink*(1-.30*glow));
                    half3 rgb = color*ball + (1-ball)*(jade*.40*glow+mist*ink*(1-.30*glow));
                #else
                    float pulse = _LaserState.z;
                    float s = i.uv.x*_LaserState.w;
                    // Taper the beam itself over a short distance measured from the gun port.
                    float t = _MuzzleCone > .001 ? saturate(s / max(_MuzzleCone,.001)) : 1;
                    float radius = lerp(lerp(.32,.21,charge),1,t);
                    float u = abs(2*i.uv.y-1) / radius;
                    float aa = min(.4,fwidth(u));
                    float flow = .5+.5*cos(2.72*s-19*age);
                    flow *= flow;
                    float edge = 1-smoothstep(.71-aa*.3,1,u);
                    float bodyEnd = min(lerp(.78+aa*.3,.73,charge),_SolidLimit);
                    float body = 1-smoothstep(.32-aa*.35,bodyEnd,u);
                    float width = .24+.064*flow+.062*pulse;
                    float core = 1-smoothstep(width-aa*.48,min(width+.14+aa*.48,bodyEnd),u);
                    float stream = exp2(-65*(u-.49)*(u-.49))*flow;
                    half3 shell = lerp(jade,mist,.12+.49*stream+.19*pulse);
                    float alpha = edge*(.29+.51*body+.14*core+.05*pulse);
                    half3 rgb = lerp(shell,ivory,core)*alpha;
                    rgb += edge*(mist*(.045*stream+.051*pulse+.015*charge)+jade*.036*(1-body));

                    // A pair of travelling porcelain chevrons inside the original beam envelope.
                    float travel = frac(.53*s - age*2.14 + u*.132);
                    float ridge = (1-smoothstep(.036,.103+aa*.09,abs(travel-.5))) * edge;
                    float wing = smoothstep(.29,.50,u);
                    float glaze = ridge * wing * (.73+.23*pulse);
                    rgb = lerp(rgb, tint(half3(1,.83,.45)), glaze);
                    alpha = lerp(alpha,1,glaze);

                    // A translucent jade skirt and a soft pearl rim blend into the existing glow.
                    float envelope = (1-smoothstep(.55,1,t)) * smoothstep(0,.11,t);
                    float lip = 1-smoothstep(.025,.12+aa*.4,abs(u-.78));
                    float cone = envelope * edge * (.31+.40*lip) * (.89+.11*pulse);
                    float veil = (1-alpha)*cone;
                    rgb += lerp(jade,mist,.42+.58*lip)*veil;
                    alpha += veil;
                #endif
                return half4(rgb,alpha)*saturate(1-_GameFxFade);
            }
            ENDCG
        }
    }
}
