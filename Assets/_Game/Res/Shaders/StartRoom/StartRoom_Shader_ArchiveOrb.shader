Shader "S/StartRoom/Archive Crystal Orb"
{
    Properties
    {
        _Porcelain ("Porcelain", Color) = (.998,.976,.946,1)
        _Current ("Shell tint", Color) = (.897,.793,.858,1)
        _Rose ("Rose", Color) = (1,.892,.913,1)
        [PerRendererData] _Bubbles ("Bubble visibility", Range(0,1)) = 0
        [ToggleUI] _Round ("Round silhouette", Float) = 0
        _Elasticity ("Bubble motion", Range(0,1.4)) = 1
        _OrbOpacity ("Front opacity at centre", Range(0,1)) = .15
        _BackOpacity ("Back opacity", Range(0,1)) = .87
        _ShellDepth ("Shell thickness / radius", Range(.04,.28)) = .145
        [ToggleUI] _ShowIcon ("Show inner icon", Float) = 0
        [NoScaleOffset] _IconTex ("Inner icon (RGBA)", 2D) = "white" {}
        _IconSize ("Icon width / diameter", Range(.15,.76)) = .55
        _WaveSpeed ("Wave speed", Range(0,3)) = .6
        _WaveStrength ("Surface wave", Range(0,.5)) = .16
        _Glow ("Reflection strength", Range(0,2)) = 1
        _TimeOffset ("Phase offset (seconds)", Float) = 0
        [HideInInspector] _TavernLightBand ("Room key light", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "DisableBatching"="True" }
        ZWrite Off
        Blend One OneMinusSrcAlpha
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "../Arena/Arena_Shader_TavernLighting.cginc"

        half4 _Porcelain, _Current, _Rose;
        sampler2D _IconTex;
        float4 _IconTex_TexelSize;
        float _Round, _Elasticity, _Bubbles;
        float _ShowIcon, _IconSize, _BackOpacity, _ShellDepth;
        float _OrbOpacity, _WaveSpeed, _WaveStrength, _Glow, _TimeOffset;
        float _ArenaNightBlend, _TavernActive;

        struct Varyings
        {
            float4 pos : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 radial : TEXCOORD1;
            float3 offset : TEXCOORD2;
            float clock : TEXCOORD3;
        };

        Varyings vert(appdata_base v)
        {
            Varyings o;
            // V follows profile arc length, so both silhouettes use exactly the same topology.
            float latitude = (v.texcoord.y-.5)*UNITY_PI;
            float2 axis = v.vertex.xz / max(length(v.vertex.xz),1e-5);
            float3 unit = float3(axis.x*cos(latitude),sin(latitude),axis.y*cos(latitude));
            float3 base = lerp(v.vertex.xyz,unit*.234,_Round);
            float t = 2*UNITY_PI*frac((_Time.y*_WaveSpeed+_TimeOffset)/3.06);
            float bob = 2*t;
            float skirt = 1-smoothstep(-.80,.08,unit.y);
            // The leading dome stretches on ascent. The heavier skirt follows a little later.
            float lift = sin(bob-.76*skirt);
            float strain = .054*lift-.023*cos(2*bob-.55);
            float crossWave = sin(4.2*unit.y+3*t+1.7*unit.x);
            float lobe = sin(dot(unit,float3(3.4,4.7,-2.6))+4*t)
                       + .64*sin(dot(unit,float3(-5.3,2.6,4.8))-3*t);
            float3 delta = base*float3(-.48*strain,strain,-.48*strain);
            delta += unit*(.0045+.0038*skirt)*lobe;
            delta.xz += float2(.0068*crossWave,.0046*cos(3*unit.y-3*t));
            delta.y += skirt*(.007*sin(4.7*unit.x+2.9*unit.z-bob)-.006*lift);
            float3 local = base + delta*(_Elasticity*lerp(.83,.38,_Round));
            o.pos = UnityObjectToClipPos(float4(local,1));
            o.world = mul(unity_ObjectToWorld,float4(local,1)).xyz;
            // The flare at the foot needs a steeper mapping to keep the shell on its silhouette.
            float3 mapped = unit;
            mapped.y *= 1 + (1-_Round)*.50*skirt;
            o.radial = mul((float3x3)unity_ObjectToWorld,mapped);
            o.offset = mul((float3x3)UNITY_MATRIX_MV,local) /
                max(1e-5,length(unity_ObjectToWorld._m00_m10_m20));
            o.clock = t;
            return o;
        }

        float cut(float field)
        {
            float aa = max(.001,.58*fwidth(field));
            return smoothstep(-aa,aa,field);
        }

        // Camera-facing sphere cross sections between the two glass passes.
        // Independent elliptical drifts keep the triangular grouping readable as the shell spins.
        half4 bubble(float2 pos, float2 center, float radius, float t)
        {
            center += _Elasticity*float2(.032*sin(t),.043*cos(2*t+.45));
            float2 q = (pos-center)/radius;
            float r = length(q);
            float2 n = q/max(.001,r);
            // Smooth periodic lobes along the contour only. No moving light on the film.
            float2 n2 = float2(n.x*n.x-n.y*n.y,2*n.x*n.y);
            float2 n3 = float2(dot(n2,float2(n.x,-n.y)),dot(n2,n.yx));
            float wobble = .036*dot(n2,float2(cos(2*t),sin(2*t)))
                         + .023*dot(n3,float2(sin(t),cos(t)));
            float d = r - 1 - _Elasticity*wobble;
            // Dew Bubble's jade seam and ivory edge, with a uniform clear centre.
            float film = cut(-d);
            float seam = film - cut(-d-.071);
            float edge = film - cut(-d-.036);
            half4 clearFilm = half4(.79,.93,.90,1)*.065;
            half4 jade = half4(.33,.71,.67,1)*.46;
            half4 ivory = half4(.93,.96,.84,1)*.88;
            return clearFilm*(film-seam) + jade*(seam-edge) + ivory*edge;
        }
        // Rear glass is drawn first. Depth-tested against the scenery and opaque contents.
        half4 backShell(Varyings i) : SV_Target
        {
            float night = saturate(_ArenaNightBlend);
            half3 lilac = _Current.rgb*lerp(half3(1,1,1),half3(.71,.74,.92),night);
            float3 n = normalize(mul((float3x3)UNITY_MATRIX_V,i.radial));
            float bright = cut(-.40-n.y+.24*n.x+.22*n.x*n.x);
            half3 interior = lilac*lerp(half3(1.01,.91,.982),half3(1.07,1.02,1.02),bright);
            return half4(interior*_BackOpacity,_BackOpacity);
        }

        half4 frontShell(Varyings i) : SV_Target
        {
            float3 normal = normalize(i.radial);
            float3 n = mul((float3x3)UNITY_MATRIX_V,normal);
            float3 v = normalize(lerp(-UnityWorldToViewPos(i.world),float3(0,0,1),unity_OrthoParams.w));
            float z = saturate(dot(n,v));
            float2 p = n.xy - v.xy*((z+n.z)/max(.001,1+v.z));
            float t = i.clock;

            // Reuse the tavern's light break and the gate's day/night pigments.
            float night = saturate(_ArenaNightBlend);
            // Bend the lobe towards the ceiling so the crown catches the overhead fill.
            float key = TavernLightBand(i.world,normal * float3(1,3.4,1));
            if (_TavernActive < .5) key = TavernBand(normal.y,.23);
            half3 lilac = _Current.rgb*lerp(half3(1,1,1),half3(.71,.74,.92),night);
            half3 rose = lerp(_Rose.rgb,half3(.82,.69,.77),night);
            half3 ivory = _Porcelain.rgb*lerp(half3(1,1,1),half3(.96,.944,.99),night);
            half3 shade = lilac*half3(.925,.887,1);
            half3 light = lerp(lilac,rose,.125);
            half3 col = lerp(shade,light,key);

            // One continuous tilted crest. Thin the ends where the arc turns away.
            float x = dot(p,float2(.93,.368));
            float y = dot(p,float2(-.368,.93));
            float bend = .68*sin(3.6*x+t+.8*y)+.24*cos(5*y-t)+.08*sin(6*x-2*t);
            float lat = y+.33*z+_WaveStrength*bend;
            float phase = 4.5*lat-t+.25*sin(t);
            float fan = .5+.5*sin(3.25*x-1.5*y+t);
            float width = (.028+.24*fan*fan+.135*(1-z))*saturate(_WaveStrength*6.25);
            float crest = cut(width-abs(sin(.5*phase)))*saturate(width/max(.001,fwidth(lat)));
            half3 ribbon = lerp(lerp(lilac,rose,.64),lerp(rose,ivory,.25),key);
            // The steep outer rays cross more crystal than a centre ray.
            // Inner and outer radii are in units of the mesh radius.
            float inner = 1-_ShellDepth;
            float path = (1+inner)/max(.001,z+sqrt(max(0,z*z+inner*inner-1)));
            float rim = cut(dot(p,p)-inner*inner);
            float opacity = 1-pow(saturate(1-_OrbOpacity),min(path,6));
            opacity = lerp(opacity,1,rim*.96);
            col = lerp(col,half3(.887,.87,.932)*lerp(1,.78,night),rim*.91);

            // Reflections remain on the outside. A thin moving crest crosses the icon.
            float bandAlpha = crest*lerp(.34,.84,smoothstep(.33,.82,length(p)));
            half4 layer = half4(col*opacity,opacity);
            layer = lerp(layer,half4(ribbon,1),bandAlpha);

            // A cut of bounced light low on the glass, no continuous rim.
            float bounce = cut(-.64*p.y+.28*p.x-.31-.43*z);
            layer = lerp(layer,half4(lerp(lilac,rose,.36),1),bounce*.90);

            // Two porcelain reflections following the curve of the polished shell.
            float u = dot(p,float2(.78,.626));
            float w = dot(p,float2(-.626,.78));
            float main = cut(.074-abs(w+.52*u*u-.77)-22*u*u*u*u);
            float chip = cut(.061-abs(w-.705)-.72*abs(u-.353));
            float2 gleam = abs(p-float2(.786,-.087));
            float twinkle = .5+.5*cos(4*t+.41);
            float bead = cut(.033+.014*twinkle-length(p-float2(.706,.387+.061*sin(2*t))));
            float glint = cut(.013+.010*twinkle-length(p-float2(.766,.293+.086*sin(2*t))));
            float star = (1-_Round)*cut(.091+.011*sin(t)-gleam.y-1.24*gleam.x-18*gleam.x*gleam.y);
            layer = lerp(layer,half4(ivory,1),saturate((main+chip+star+.79*bead+.68*glint)*_Glow));

            float2 planePos = (i.offset.xy - v.xy*(i.offset.z/max(v.z,.01))) / lerp(.219,.234,_Round);
            UNITY_BRANCH if (_Bubbles > 0 && _Round < .5 && _ShowIcon < .5)
            {
                half4 balls = bubble(planePos,float2(0,.302),.335,t);
                balls += bubble(planePos,float2(-.461,-.29),.264,t+2.1);
                balls += bubble(planePos,float2(.391,-.312),.286,t+4.2);
                balls.rgb *= lerp(half3(1,1,1),half3(.77,.77,.94),night);
                layer += balls*(_Bubbles*(1-layer.a));
            }
            // The icon faces the camera and stays upright while TavernRelics spins the mesh.
            // Premultiplied front over icon over rear, with no second transparent renderer.
            UNITY_BRANCH if (_ShowIcon > .5)
            {
                float2 size = max(_IconTex_TexelSize.zw,1);
                // Project the central plane independently of the undulating skin.
                float2 uv = .5 + planePos*(.5/max(_IconSize,.001))*(max(size.x,size.y)/size);
                half4 icon = tex2D(_IconTex,saturate(uv));
                float within = step(max(abs(uv.x-.5),abs(uv.y-.5)),.5);
                // Small, hard-edged shadow on the inner wall keeps pale icons off the glass.
                float2 offset = uv + float2(.028,.058);
                float shadowMask = tex2D(_IconTex,saturate(offset)).a *
                    step(max(abs(offset.x-.5),abs(offset.y-.5)),.5);
                layer += half4(icon.rgb,1)*(within*icon.a*(1-layer.a));
                layer += half4(lilac*half3(.46,.38,.72),1)*(.55*shadowMask*(1-layer.a));
            }
            return layer;
        }
        ENDCG

        Pass
        {
            Name "REAR"
            Cull Front
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment backShell
            ENDCG
        }
        Pass
        {
            Name "FRONT"
            Cull Back
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frontShell
            ENDCG
        }
    }
}
