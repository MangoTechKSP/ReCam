// _MainTex always carries the original camera image. _Scene advances with the colour chain.
sampler2D _MainTex, _Scene, _Mask, _Smoothness, _CameraMotionVectorsTexture;
UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
float4 _MainTex_TexelSize, _View, _AO, _AOShape, _AOTint, _AOTolerance, _MaskSize;
float4 _Ray, _Reflection, _Lens, _Shutter, _Principal;
float _Ortho;

float2 pixelSize() { return abs(_MainTex_TexelSize.xy); }
float4 readScene(float2 uv) { return tex2Dlod(_Scene, float4(saturate(uv), 0, 0)); }
float4 readMask(float2 uv) { return tex2Dlod(_Mask, float4(saturate(uv), 0, 0)); }
float brightness(float3 rgb) { return dot(rgb, float3(.2126, .7152, .0722)); }

float2 cameraUV(float2 uv)
{
    #if UNITY_UV_STARTS_AT_TOP
        if (_MainTex_TexelSize.y < 0) uv.y = 1 - uv.y;
    #endif
    return saturate(uv);
}

bool tryVelocity(float2 uv, out float2 v)
{
    v = tex2Dlod(_CameraMotionVectorsTexture, float4(cameraUV(uv), 0, 0)).xy;
    #if UNITY_UV_STARTS_AT_TOP
        if (_MainTex_TexelSize.y < 0) v.y = -v.y;
    #endif
    // A missing vector is not evidence that this pixel was stationary.
    return all(abs(v) <= 1);
}

float metres(float2 uv)
{
    float z = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(cameraUV(uv), 0, 0));
    #if !defined(UNITY_REVERSED_Z)
        z = 1 - z;
    #endif
    // Keep reversed-Z precision for KSP's long clip ranges. Avoid 1 - (1 - z).
    if (_Ortho > .5) return lerp(_View.w, _View.z, z);
    return _View.z / lerp(_View.z / _View.w, 1, z);
}

float3 atDepth(float2 uv, float z)
{
    return float3((uv - .5 - _Principal.xy) * _View.xy * lerp(z, 1, _Ortho), z);
}

float2 projectPoint(float3 p)
{
    return .5 + _Principal.xy + p.xy / (_View.xy * lerp(p.z, 1, _Ortho));
}

// Reconstruct from the nearest depth differences to avoid fitting across the vessel silhouette.
float3 shortTangent(float2 uv, float3 p, float2 du)
{
    float a = metres(uv - du), b = metres(uv + du);
    return abs(a - p.z) < abs(b - p.z) ? p - atDepth(uv - du, a) : atDepth(uv + du, b) - p;
}

float3 surfaceNormal(float2 uv, float3 p)
{
    float3 a = shortTangent(uv, p, float2(pixelSize().x, 0));
    float3 b = shortTangent(uv, p, float2(0, pixelSize().y));
    float3 n = cross(b, a);
    return n * rsqrt(max(1e-30, dot(n, n)));
}

float2 spiralStep(float2 v)
{
    // Golden-angle progression. The recurrence replaces a sin/cos pair per sample.
    return float2(-.737369 * v.x - .675490 * v.y, .675490 * v.x - .737369 * v.y);
}

