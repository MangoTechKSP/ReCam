Shader "Hidden/ReCam/Glints"
{
    Properties { _MainTex ("Frame", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Seeds, _Input;
        float4 _Grid, _Style, _Exclude;

        float3 sceneLight(float3 rgb)
        {
            rgb = clamp(rgb, 0, 65000);
            #if defined(UNITY_COLORSPACE_GAMMA)
            rgb = min(65000, rgb * rgb);
            #endif
            return rgb;
        }

        float brightness(float2 uv)
        {
            float3 c = sceneLight(tex2Dlod(_MainTex, float4(saturate(uv), 0, 0)).rgb);
            return dot(c,float3(.2126,.7152,.0722));
        }

        float4 locate(v2f_img i) : SV_Target
        {
            // Exactly 32 x 18 fragments, each probing a stable 8 x 8 lattice.
            float2 baseUV = floor(i.pos.xy) / _Grid.xy;
            float2 cell = 1 / (_Grid.xy * 8);
            float2 pick = 0;
            float top = 0, total = 0, count = 0;
            [loop] for (int y = 0; y < 8; ++y)
            {
                [unroll] for (int x = 0; x < 8; ++x)
                {
                    float2 uv = baseUV + (float2(x,y) + 0.5) * cell;
                    float l = brightness(uv);
                    total += l;
                    count += step(_Style.x, l);
                    pick = l > top ? uv : pick;
                    top = max(top, l);
                }
            }
            if (top < _Style.x || count > 18 || top < total * (1.65 / 64.0)) return 0;
            float2 centre = pick;
            [unroll] for (int k = 0; k < 9; ++k)
            {
                float2 uv = centre + float2(k % 3 - 1, k / 3 - 1) * cell * .42;
                float l = brightness(uv);
                pick = l > top ? uv : pick;
                top = max(top, l);
            }
            if (length((pick - _Exclude.xy) * float2(_Grid.z,1)) < _Exclude.z) return 0;
            // Suppress broad light sources, highlight edges and non-maxima.
            float blockers = 0;
            [unroll] for (int j = 0; j < 8; ++j)
            {
                float angle = j * 0.78539816;
                float l = brightness(pick + cell * 1.96 * float2(cos(angle),sin(angle)));
                blockers += l > top * 1.02 ? 3 : step(top * .77, l);
            }
            if (blockers >= 3) return 0;
            float ratio = max(0, top / _Style.x - 1);
            float response = _Style.w > .5 ? min(3, log2(1 + ratio)) : saturate(ratio * 12);
            return float4(pick, response, top);
        }

        struct Quad
        {
            float4 position : SV_POSITION;
            float2 offset : TEXCOORD0;
            nointerpolation float4 radiance : TEXCOORD1;
        };

        Quad scatter(uint id : SV_VertexID)
        {
            Quad output;
            output.position = float4(3,3,0,1);
            output.offset = 0;
            output.radiance = 0;
            uint index = id / 6;
            float2 slot = float2(index % (uint)_Grid.x, index / (uint)_Grid.x);
            float4 peak = tex2Dlod(_Seeds, float4((slot + .5) / _Grid.xy,0,0));
            if (peak.z <= 0) return output;
            // A spot straddling cells must emit a single group of rays.
            bool duplicate = false;
            [unroll] for (int k = 0; k < 9; ++k)
            {
                if (k == 4) continue;
                float2 other = slot + float2(k % 3 - 1, k / 3 - 1);
                if (any(other < 0) || any(other >= _Grid.xy)) continue;
                float4 nearby = tex2Dlod(_Seeds, float4((other + .5) / _Grid.xy,0,0));
                if (nearby.z <= 0 || length((nearby.xy - peak.xy) * _Grid.xy) > .6) continue;
                if (nearby.w > peak.w || (nearby.w == peak.w && k < 4)) duplicate = true;
            }
            if (duplicate) return output;
            float3 c = sceneLight(tex2Dlod(_Input, float4(peak.xy, 0, 0)).rgb);
            float3 hue = c / max(.0001, max(c.r,max(c.g,c.b)));
            uint v = id % 6;
            float2 corner = float2(v == 1 || v == 2 || v == 4 ? 1 : -1,
                                   v == 2 || v == 4 || v == 5 ? 1 : -1);
            float extent = clamp((.036 + .013 * peak.z) * _Grid.w, 5, 38);
            float2 ndc = 2 * (peak.xy + corner * extent / (_Grid.w * float2(_Grid.z,1))) - 1;
            #if UNITY_UV_STARTS_AT_TOP
            ndc.y = -ndc.y;
            #endif
            output.position = float4(ndc, 0, 1);
            output.offset = corner;
            output.radiance = float4(hue * _Style.y * peak.z * .52, extent);
            return output;
        }

        float4 glint(Quad i) : SV_Target
        {
            float r = length(i.offset);
            float angle = atan2(i.offset.y, i.offset.x + 1e-6) - .2094395;
            float frequency = .5 * _Style.z;
            float normal = abs(sin(angle * frequency)) * r / frequency;
            float decay = saturate(1 - r);
            float star = exp2(-normal * i.radiance.w * 2.6) * decay * decay;
            return float4(i.radiance.rgb * star, 0);
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment locate
            ENDCG
        }
        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex scatter
            #pragma fragment glint
            ENDCG
        }
    }
    Fallback Off
}
