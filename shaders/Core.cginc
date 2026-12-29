// The maths for corner shading and sharpening. It uses only what HLSL and GLSL share, so tests/shaders can run the
// same lines in a browser. The includer defines EyeDepth(uv), AoTap(uv) and ColorTap(uv).
//
// _Lens    xy: tangent of half the view angle, z: turns the pattern of samples when pictures are added up afterwards, w: unused
// _AoSize  xy: size of the corner shading target in pixels, zw: one divided by it
// _Ao      x: radius in meters, y: strength 0 to 1, z: pixels covered by one meter at one meter, w: far plane
// _Full    xy: size of the full picture, zw: one divided by it
// _Sharp   x: sharpness 0 to 1

float3 ViewPosition(float2 uv)
{
    float z = EyeDepth(uv);
    return float3((uv * 2.0 - 1.0) * _Lens.xy * z, z);
}

// Takes the nearer neighbour on each axis, so normals do not bend around the edge of a building.
float3 ViewNormal(float2 uv, float3 p)
{
    float2 step = _Full.zw;
    float3 l = ViewPosition(uv - float2(step.x, 0.0)), r = ViewPosition(uv + float2(step.x, 0.0));
    float3 d = ViewPosition(uv - float2(0.0, step.y)), u = ViewPosition(uv + float2(0.0, step.y));
    float3 dx = abs(r.z - p.z) < abs(p.z - l.z) ? r - p : p - l;
    float3 dy = abs(u.z - p.z) < abs(p.z - d.z) ? u - p : p - d;
    float3 n = cross(dy, dx);
    n = n / max(length(n), 1e-9);
    return dot(n, p) > 0.0 ? -n : n;
}

float PixelNoise(float2 pixel)
{
    return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
}

// Returns openness in x (1 is fully open) and the distance in y, which the blur needs.
float2 CornerShading(float2 uv)
{
    float3 p = ViewPosition(uv);
    if (p.z > _Ao.w * 0.98) return float2(1.0, p.z);

    float pixels = _Ao.x * _Ao.z / p.z;
    // Below a few pixels there is nothing to see but noise, so it fades out with distance.
    float fade = saturate((pixels - 1.5) / 3.0);
    if (fade <= 0.0) return float2(1.0, p.z);
    pixels = min(pixels, 90.0);
    float radius = pixels * p.z / _Ao.z;

    float3 n = ViewNormal(uv, p);
    float turn = PixelNoise(floor(uv * _AoSize.xy) + _Lens.z * 5.588238) * 6.2831853;
    // A depth value covers a whole pixel. The slack grows with the size of that pixel on a slanted surface.
    float slack = 0.02 + 0.8 * p.z / _Ao.z / radius;
    float sum = 0.0;
    for (int i = 0; i < 12; i++)
    {
        float along = (float(i) + 0.5) / 12.0;
        float angle = along * 6.2831853 * 5.0 + turn;
        float2 offset = float2(cos(angle), sin(angle)) * along * pixels;
        float2 at = uv + offset * _AoSize.zw;
        if (at.x < 0.0 || at.x > 1.0 || at.y < 0.0 || at.y > 1.0) continue;
        float3 v = (ViewPosition(at) - p) / radius;
        float near = dot(v, v);
        float inside = max(1.0 - near, 0.0);
        sum += inside * inside * max(dot(v, n) - slack, 0.0) / (near + 0.02);
    }
    float open = max(1.0 - sum * 6.0 / 12.0, 0.15);
    return float2(lerp(1.0, open, fade), p.z);
}

// How much of a neighbour's value to use: none across the edge of a building.
float SameSurface(float a, float b)
{
    // Following a slope can give a negative distance, which must not turn the exponent around.
    return exp(-abs(a - b) / (0.004 * max(a, 0.0) + 0.05));
}

float2 BlurCorners(float2 uv, float2 direction)
{
    float2 centre = AoTap(uv);
    // A road seen at a low angle changes distance from pixel to pixel. Follow that slope, so only real edges stop the blur.
    float ahead = AoTap(uv + direction * _AoSize.zw).y - centre.y, behind = centre.y - AoTap(uv - direction * _AoSize.zw).y;
    float slope = abs(ahead) < abs(behind) ? ahead : behind;
    float total = 1.0, value = centre.x;
    for (int i = 1; i <= 4; i++)
    {
        float2 offset = direction * _AoSize.zw * float(i);
        float reach = exp(-float(i * i) / 9.0);
        float2 a = AoTap(uv + offset), b = AoTap(uv - offset);
        float wa = reach * SameSurface(centre.y + slope * float(i), a.y), wb = reach * SameSurface(centre.y - slope * float(i), b.y);
        value += a.x * wa + b.x * wb;
        total += wa + wb;
    }
    return float2(value / total, centre.y);
}

// Picks among the four nearest half-size pixels by distance, so shading does not leak over edges.
float CornersAtFullSize(float2 uv)
{
    float z = EyeDepth(uv);
    if (z > _Ao.w * 0.98) return 1.0;
    float2 place = uv * _AoSize.xy - 0.5;
    float2 corner = (floor(place) + 0.5) * _AoSize.zw, part = frac(place);
    float2 a = AoTap(corner), b = AoTap(corner + float2(_AoSize.z, 0.0));
    float2 c = AoTap(corner + float2(0.0, _AoSize.w)), d = AoTap(corner + _AoSize.zw);
    float wa = (1.0 - part.x) * (1.0 - part.y) * SameSurface(z, a.y);
    float wb = part.x * (1.0 - part.y) * SameSurface(z, b.y);
    float wc = (1.0 - part.x) * part.y * SameSurface(z, c.y);
    float wd = part.x * part.y * SameSurface(z, d.y);
    // A wire can fall between all four depth samples. Leave it lit instead of shading it like the wall behind it.
    float total = wa + wb + wc + wd;
    return total < 1e-4 ? 1.0 : (a.x * wa + b.x * wb + c.x * wc + d.x * wd) / max(total, 1e-4);
}

float Brightness(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

// Corners lose sky light, not direct light. The two cannot be told apart here, so bright surfaces and lamps get less.
float3 ApplyCorners(float3 color, float open)
{
    float bright = Brightness(color);
    float amount = _Ao.y * (1.0 - 0.6 * saturate(bright / (bright + 0.6)));
    return color * lerp(1.0, open, amount);
}

// Contrast-adaptive sharpening after AMD's published CAS idea: flat areas and strong edges are left mostly alone.
float3 Sharpen(float2 uv)
{
    float3 e = ColorTap(uv);
    float3 b = ColorTap(uv - float2(0.0, _Full.w)), h = ColorTap(uv + float2(0.0, _Full.w));
    float3 d = ColorTap(uv - float2(_Full.z, 0.0)), f = ColorTap(uv + float2(_Full.z, 0.0));
    float3 low = min(e, min(min(b, h), min(d, f))), high = max(e, max(max(b, h), max(d, f)));
    float3 room = sqrt(saturate(min(low, 1.0 - high) / max(high, float3(1e-4, 1e-4, 1e-4))));
    float3 w = -room * lerp(0.0, 0.2, _Sharp.x);
    return saturate((e + (b + d + f + h) * w) / (1.0 + 4.0 * w));
}
