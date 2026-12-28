float4 _Fast, _Morph, _Temporal;
float _Phase;
sampler2D _History;

float compressedLuma(float3 rgb)
{
    float l = max(0, brightness(rgb));
    return l / (1 + l);
}
float luma(float2 uv) { return compressedLuma(readScene(uv).rgb); }

float4 fragFast(v2f_img i) : SV_Target
{
    float2 p = i.uv;
    float2 dx = float2(pixelSize().x, 0), dy = float2(0, pixelSize().y);
    float4 base = readScene(p);
    float4 left = readScene(p - dx), right = readScene(p + dx);
    float4 bottom = readScene(p - dy), top = readScene(p + dy);
    float l = compressedLuma(left.rgb), r = compressedLuma(right.rgb);
    float b = compressedLuma(bottom.rgb), t = compressedLuma(top.rgb);
    float m = compressedLuma(base.rgb);
    float hi = max(m, max(max(l, r), max(b, t)));
    float lo = min(m, min(min(l, r), min(b, t)));
    float contrast = hi - lo;
    [branch] if (contrast < max(.016, hi * .09)) return base;
    float2 tangent = float2(t - b, l - r);
    float2 along = tangent / max(.01, max(abs(tangent.x), abs(tangent.y))) * pixelSize();
    float4 shortPair = .5 * (readScene(p + along * .5) + readScene(p - along * .5));
    float4 result = shortPair;
    if (_Fast.x < .5)
    {
        float4 longPair = .5 * (readScene(p + along * 1.4) + readScene(p - along * 1.4));
        float check = compressedLuma(longPair.rgb);
        if (check >= lo && check <= hi) result = lerp(shortPair, longPair, .35);
        float subpixel = saturate(abs(m - (l + r + b + t) * .25) / contrast);
        float4 average = (left + right + bottom + top) * .25;
        result = lerp(result, average, .32 * subpixel * subpixel);
    }
    if (_Fast.y > .5) result.a = base.a;
    return result;
}

// Subpixel morphology, 1x. Each edge is owned by the texel on its positive side.
float4 fragEdges(v2f_img i) : SV_Target
{
    float2 p = i.uv;
    float2 dx = float2(pixelSize().x, 0), dy = float2(0, pixelSize().y);
    float m = luma(p);
    float2 delta = abs(m - float2(luma(p - dx), luma(p - dy)));
    if (max(delta.x, delta.y) < _Morph.y) return 0;
    float2 opposite = abs(m - float2(luma(p + dx), luma(p + dy)));
    float dominant = max(max(delta.x, delta.y), max(opposite.x, opposite.y));
    return float4(step(max(_Morph.y, dominant * .45), delta), 0, 0);
}

// x = distance to this endpoint. y = signed crossing direction.
float2 endpoint(float2 p, float2 normal, float2 tangent, bool vertical, bool positive)
{
    float2 direction = positive ? tangent : -tangent;
    [loop] for (int j = 1; j <= (int)_Morph.x; ++j)
    {
        float2 q = p + j * direction;
        if (any(q < 0) || any(q > 1)) break;
        float2 edge = readMask(q).xy;
        float follows = vertical ? edge.x : edge.y;
        if (follows < .5)
        {
            float2 corner = positive ? q : q + tangent;
            float2 diff = readMask(corner).xy - readMask(corner - normal).xy;
            return float2((float)j - .5, vertical ? diff.y : diff.x);
        }
    }
    return float2(_Morph.x + .5, 0);
}

// Integrate a piecewise linear contour instead of a precomputed area texture.
float2 coverage(float2 p, bool vertical)
{
    float2 dx = float2(pixelSize().x, 0), dy = float2(0, pixelSize().y);
    float2 n = vertical ? dx : dy, t = vertical ? dy : dx;
    float2 lo = endpoint(p, n, t, vertical, false);
    float2 hi = endpoint(p, n, t, vertical, true);
    float lengthPx = lo.x + hi.x;
    float ramp = lo.x / lengthPx;
    float contour = lerp(lo.y, hi.y, ramp);
    if (lo.y == hi.y) contour *= abs(2 * ramp - 1);
    float cornerGuard = smoothstep(.5, 3, lengthPx);
    float area = .5 * contour * cornerGuard;
    return saturate(float2(area, -area));
}

