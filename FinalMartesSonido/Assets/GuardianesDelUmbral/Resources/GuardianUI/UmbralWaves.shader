Shader "Hidden/Guardianes/UmbralWaves"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Age, _Framed;

            // A narrow crest and a falling, softly lit curtain on one side.
            float ribbon(float d)
            {
                return .9 * exp2(-abs(d) * 100.) + .39 * exp2(-abs(d) * 19.)
                    + .40 * exp2(-abs(d) * (d < 0 ? 6. : 32.));
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                float x = uv.x, y = uv.y;
                float t = _Age;
                float2 edge = min(uv, 1.-uv);
                float alpha = 1.;
                if (_Framed > .5)
                {
                    // Clip against the inner edge of the idle button, including its two points.
                    float side = edge.x * 768.;
                    float centre = abs(y - .5) * 149.8;
                    float bevel = min(40., 5. + centre);
                    float2 inset = float2(side - bevel, edge.y * 149.8 - 8.);
                    alpha = smoothstep(-.85, .85, min(inset.x,inset.y));
                    edge = saturate(inset / float2(690.,134.));
                    y = (y * 149.8 - 8.) / 134.;
                }
                float drift = sin(1.4*t + 4.*x);
                float v = .11*sin(6.*x - 1.75*t) + .047*sin(12.*x + 2.1*t + y);
                float u = x - .155*y - .033*sin(3.*y+1.3*t) - .024*sin(5.*y-t);
                float sweep = frac(.29*t + .005) * 1.7 - .36;
                float beams = ribbon(u - sweep) + .4*ribbon(u - sweep + .06);
                beams += .55*ribbon(u - .66 - .09*drift) + .45*ribbon(u - .04 + .05*drift);
                float fold = y - .19 - v - .21*pow(abs(2.*x-1.),2.);
                float silk = ribbon(fold * .41) * (.57 + .43*cos(x*7.+t*2.));
                silk += .42*ribbon((y - .11 + .68*v - .06*cos(t*2.+x*10.))*.6);
                float rim = exp2(-edge.y*15.) + .6*exp2(-edge.x*55.);
                float pulse = .78 + .22*cos(t*2.2 + x*5.);
                // Match the lobby's moss-green primary button and its warm gold frame.
                float3 col = float3(.092,.136,.067) + float3(.075,.135,.055)*(1.-y + .24*drift);
                float3 leaf = float3(.32,.64,.205);
                col += leaf * (pulse * rim * .69 + .52*silk + .64*beams);
                col += float3(.68,.79,.42) * max(0., beams + .45*silk - .94);
                // Keep a band of contrast for short and long labels.
                col *= .48 + .52*smoothstep(.02,.39,abs(y-.5));

                float lane = floor(x*13.);
                float seed = frac(sin(lane*713.61+1.)*4312.7);
                float rise = frac(t*(.23+.21*seed)+seed*7.);
                float2 star = float2((frac(x*13.)-.5-.22*sin(4.*rise+seed*12.))*.4,y-rise);
                col += float3(.91,.95,.62) * sin(rise*UNITY_PI) * exp2(-dot(star,star)*2350.);
                col = saturate(col);
                #ifndef UNITY_COLORSPACE_GAMMA
                    col = GammaToLinearSpace(col);
                #endif
                return float4(col, alpha * smoothstep(0.,.13,_Age));
            }
            ENDCG
        }
    }
}