float4 fragObscurance(v2f_img i) : SV_Target
{
    float2 uv = i.uv;
    float z = metres(uv);
    float logZ = log2(max(z, 1e-6));
    if (z > _View.w * .9999) return float4(0, logZ, 0, 0);
    float2 span = _View.xy * lerp(z, 1, _Ortho);
    float radius = _AO.x;
    float footprint = span.y * pixelSize().y;
    if (_AO.w > .5) radius = max(radius, footprint * 14) * sqrt(_AOShape.x);
    if (radius < footprint * .5) return float4(0, logZ, 0, 0);
    float3 p = atDepth(uv, z);
    float3 n = surfaceNormal(uv, p);
    // ZBias is measured in normalized depth-buffer units. Convert a shift
    // towards the eye to its local distance before comparing sample heights.
    float stepZ = _AOShape.y * (1 / _View.z - 1 / _View.w) * z;
    float bias = lerp(z * stepZ / (1 + stepZ), _AOShape.y * (_View.w - _View.z), _Ortho);
    if (bias >= radius * sqrt(_AOShape.x)) return float4(0, logZ, 0, 0);
    float invRadiusSq = rcp(radius * radius * _AOShape.x);
    float2 reach = min(radius / span, pixelSize() * 160);
    float2 dir = float2(.93, .36756);
    float occ = 0;
    int taps = (int)_AO.z;
    [loop] for (int j = 0; j < taps; ++j)
    {
        float k = (j + .5) / taps;
        // Multi-scale covers near contacts and broad occluders in logarithmic rings.
        float r = _AO.w > .5 ? exp2(4 * k - 4) : sqrt(k);
        float2 q = saturate(uv + dir * reach * r);
        float3 d = atDepth(q, metres(q)) - p;
        float sq = dot(d, d);
        float facing = saturate((dot(d, n) - bias) * rsqrt(max(sq, 1e-12)));
        float falloff = saturate(1 - sq * invRadiusSq);
        occ += facing * falloff;
        dir = spiralStep(dir);
    }
    occ = saturate(occ * (3.8 / taps) - (1 - _AOTolerance.x) * .016);
    return float4(occ, logZ, 0, 0);
}

float4 fragApplyObscurance(v2f_img i) : SV_Target
{
    float4 scene = readScene(i.uv);
    float z = metres(i.uv);
    if (z > _View.w * .9999) return scene;
    float logZ = log2(max(z, 1e-6));
    float2 cell = i.uv * _MaskSize.xy - .5;
    float2 centre = (floor(cell) + .5) * _MaskSize.zw;
    float sum = 0, weights = .001;
    [unroll] for (int j = 0; j < 4; ++j)
    {
        float2 corner = float2(j & 1, j >> 1);
        float2 mask = readMask(centre + corner * _MaskSize.zw).rg;
        float2 delta = abs(corner - frac(cell));
        float2 w = max(.02, 1 - delta * lerp(.65, 1, _AOTolerance.y));
        float weight = w.x * w.y * exp2(-abs(mask.g - logZ) * lerp(8, 90, _AOTolerance.z));
        sum += weight * mask.r;
        weights += weight;
    }
    // Post-composite approximation of indirect contribution, protecting highlights and flame.
    float ambient = 1 / (1 + 3 * max(0, brightness(scene.rgb)));
    float strength = lerp(1, lerp(ambient, 1, _AOShape.w), _AOShape.z);
    float attenuation = saturate(sum / weights * _AO.y * strength);
    scene.rgb *= lerp(1, saturate(_AOTint.rgb), attenuation);
    return scene;
}

float4 fragSmoothness(v2f_img i) : SV_Target
{
    float smoothness = tex2D(_MainTex, i.uv).a;
    return float4(smoothness, 0, 0, 1);
}

float4 fragReflection(v2f_img i) : SV_Target
{
    float z = metres(i.uv);
    if (z > _View.w * .9999) return 0;
    float gloss = _Reflection.y > .5 ? tex2Dlod(_Smoothness, float4(cameraUV(i.uv), 0, 0)).r : .55;
    if (gloss < .08) return 0;
    float3 p = atDepth(i.uv, z);
    float3 n = surfaceNormal(i.uv, p);
    float3 view = normalize(lerp(p, float3(0, 0, 1), _Ortho));
    float3 dir = reflect(view, n);
    float footprint = _View.y * lerp(z, 1, _Ortho) * pixelSize().y;
    float thickness = max(.002, footprint) * _Ray.y;
    float3 start = p + n * max(.002, footprint * 2);
    int steps = (int)_Ray.x;
    float endDistance = _Ray.z;
    if (dir.z < -.0001) endDistance = min(endDistance, (_View.z - start.z) / dir.z);
    if (dir.z > .0001) endDistance = min(endDistance, (_View.w - start.z) / dir.z);
    if (endDistance <= footprint * 2) return 0;
    float oldDistance = footprint;
    [loop] for (int j = 1; j <= steps; ++j)
    {
        float k = (float)j / steps;
        float travel = lerp(footprint * 2, endDistance, k * k);
        float3 pointOnRay = start + travel * dir;
        float2 uv = projectPoint(pointOnRay);
        if (any(uv < 0) || any(uv > 1)) break;
        float surface = metres(uv);
        float delta = pointOnRay.z - surface;
        if (surface < _View.w * .9999 && delta > 0 && delta < thickness + travel - oldDistance)
        {
            // Refine a possible crossing before accepting the material thickness test.
            float lo = oldDistance, hi = travel, error = delta;
            [unroll] for (int j2 = 0; j2 < 4; ++j2)
            {
                float m = .5 * (lo + hi);
                float3 q = start + m * dir;
                float sampleZ = metres(projectPoint(q));
                if (sampleZ < _View.w * .9999 && q.z > sampleZ)
                {
                    hi = m;
                    error = q.z - sampleZ;
                }
                else lo = m;
            }
            float3 hit = start + hi * dir;
            float2 hitUV = projectPoint(hit);
            if (error >= 0 && error < thickness)
            {
                float2 border = min(hitUV, 1 - hitUV);
                float coverage = saturate(min(border.x, border.y) / max(.0001, _Reflection.x * .24));
                float grazing = 1 - saturate(-dot(view, n));
                float fresnel = .05 + .95 * grazing * grazing * grazing * grazing * grazing;
                float fade = saturate((1 - hi / _Ray.z) / max(.0001, _Ray.w));
                float a = gloss * gloss * fresnel * coverage * fade;
                return float4(readScene(hitUV).rgb * a, a);
            }
        }
        oldDistance = travel;
    }
    return 0;
}

