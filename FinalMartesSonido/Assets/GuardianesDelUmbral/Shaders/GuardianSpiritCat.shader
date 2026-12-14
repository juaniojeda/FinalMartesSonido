Shader "GuardianesDelUmbral/Alma de Lumbre"
{
    Properties
    {
        _Heart ("Luz interior", Color) = (0.15,0.48,0.64,1)
        _Rim ("Contorno", Color) = (0.44,1,0.92,1)
        _Star ("Chispas", Color) = (1,0.79,0.39,1)
        _Glow ("Resplandor", Range(0,3)) = 1
        [HideInInspector] _Spirit ("Tiempo, presencia, vuelo, parpadeo", Vector) = (0,1,0,0)
        [HideInInspector] _EyeRight ("Mirada horizontal", Vector) = (1,0,0,0)
        [HideInInspector] _EyeUp ("Mirada vertical", Vector) = (0,1,0,0)
        [HideInInspector] _Soul ("Posición y latido de Lumbre", Vector) = (0,0,0,0)
        [HideInInspector] _Anchor ("Centro y escala", Vector) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode"="ForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Heart, _Rim, _Star, _Spirit, _Soul, _Anchor, _EyeRight, _EyeUp;
                float _Glow;
            CBUFFER_END
            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionRWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionRWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                return o;
            }
            float Hash(float3 p)
            {
                p = frac(p * float3(.1031,.1030,.0973));
                p += dot(p,p.yxz+33.33);
                return frac((p.x+p.y)*p.z);
            }
            // Tiny drifting points inside the silhouette, in units of the cat's height.
            float Dust(float3 p, float time)
            {
                float3 cell = floor(p);
                float seed = Hash(cell);
                float3 d = frac(p) - .22 - .56 * float3(seed,Hash(cell+6.2),Hash(cell+3.1));
                float flicker = .58 + .42*sin(seed * 92 + time * 3);
                return smoothstep(.72,.98,seed) * exp(-dot(d,d)*58) * flicker;
            }
            float4 Frag(Varyings input) : SV_Target
            {
                float t = _Spirit.x;
                float3 p = (GetAbsolutePositionWS(input.positionRWS) - _Anchor.xyz) * _Anchor.w;
                float3 normal = normalize(input.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionRWS);
                float edge = pow(1-saturate(dot(normal,view)),2.3);
                float h = p.y + .5;
                float wisps = sin(11*p.x+3*p.z+2*sin(p.y*7-t)+t*.73)
                            + sin(15*p.z-p.x*4+3*sin(6*p.x+t*.4)-t*.53);
                float wave = .5 + .5*sin(13*p.y+wisps*1.35-t*2);
                float cloud = .5+.5*sin(p.z*6-4*p.x+4*p.y+wisps*.65-t*.58);
                float3 lit = _Heart.rgb * (.54 + .47*cloud + .29*wave + .52*saturate(normal.y));
                lit += float3(.096,.028,.23) * (1-cloud) * (1-edge);
                lit += _Rim.rgb * (.105*pow(wave,5)+1.62*edge);
                lit += _Star.rgb * (Dust(p*18-float3(0,.53*t,0),t)*3.7 + .17*pow(wave,12));
                float alpha = .80 + .17*edge + .06*cloud;
                alpha = lerp(alpha,.98,smoothstep(.61,.80,h));

                // Kitty_001 uses a palette atlas. Reuse the UV islands as masks, without
                // importing the pack's other animals, their atlas or their Standard material.
                float2 uv = float2(input.uv.x, max(input.uv.y, 1-input.uv.y));
                if (uv.x > .8 && uv.y > .90)
                {
                    float3 pearl = _Rim.rgb*(.78+.43*saturate(normal.y+.25)) + _Star.rgb*(.27+.22*edge);
                    lit = lerp(lit, pearl, .69);
                    alpha = .93;
                }
                if (uv.x < .1)
                {
                    if (uv.y > .90) lit = lerp(lit, float3(.95,.34,.47),.67);
                    else lit = uv.y > .84 ? float3(.85,.24,.18) : float3(.041,.008,.058);
                    alpha = .97;
                }
                if (uv.x > .4 && uv.x < .65)
                {
                    // Keep the eyes attached to the face even while Lumbre tilts its head.
                    float2 q = float2(dot(normal,_EyeRight.xyz),dot(normal,_EyeUp.xyz));
                    float2 gaze = q - float2(_EyeRight.w,_EyeUp.w);
                    float pupil = 1-smoothstep(.90,1.04,length(gaze*float2(2.19,1.48)));
                    float glint = 1-smoothstep(.09,.21,length(gaze-float2(-.16,.30)));
                    float3 ink = float3(.005,.016,.033);
                    float3 gold = lerp(.7*_Star.rgb,2.4*_Star.rgb,saturate(.58-q.y))+.12*_Rim.rgb;
                    float3 eye = lerp(gold,ink,pupil) + 2.7*glint;
                    float close = _Spirit.w;
                    float crease = abs(q.y - (.09 - .40*q.x*q.x)*close);
                    float opening = lerp(1,.065,close);
                    float lid = smoothstep(opening-.035,opening+.045,crease);
                    float3 fur = lerp(.86*_Heart.rgb,lit,.25);
                    lit = lerp(lerp(eye,ink,smoothstep(.57,.92,close)),fur,lid);
                    alpha = 1;
                }
                // Lumbre's amber particles are drawn behind the fur. Let their light through
                // only where the view ray crosses the heart, fading out on distant limbs.
                float3 delta = (_Soul.xyz-GetAbsolutePositionWS(input.positionRWS))*_Anchor.w;
                float3 radial = cross(delta,view);
                float radius2 = dot(radial,radial);
                float warmth = _Soul.w * (1-smoothstep(.28,.41,length(delta)));
                float inner = exp(-radius2*115) * warmth;
                alpha *= 1 - .88*saturate(inner);
                lit += _Star.rgb * (.59*exp(-radius2*48)*warmth + .64*inner);

                float boundary = h + wisps*.053 + wave*.042;
                float cut = lerp(-.42,1.51,_Spirit.y) - boundary;
                clip(cut);
                lit += (1-smoothstep(0,.13,cut))*_Star.rgb*2.8;
                lit = lerp(lit,1.45*_Star.rgb + _Rim.rgb,_Spirit.z*.82);
                return float4(lit * _Glow * clamp(2350*GetCurrentExposureMultiplier(),.8,1.32),
                    saturate(alpha)*smoothstep(0,.055,cut));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