float4 fragWeights(v2f_img i) : SV_Target
{
    float2 edge = readMask(i.uv).rg;
    float4 weights = 0;
    [branch] if (edge.x > .5) weights.xy = coverage(i.uv, true);
    [branch] if (edge.y > .5) weights.zw = coverage(i.uv, false);
    return weights;
}

float4 fragNeighbours(v2f_img i) : SV_Target
{
    float2 p = i.uv;
    float2 dx = float2(pixelSize().x, 0), dy = float2(0, pixelSize().y);
    float4 w = readMask(p);
    float2 h = float2(w.x, readMask(p + dx).y);
    float2 v = float2(w.z, readMask(p + dy).w);
    float2 offset = max(h.x, h.y) > max(v.x, v.y) ? dx * (h.y - h.x) : dy * (v.y - v.x);
    return readScene(p + offset);
}

float3 opponent(float3 rgb)
{
    return float3(dot(rgb, float3(.25, .5, .25)), (rgb.r - rgb.b) * .5, (rgb.g - .5 * (rgb.r + rgb.b)) * .5);
}
float3 fromOpponent(float3 c)
{
    return float3(c.x + c.y - c.z, c.x + c.z, c.x - c.y - c.z);
}

float4 fragTemporal(v2f_img i) : SV_Target
{
    float2 p = i.uv;
    float2 dx = float2(pixelSize().x, 0), dy = float2(0, pixelSize().y);
    float4 base = readScene(p);
    float2 v;
    if (!tryVelocity(p, v)) return base;
    float2 prevUV = p - v;
    if (any(prevUV <= 0) || any(prevUV >= 1)) return base;
    float3 m = opponent(base.rgb);
    float3 l = opponent(readScene(p - dx).rgb), r = opponent(readScene(p + dx).rgb);
    float3 b = opponent(readScene(p - dy).rgb), t = opponent(readScene(p + dy).rgb);
    float3 lo = min(m, min(min(l, r), min(b, t)));
    float3 hi = max(m, max(max(l, r), max(b, t)));
    // World-space layers composited underneath this camera do not share its
    // motion texture. Fall back to current-frame coverage on camera moves.
    if (_Principal.z > .5 && metres(p) >= _View.w * .9999)
    {
        float3 local = .25 * (l + r + t + b);
        return float4(max(0, fromOpponent(lerp(m, local, .15))), base.a);
    }
    float3 prev = opponent(tex2Dlod(_History, float4(prevUV, 0, 0)).rgb);
    // Clip along the centre-to-history vector to preserve hue in high contrast edges.
    float3 centre = (lo + hi) * .5;
    float3 delta = prev - centre;
    float3 ratio = abs(delta) / max((hi - lo) * .5, .001);
    float error = max(ratio.x, max(ratio.y, ratio.z));
    float3 clipped = centre + delta / max(1, error);
    float motion = saturate(length(v * _MainTex_TexelSize.zw) * .25);
    float blend = lerp(_Temporal.x, _Temporal.y, motion) / max(1, error * .5);
    // High dynamic range flame, beacon and silhouette transitions can remain
    // inside the neighbourhood box. Discard their history as luminance diverges.
    float reactive = abs(m.x - prev.x) / (.05 + max(abs(m.x), abs(prev.x)));
    blend *= 1 - smoothstep(.28, .85, reactive);
    // Sample in image space. Jittering one KSP projection independently would misalign
    // the scaled-space camera, near camera, world-space atmosphere and sunlight occlusion.
    float2 jitter = (frac((_Phase + .5) * float2(.625, .125)) - .5) * pixelSize() * _Temporal.w;
    float3 raw = opponent(readScene(p + jitter).rgb);
    float3 highPass = m - (l + r + b + t) * .25;
    float3 current = clamp(lerp(m, raw, .65) + highPass * (.35 * _Temporal.z), lo, hi);
    float3 result = fromOpponent(lerp(current, clipped, blend));
    return float4(max(0, result), base.a);
}
