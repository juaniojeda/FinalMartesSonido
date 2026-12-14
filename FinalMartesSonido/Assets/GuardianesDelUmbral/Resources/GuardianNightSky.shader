Shader "Hidden/GuardianesDelUmbral/Noche del Concilio"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma vertex Vert
    #pragma editor_sync_compilation
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Sky/SkyUtils.hlsl"

    float _SkyIntensity;
    struct Input
    {
        uint vertexID : SV_VertexID;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };
    struct Pixel
    {
        float4 position : SV_POSITION;
        UNITY_VERTEX_OUTPUT_STEREO
    };
    Pixel Vert(Input v)
    {
        Pixel o;
        UNITY_SETUP_INSTANCE_ID(v);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        o.position = GetFullScreenTriangleVertexPosition(v.vertexID, UNITY_RAW_FAR_CLIP_VALUE);
        return o;
    }

    float3 Random(float3 p)
    {
        p = frac(p * float3(.1031,.1030,.0973));
        p += dot(p,p.yxz + 33.33);
        return frac((p.xxy+p.yzz)*p.zyx);
    }

    float Noise(float2 p)
    {
        float2 i = floor(p), f = frac(p);
        f = f*f*(3-2*f);
        float2 a = float2(Random(float3(i,1)).x, Random(float3(i+float2(1,0),1)).x);
        float2 b = float2(Random(float3(i+float2(0,1),1)).x, Random(float3(i+1,1)).x);
        return lerp(lerp(a.x,a.y,f.x),lerp(b.x,b.y,f.x),f.y);
    }

    float Veil(float2 uv)
    {
        float n = 0, amount = .52;
        [unroll] for(int i=0; i<5; i++)
        {
            n += amount*Noise(uv);
            uv = mul(float2x2(1.63,-1.23,1.23,1.63),uv)+3.71;
            amount *= .49;
        }
        return n;
    }

    // A thin slice through a 3D field of stars avoids seams and polar distortion.
    float3 Stars(float3 dir, float cells, float size, float time)
    {
        float3 p = dir*cells;
        float3 cell = floor(p);
        float3 offset = frac(p)-.18-.64*Random(cell);
        float3 seed = Random(cell+17.25);
        float r2 = dot(offset,offset);
        float width = size * (.56 + .67*seed.x);
        float core = exp(-r2/(width*width));
        float halo = .084*exp(-r2/(width*width*6));
        float glint = .82 + .18*sin(seed.z*104 + time*(.74 + 1.23*seed.y));
        float3 tint = lerp(float3(.45,.72,1),float3(1,.82,.60),seed.y*seed.y);
        return tint*(core + halo)*(.38 + 3.9*seed.x*seed.x)*glint;
    }

    float3 Night(float3 d, float time)
    {
        float altitude = saturate(d.y);
        float3 sky = lerp(float3(.054,.073,.185),float3(.002,.005,.026),smoothstep(-.12,.65,d.y));
        float2 plane = float2(d.x-.31*d.z,d.y+.26*d.z);
        float swirls = Veil(plane*5.6+7.3);
        float mist = Veil(plane*18.5 + .73*swirls);
        float across = dot(d,normalize(float3(-.51,1,-.60))) + (swirls-.50)*.33;
        float dust = exp(-26*across*across) * smoothstep(.27,.79,.59*swirls + .41*mist);
        float3 band = lerp(float3(.19,.066,.36),float3(.032,.255,.39),smoothstep(.27,.72,swirls));
        sky += band*dust*.83 + float3(.04,.007,.05)*mist*mist;
        float3 stars = Stars(d,42,.065,time)*1.35 + Stars(d,104,.091,time)*.67;
        stars += Stars(d,191,.113,time)*(.13+.75*dust);
        sky += stars*smoothstep(.015,.28,altitude);
        return sky * _SkyIntensity;
    }

    float4 Probe(Pixel input) : SV_Target
    {
        return float4(Night(-GetSkyViewDirWS(input.position.xy),0),1);
    }
    float4 Sky(Pixel input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float3 night = Night(-GetSkyViewDirWS(input.position.xy),_Time.y);
        return float4(night*GetCurrentExposureMultiplier(),1);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        ZWrite Off
        Cull Off
        Pass
        {
            ZTest Always
            HLSLPROGRAM
            #pragma fragment Probe
            ENDHLSL
        }
        Pass
        {
            ZTest LEqual
            HLSLPROGRAM
            #pragma fragment Sky
            ENDHLSL
        }
    }
    Fallback Off
}
