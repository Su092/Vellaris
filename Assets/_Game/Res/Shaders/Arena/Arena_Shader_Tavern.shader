Shader "S/Arena/Tavern"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [NoScaleOffset] _EmissionMap ("Lamp mask", 2D) = "black" {}
        [HDR] _EmissionColor ("Lamp intensity", Color) = (0,0,0,0)
        _TavernFill ("Room lamp strength", Range(0,1)) = 1
        _TavernLightBand ("Tavern key-light band", Range(0,1)) = 1
        [ToggleUI] _ReceiveTavernShadows ("Receive tavern shadows", Float) = 1
        [Toggle] _Floor ("Ground surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGINCLUDE
        #include "UnityCG.cginc"
        float4 _TavernFire; // kind, world base height, clock, energy
        float3 _TavernOrigin;
        float4 _TavernWind; // tip offset and size
        // UV islands distinguish the flame, its core and three sparks from the solid mesh.
        float2 FlameMotion(inout float4 vertex, float2 uv)
        {
            if (_TavernFire.x < .5) return 0;
            bool hearth = _TavernFire.x > 1.5;
            bool core = hearth ? distance(uv, float2(.172,.0158)) < .004
                               : distance(uv, float2(.9688,.0426)) < .009;
            bool shell = hearth ? distance(uv, float2(.9533,.3908)) < .004
                                : distance(uv, float2(.6563,.043)) < .009;
            if (!core && !shell) return 0;
            float3 w = mul(unity_ObjectToWorld, vertex).xyz;
            float y = (w.y - _TavernFire.y) / max(.001, _TavernWind.w);
            if (y > 1.15) return 0; // hearth crest
            float time = _TavernFire.z;
            float h = saturate(y / (hearth ? .77 : .103));
            float3 move = _TavernWind.xyz * (h * h);
            float kind = core ? 2 : 1;
            if (hearth && core && y > .535)
            {
                float3 local = (w - _TavernOrigin) / _TavernWind.w;
                float id = local.x < -.1 ? 0 : (local.x < .19 ? 1 : 2);
                float life = frac(time * (.72 + .11 * id) + id * .317);
                float mid = id < .5 ? .635 : (id < 1.5 ? .955 : .815);
                float3 centre = float3(id < .5 ? -.31 : (id < 1.5 ? .13 : .25), mid, .065);
                float scale = .83 * smoothstep(0, .16, life) * (1 - smoothstep(.65, 1, life));
                float3 drift = float3(.066 * sin(6 * life + 5 * id), .28 + .86 * life - mid, 0);
                move = (drift + (scale - 1) * (local - centre)) * _TavernWind.w;
                move.xz += _TavernWind.xz * life;
                h = life;
                kind = 3;
            }
            else if (hearth)
            {
                float ripple = time * 7.4 + w.x * 11 + w.z * 3.5;
                move.x += .062 * h * sin(ripple);
                move.y += .113 * h * sin(ripple + 1.2);
            }
            vertex.xyz += mul((float3x3)unity_WorldToObject, move);
            return float2(kind, h);
        }
        ENDCG
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma multi_compile _ TAVERN_INTERIOR
            #pragma multi_compile _ TAVERN_SHADOWS
            #pragma target 4.6 TAVERN_INTERIOR TAVERN_SHADOWS
            #pragma vertex vert
            #pragma fragment frag
            #include "Arena_Shader_Palette.cginc"
            #include "Arena_Shader_TavernLighting.cginc"
            sampler2D _MainTex, _EmissionMap, _TavernContacts;
            float4 _MainTex_ST, _Color, _EmissionColor;
            float _ArenaNightBlend, _Floor, _TavernActive;
            // Renderer overrides only on the selected rack item and its backing.
            float4 _RackHighlight; // xyz: weapon centre, w: shared fade
            float2 _RackHalfSize;  // zero on the weapon, projected half-size on the board
            float4 _TavernFeet[5];
            float4 _TavernVisitors[11];

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float2 flame : TEXCOORD3;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.flame = FlameMotion(v.vertex,v.texcoord.xy);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float3 RackLight(Varyings i, float3 albedo, float3 baseColour)
            {
                float3 cream = float3(1, .912, .732);
                if (_RackHalfSize.x <= 0)
                {
                    float3 n = normalize(mul((float3x3)UNITY_MATRIX_V, i.normal));
                    float facing = dot(n, normalize(float3(-.45, .8, .64)));
                    float3 glaze = albedo * lerp(float3(.68,.65,.81), float3(1,.98,.99),
                        smoothstep(.36, .43, facing)) * float3(.94, .969, .935);
                    float rim = (1 - smoothstep(.12, .50, abs(n.z))) * saturate(facing * 1.7);
                    return lerp(glaze, cream, rim * .67);
                }

                // Project the board pixel onto the weapon depth. The pool stays centred during gaze pan.
                float3 centre = mul(UNITY_MATRIX_V, float4(_RackHighlight.xyz, 1)).xyz;
                float3 view = mul(UNITY_MATRIX_V, float4(i.world, 1)).xyz;
                float2 p = view.xy * (centre.z / min(-.01, view.z)) - centre.xy;
                float2 radius = max(_RackHalfSize + float2(.054,.042), float2(.15,.146));
                float taper = .92 - .13 * clamp(p.y / radius.y, -1, 1);
                float d = length(p / (radius * float2(taper, 1)));
                float wash = .13 * (1 - smoothstep(.55, 1.24, d))
                           + .064 * (1 - smoothstep(.93, 1.02, d));
                float2 spot = float2(p.x, p.y + _RackHalfSize.y + .032);
                float pool = length(spot / float2(max(.103, .90 * _RackHalfSize.x), .020));
                wash += .21 * (1 - smoothstep(.48, 1.1, pool));
                // A little extra amber offsets the indigo of the backing under the dim wash.
                return lerp(baseColour, float3(1, .795, .53), wash);
            }

            #if defined(TAVERN_INTERIOR)
                #include "Arena_Shader_TavernInterior.cginc"
            #endif
            #if defined(TAVERN_SHADOWS)
                #include "Arena_Shader_TavernShadows.cginc"
                float _ReceiveTavernShadows;
            #endif

            half4 frag(Varyings i) : SV_Target
            {
                if (i.flame.x > .5)
                {
                    float h = i.flame.y;
                    half3 hot = half3(1,.50,.10);
                    if (i.flame.x > 1.5) hot = half3(1,.93,.50);
                    if (_TavernFire.x < 1.5)
                        hot = lerp(half3(1,.94,.57), half3(1,.55,.12), TavernBand(h,.46));
                    if (i.flame.x > 2.5) hot = half3(1,.78,.29);
                    return OutputColour(saturate(hot * (1 + .098 * _TavernFire.w)));
                }
                float3 paint = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                float3 lamp = tex2D(_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    paint = LinearToGammaSpace(paint);
                    lamp = LinearToGammaSpace(lamp);
                #endif
                // Blue-indigo shade and cool periwinkle light. Keep the cut independent of the day cycle.
                float3 albedo = paint;
                #if defined(TAVERN_INTERIOR)
                    float3 colour = TavernInterior(i.world, i.normal, paint, _ArenaNightBlend);
                #else
                    float luma = dot(paint, float3(.213,.715,.072));
                    float cool = smoothstep(-.025,.12,paint.b - paint.r);
                    float cyan = smoothstep(.035,.18,paint.g - paint.r) * cool;
                    paint = lerp(paint, luma.xxx, .08 * cool + .56 * cyan);
                    float lit = TavernLightBand(i.world, i.normal);
                    float3 shade = lerp(float3(.356,.454,.67),float3(.222,.283,.489),_ArenaNightBlend);
                    float3 light = lerp(float3(.64,.652,.844),float3(.454,.49,.733),_ArenaNightBlend);
                    float3 colour = paint * lerp(shade, light, lit);
                #endif
                if (_Floor > .5)
                    colour *= float3(1, .989, .98);
                if (_TavernActive > .5)
                {
                    // Use the baked masks as flat silhouettes, without soft AO or radial glows.
                    float4 room = tex2D(_TavernContacts, (i.world.xz + float2(28,12)) / float2(48,24));
                    #if !defined(TAVERN_INTERIOR) && !defined(TAVERN_SHADOWS)
                    float2 height = abs(i.world.y - float2(0,4.4));
                    float2 floors = step(height, .037) * step(.65, i.normal.y);
                    float contact = TavernBand(dot(room.rg, floors), .4);
                    colour *= lerp(1, float3(.81,.82,.87), contact);
                    #endif
                    float2 d = i.world.y - float2(2.32,5.68);
                    float wall = TavernBand(dot(room.ba, saturate(1 - d*d)), .48);
                    colour += wall * float3(.034,.021,.01) * lerp(.7,1,_ArenaNightBlend);
                }
                #if defined(TAVERN_SHADOWS)
                    float shadow = TavernShadow(i.world, i.normal) * _ReceiveTavernShadows;
                    colour *= 1 - shadow * float3(1, .91, .67);
                #elif !defined(TAVERN_INTERIOR)
                if (_Floor > .5 && _TavernActive > .5)
                {
                    float contact = 0;
                    [unroll] for (int k = 0; k < 5; k++)
                    {
                        float3 d = i.world - _TavernFeet[k].xyz;
                        float weight = saturate(1 - dot(d.xz,d.xz) * 4.5 - abs(d.y) * 1.4);
                        contact = max(contact, weight * _TavernFeet[k].w);
                    }
                    [unroll] for (int j = 0; j < 11; j++)
                    {
                        float4 visitor = _TavernVisitors[j];
                        float3 d = i.world - visitor.xyz;
                        float weight = 1 - dot(d.xz,d.xz) * visitor.w - abs(d.y) * 2;
                        contact = max(contact, visitor.w > 0 ? weight : 0);
                    }
                    colour *= lerp(1, float3(.70,.72,.79), TavernBand(contact,.32));
                }
                #endif
                UNITY_BRANCH if (_RackHighlight.w > 0)
                    colour = lerp(colour, RackLight(i, albedo, colour), _RackHighlight.w);
                #if defined(TAVERN_INTERIOR)
                    float3 glow = lerp(float3(.946,.755,.453), float3(1,.906,.63), TavernBand(normalize(i.normal).y,-.22));
                #else
                    float3 glow = float3(.952,.96,.737);
                #endif
                return OutputColour(lerp(saturate(colour), glow, saturate(max(lamp.r,max(lamp.g,lamp.b))*2)));
            }
            ENDCG
        }
        Pass
        {
            Name "TAVERNLIGHT"
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdadd_fullshadows
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "Arena_Shader_TavernLighting.cginc"
            float _ArenaNightBlend, _TavernActive, _TavernFill;

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color;
            struct LampVaryings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                half3 normal : TEXCOORD2;
                LIGHTING_COORDS(3,4)
                float flame : TEXCOORD5;
            };

            LampVaryings vert(appdata_full v)
            {
                LampVaryings o;
                o.flame = FlameMotion(v.vertex,v.texcoord.xy).x;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                TRANSFER_VERTEX_TO_FRAGMENT(o);
                return o;
            }

            half4 frag(LampVaryings i) : SV_Target
            {
                if (i.flame > .5) return 0;
                UNITY_LIGHT_ATTENUATION(atten, i, i.world);
                half3 lightDir = normalize(UnityWorldSpaceLightDir(i.world));
                half incidence = dot(normalize(i.normal), lightDir);
                half3 pigment = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                // Player Ink shares this pass. Keep its existing extra lights outside the room.
                if (_TavernActive < .5)
                {
                    half facing = saturate(incidence * .78 + .22);
                    half band = lerp(facing, smoothstep(.15, .54, facing), .45);
                    return half4(pigment * _LightColor0.rgb * (.065 + .52 * band) * sqrt(atten), 0);
                }
                // Keep a single cel cut per light. Small flames can reach the table,
                // while large fixtures stay local instead of washing out the aisle.
                half energy = atten * saturate(incidence);
                half small = 0;
                #if defined(POINT) || defined(POINT_COOKIE)
                    small = step(.36, dot(unity_WorldToLight[0].xyz, unity_WorldToLight[0].xyz));
                #endif
                half bandWeight = _TavernLightBand;
                half assigned = 1;
                #if defined(SPOT)
                    // RangeTruss has five stations at 2.8 m intervals, each with three downlights.
                    // Assign each fragment to one fixture so ForwardAdd cannot double the cel band.
                    float3 lamp = _WorldSpaceLightPos0.xyz;
                    float station = clamp(round((-lamp.x - 11.36) / 2.8), 0, 4);
                    float row = clamp(round((lamp.z + .32) / 5.466), -1, 1);
                    float3 fixture = float3(-11.36 - station * 2.8, 5.96235 - abs(row) * 1.975, -.32 + row * 5.466);
                    if (dot(lamp - fixture, lamp - fixture) < .0004)
                    {
                        float nearest = clamp(round((-i.world.x - 11.36) / 2.8), 0, 4);
                        float z = i.world.z + .32;
                        float lane = abs(z) < 3.76 ? 0 : sign(z);
                        // Dedicated range lamps bypass the isolation of the hall lights.
                        bandWeight = 1;
                        assigned = (station == nearest && row == lane) ? 1 : 0;
                    }
                #endif
                half pool = TavernBand(energy * bandWeight, lerp(.179, .112, small)) * assigned;
                half glow = pool * lerp(.167,.135,small) * lerp(.91,1.28,_ArenaNightBlend);
                return half4(pigment * lerp(_LightColor0.rgb, _LightColor0.rrr * half3(.99,.78,.7), .44 * (1-small)) * glow * _TavernFill, 0);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