float4 fragApplyReflection(v2f_img i) : SV_Target
{
    float4 scene = readScene(i.uv);
    float4 hit = readMask(i.uv);
    if (metres(i.uv) < _View.w * .9999) scene.rgb = scene.rgb * (1 - hit.a) + hit.rgb;
    return scene;
}

float circle(float z)
{
    return clamp((1 - _Lens.x / max(z, .0001)) * _Lens.y, -_Lens.w, _Lens.w);
}

float4 fragLens(v2f_img i) : SV_Target
{
    float4 base = readScene(i.uv);
    float z = metres(i.uv);
    float radius = abs(circle(z));
    if (radius < .45) return base;
    float2 dir = float2(1, 0);
    float3 sum = base.rgb;
    float weight = 1;
    int count = (int)_Lens.z;
    [loop] for (int j = 0; j < count; ++j)
    {
        float distancePx = radius * sqrt((j + .5) / count);
        float2 q = i.uv + dir * distancePx * pixelSize();
        float depth = metres(q);
        float coc = circle(depth);
        // A farther sample cannot cross a near silhouette. A nearer sample must reach the pixel.
        float w = depth > z * 1.03 ? 0 : saturate(1 + abs(coc) - distancePx);
        sum += readScene(q).rgb * w;
        weight += w;
        dir = spiralStep(dir);
    }
    return float4(lerp(base.rgb, sum / weight, smoothstep(.45, 1.4, radius)), base.a);
}

float4 fragShutter(v2f_img i) : SV_Target
{
    float4 base = readScene(i.uv);
    float2 v;
    if (!tryVelocity(i.uv, v)) return base;
    float2 span = v * _Shutter.x;
    float2 pixels = span * _MainTex_TexelSize.zw;
    float speedSq = dot(pixels, pixels);
    // A one-tap shutter only resamples the centre. Skip depth and the loop.
    [branch] if (speedSq <= 1) return base;
    float speed = sqrt(speedSq);
    span *= min(1, 96 / speed);
    int count = (int)min(_Shutter.y, ceil(speed));
    float z = metres(i.uv);
    // Odd counts have a centre tap already in hand. Preserve its weight
    // without fetching either colour or depth again.
    int pairs = count >> 1;
    float weight = 1 + (count & 1);
    float3 sum = base.rgb * weight;
    float2 stepUV = span / count;
    float invDepth = 8 / max(z, .0001);
    [loop] for (int j = 0; j < pairs; ++j)
    {
        float2 offset = stepUV * (.5 * (count - 1) - j);
        float2 a = i.uv - offset, b = i.uv + offset;
        float2 w = saturate(1 - abs(float2(metres(a), metres(b)) - z) * invDepth);
        sum += readScene(a).rgb * w.x + readScene(b).rgb * w.y;
        weight += w.x + w.y;
    }
    return float4(sum / weight, base.a);
}
