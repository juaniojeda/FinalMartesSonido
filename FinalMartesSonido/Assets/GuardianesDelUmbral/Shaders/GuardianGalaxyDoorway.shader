Shader "GuardianesDelUmbral/Galaxy Doorway"
{
    Properties
    {
        _Activation ("Passage opening", Range(0,1)) = 0
        _Intensity ("Nebula luminance", Float) = 2400
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode"="ForwardOnly" }
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Activation;
                float _Intensity;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1,311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }
            float Fbm(float2 p)
            {
                float f=0, amplitude=.5;
                [unroll] for(int i=0;i<5;i++){f+=Noise(p)*amplitude;p=mul(float2x2(.8,-.6,.6,.8),p)*2.03+13.7;amplitude*=.5;}
                return f;
            }
            float Stars(float2 uv,float scale,float offset,float t)
            {
                float2 grid=uv*scale, cell=floor(grid), local=frac(grid)-.5;
                float seed=Hash(cell+offset);
                float2 center=float2(Hash(cell+3.4),Hash(cell+8.1))*.66-.33;
                float d=length(local-center);
                float twinkle=.65+.35*sin(t*(1+seed*2)+seed*73);
                return smoothstep(.045,.004,d)*step(.955,seed)*twinkle;
            }
            float4 Frag(Varyings input) : SV_Target
            {
                float t=_Time.y;
                float2 p=(input.uv-.5)*2;
                p.y*=1.12;
                float radius=length(p);
                float a=atan2(p.y,p.x)+t*.085+radius*3.5;
                float2 spiral=float2(cos(a),sin(a))*radius;
                float n=Fbm(spiral*3.3+float2(t*.023,-t*.016));
                float dust=Fbm(spiral*8.1-float2(t*.04,0));
                float arms=pow(saturate(.5+.5*sin(a*3-radius*10+n*4)),3);
                float veil=smoothstep(.27,.85,n)*(.25+.75*arms);
                float3 color=float3(.003,.006,.026);
                float nebulaBand=smoothstep(.40,.62,dust);
                color+=lerp(float3(.62,.018,.39),float3(.018,.53,.61),nebulaBand)*veil*1.45;
                color+=float3(.46,.035,.42)*pow(saturate(1-radius),3)*.45;
                float core=exp(-radius*radius*43);
                color+=float3(.28,.7,1)*core*.62;
                float stars=Stars(input.uv+float2(t*.0008,0),48,2,t)+Stars(spiral*.22,34,18,t)*.6;
                color+=float3(.65,.86,1)*stars*1.7;
                float edge=smoothstep(.8,1.12,radius);
                color*=1-edge*.65;
                // Dormant stars remain visible through the roots; release reveals the full galaxy.
                color*=lerp(.18,1,_Activation)*_Intensity*GetCurrentExposureMultiplier();
                return float4(color,1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
