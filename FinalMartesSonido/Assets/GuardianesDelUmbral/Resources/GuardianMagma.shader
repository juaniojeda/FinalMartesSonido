Shader "GuardianesDelUmbral/Magma"
{
    Properties
    {
        _MainTex ("Costra y grietas", 2D) = "black" {}
        [HideInInspector] _DecodeHeat ("Decode heat", Float) = 0
        _Flood ("Avance de la lava", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        ZWrite On
        ZTest LEqual
        Cull Back

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float _DecodeHeat;
            float _Flood;
        CBUFFER_END

        struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 waves : TEXCOORD1;
            float shore : TEXCOORD2;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            float2 p = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
            float2 edge = min(input.uv, 1.0 - input.uv);
            float shore = smoothstep(0.0, 0.022, min(edge.x, edge.y));
            float3 phase = float3(dot(p, float2(4.7, 6.8)), dot(p, float2(-13.2, 3.4)), dot(p, float2(9.2, -17.3)));
            float3 waves = sin(phase + _Time.y * float3(0.83, -0.62, 1.27));

            // The quad faces local -Z. Its rim stays fixed and crests stop at the trigger top (Y = 0.11 m).
            input.positionOS.z += shore * smoothstep(0.36, 1.0, _Flood) * (0.020 - dot(waves, float3(0.016, 0.009, 0.005)));
            output.positionCS = TransformObjectToHClip(input.positionOS);
            output.uv = p;
            output.waves = waves;
            output.shore = shore;
            return output;
        }

        float Heat(float2 uv)
        {
            float value = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).r;
            // The original color texture stores the fissure mask in its red channel.
            return lerp(value, sqrt(value), _DecodeHeat);
        }

        // Open the hottest veins first. The front crosses from the player's bank
        // toward Aren, using exactly the same coverage in both HDRP passes.
        void OpenFissures(float2 uv)
        {
            if (_Flood >= 1.0) return;
            float front = (uv.y - _MainTex_ST.w) / _MainTex_ST.y;
            clip(Heat(uv) + 1.6 * _Flood - (1.05 + 0.45 * front));
        }
        ENDHLSL

        // HDRP uses the opaque depth prepass for intersections and atmospheric scattering.
        Pass
        {
            Name "DepthForwardOnly"
            Tags { "LightMode"="DepthForwardOnly" }
            Stencil { WriteMask 9 Ref 1 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment FragDepth
            #pragma multi_compile_fragment _ WRITE_MSAA_DEPTH
            #ifdef WRITE_MSAA_DEPTH
                float4 FragDepth(Varyings input) : SV_Target { OpenFissures(input.uv); return float4(input.positionCS.zzz, 1.0); }
            #else
                void FragDepth(Varyings input) { OpenFissures(input.uv); }
            #endif
            ENDHLSL
        }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode"="ForwardOnly" }
            Stencil { WriteMask 6 Ref 0 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings input) : SV_Target
            {
                OpenFissures(input.uv);
                float t = _Time.y;
                float2 p = input.uv;
                float3 w = input.waves;
                float2 drift = p + t * float2(0.012, -0.017);
                float2 flow = float2(Heat(p * 0.29 + t * float2(0.006, 0.008)),
                                     Heat(p.yx * 0.41 - t * float2(0.009, 0.003)));
                float2 warped = drift + 0.085 * flow + 0.024 * w.xy + 0.009 * w.z;
                float cracks = Heat(warped);
                float2 fineUV = mul(float2x2(2.23, -1.7, 1.7, 2.23), warped);
                float crust = Heat(fineUV + t * float2(-0.018, 0.026));
                float current = Heat(p * 0.67 + w.zx * 0.04 + t * float2(-0.023, 0.015));
                float heat = max(cracks + 0.22 * (crust - 0.3), crust * 0.58)
                           + 0.24 * (current - 0.3) + 0.055 * w.x - 0.14 * (1.0 - input.shore);
                heat = lerp(0.82, heat, smoothstep(0.20, 0.94, _Flood));

                float3 color = float3(0.021, 0.012, 0.009) * (0.5 + crust + 0.24 * w.y);
                color += float3(0.36, 0.012, 0.001) * smoothstep(0.16, 0.48, heat);
                color += float3(1.48, 0.15, 0.006) * smoothstep(0.40, 0.75, heat);
                color += float3(1.36, 0.69, 0.054) * smoothstep(0.66, 0.97, heat);
                color += float3(1.22, 0.84, 0.32) * smoothstep(0.93, 1.15, heat);
                // Calibrated for the forest's EV 11.2. Keep the hazard legible during volume blends.
                return float4(color * clamp(2350.0 * GetCurrentExposureMultiplier(), 0.65, 1.35), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
