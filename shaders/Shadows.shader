// Takes the place of the pass in which Unity collects the shadows of the sun and moon for the whole picture. Unity softens every edge by the
// same few pixels of the shadow map. Here an edge is sharp where something meets the ground and gets softer with the distance to what casts
// it, because the sun is a disc and not a point.
Shader "Hidden/CS1_Visuals/Shadows"
{
    Properties { _ShadowMapTexture ("", any) = "" {} }
    CGINCLUDE
    #pragma target 5.0
    #include "UnityCG.cginc"
    #define SEARCH 12
    #define EDGE 16
    #define CORE 6

    UNITY_DECLARE_SHADOWMAP(_ShadowMapTexture);
    float4 _ShadowMapTexture_TexelSize;
    sampler2D_float _CameraDepthTexture;
    // x: half the width of a soft edge for each meter between the ground and what casts the shadow, y: the widest half edge in meters,
    // z: the narrowest one in shadow map pixels, w: turns the pattern of samples in every frame
    float4 _CS1VSoft;

    struct Corner { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
    struct Pixel { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 ray : TEXCOORD1; };

    Pixel vert(Corner v)
    {
        Pixel o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        // The far end of the line of sight. Unity's own rays do not follow a camera that is moved by a part of a pixel to smooth edges.
        float4 far = mul(unity_CameraInvProjection, float4(o.pos.x / o.pos.w, o.pos.y / o.pos.w * _ProjectionParams.x, 1, 1));
        o.ray = float3(far.xy, -far.z) / far.w;
        return o;
    }

    float3 PlaceAt(float2 uv, float3 ray) { return ray * Linear01Depth(tex2Dlod(_CameraDepthTexture, float4(uv, 0, 0)).r); }

    // Which of the four shadow maps holds this place, or 4 when it is too far away.
    int MapFor(float3 world, float z)
    {
    #if defined(SHADOWS_SINGLE_CASCADE)
        return 0;
    #elif defined(SHADOWS_SPLIT_SPHERES)
        float3 a = world - unity_ShadowSplitSpheres[0].xyz, b = world - unity_ShadowSplitSpheres[1].xyz;
        float3 c = world - unity_ShadowSplitSpheres[2].xyz, d = world - unity_ShadowSplitSpheres[3].xyz;
        bool4 inside = float4(dot(a, a), dot(b, b), dot(c, c), dot(d, d)) < unity_ShadowSplitSqRadii;
        return inside.x ? 0 : inside.y ? 1 : inside.z ? 2 : inside.w ? 3 : 4;
    #else
        bool4 inside = z < _LightSplitsFar;
        return inside.x ? 0 : inside.y ? 1 : inside.z ? 2 : inside.w ? 3 : 4;
    #endif
    }

    // The direction of the next sample. Steps of this size never line up.
    float2 Next(float2 turn) { return float2(turn.x * -0.7373688 - turn.y * 0.6754903, turn.x * 0.6754903 + turn.y * -0.7373688); }

    // Shares a value with the other pixels in a block of four, but not over the edge of a building. Each of them looked in other places.
    float Shared(float value, float2 half1)
    {
        value += half1.x * ddx_fine(value);
        return value + half1.y * ddy_fine(value);
    }

    float4 frag(Pixel i) : SV_Target
    {
        float3 p = PlaceAt(i.uv, i.ray);
        float3 world = mul(unity_CameraToWorld, float4(p, 1)).xyz;
        int map = MapFor(world, p.z);
        bool outside = map > 3;
        float4x4 toMap = unity_WorldToShadow[min(map, 3)];
        float3 at = mul(toMap, float4(world, 1)).xyz;
        // Shadow map widths and depth steps for each meter.
        float wide = length(toMap[0].xyz), deep = length(toMap[2].xyz), dot1 = _ShadowMapTexture_TexelSize.x / wide;

        // The way to the next pixel on the same surface. Takes the nearer neighbour on each side, so it holds at the edge of a building.
        float2 du = ddx(i.uv), dv = ddy(i.uv);
        float3 rx = ddx(i.ray), ry = ddy(i.ray);
        float3 l = PlaceAt(i.uv - du, i.ray - rx), r = PlaceAt(i.uv + du, i.ray + rx), d = PlaceAt(i.uv - dv, i.ray - ry), u = PlaceAt(i.uv + dv, i.ray + ry);
        float3 x = abs(r.z - p.z) < abs(p.z - l.z) ? r - p : p - l, y = abs(u.z - p.z) < abs(p.z - d.z) ? u - p : p - d;
        float2 jump = abs(float2(ddx_fine(p.z), ddy_fine(p.z))) - abs(float2(x.z, y.z)) * 1.5;
        float2 block = (0.5 - fmod(floor(i.pos.xy), 2)) * (jump < 0.05 + 0.001 * p.z);

        // How the surface leans away from the light, in meters of depth for each meter to the side.
        x = mul((float3x3)toMap, mul((float3x3)unity_CameraToWorld, x)) / float3(wide, wide, deep);
        y = mul((float3x3)toMap, mul((float3x3)unity_CameraToWorld, y)) / float3(wide, wide, deep);
        float area = x.x * y.y - x.y * y.x;
        float2 lean = float2(x.z * y.y - y.z * x.y, x.x * y.z - y.x * x.z) / (abs(area) < 1e-9 ? 1e-9 : area);
        float steep = length(lean);
        // Leaves and wires have no surface to follow, and a wall along the light leans without end.
        lean *= steep > 6 ? 0 : 1;
        float slack = 0.03 + dot1 * (0.35 + 0.5 * min(steep, 2));

    #if defined(SHADOWS_SINGLE_CASCADE)
        float2 low = 0, high = 1;
    #else
        // The four maps lie side by side in one texture.
        float2 low = floor(at.xy * 2) * 0.5 + _ShadowMapTexture_TexelSize.xy * 1.5, high = low + 0.5 - _ShadowMapTexture_TexelSize.xy * 3;
    #endif
    #if defined(UNITY_REVERSED_Z)
        float up = 1;
    #else
        float up = -1;
    #endif

        float noise = frac(52.9829189 * frac(dot(floor(i.pos.xy) + _CS1VSoft.w * 5.588238, float2(0.06711056, 0.00583715))));
        float2 start;
        sincos(noise * 6.2831853, start.y, start.x);
        float narrow = _CS1VSoft.z * dot1, widest = max(_CS1VSoft.y, narrow), sum = 0, found = 0;
        float2 turn = start;
        // What lies between this place and the light, and how far away is it? It can be a gutter or a tower, so the samples lie at all distances
        // from the middle, with as many close by as far out.
        [branch] if (!outside && widest > narrow * 1.2)
        {
            float grow = pow(max(widest / narrow, 1), 1.0 / SEARCH), far = narrow * pow(grow, noise);
            [loop] for (int k = 0; k < SEARCH; k++)
            {
                float2 to = turn * far;
                float here = _ShadowMapTexture.Load(int3(clamp(at.xy + to * wide, low, high) * _ShadowMapTexture_TexelSize.zw, 0)).r;
                float above = (here - at.z) * up / deep - dot(lean, to) * up - slack;
                // Something low can only shade this place from the side when it is right next to it.
                bool shades = above > 0 && far < above * _CS1VSoft.x + narrow;
                sum += shades ? above : 0;
                found += shades ? 1 : 0;
                turn = Next(turn);
                far *= grow;
            }
        }
        sum = Shared(sum, block);
        found = Shared(found, block);

        bool edge = found > 0.01;
        float size = edge ? clamp(sum / max(found, 0.01) * _CS1VSoft.x, narrow, widest) : narrow, lit = 0;
        int count = edge ? EDGE : CORE;
        turn = start;
        [branch] if (!outside)
        {
            [loop] for (int k = 0; k < count; k++)
            {
                float2 to = turn * sqrt((k + 0.5) / count) * size;
                lit += UNITY_SAMPLE_SHADOW(_ShadowMapTexture, float3(clamp(at.xy + to * wide, low, high), at.z + (dot(lean, to) + slack * up) * deep));
                turn = Next(turn);
            }
        }
        lit = outside ? 1 : Shared(lit / count, block);
        return lerp(_LightShadowData.r, 1, saturate(lit));
    }
    ENDCG

    // Unity picks the one it needs by this tag. All four do the same here.
    SubShader { Tags { "ShadowmapFilter" = "HardShadow" } Pass { ZWrite Off ZTest Always Cull Off
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_shadowcollector
        ENDCG } }
    SubShader { Tags { "ShadowmapFilter" = "HardShadow_FORCE_INV_PROJECTION_IN_PS" } Pass { ZWrite Off ZTest Always Cull Off
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_shadowcollector
        ENDCG } }
    SubShader { Tags { "ShadowmapFilter" = "PCF_5x5" } Pass { ZWrite Off ZTest Always Cull Off
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_shadowcollector
        ENDCG } }
    SubShader { Tags { "ShadowmapFilter" = "PCF_5x5_FORCE_INV_PROJECTION_IN_PS" } Pass { ZWrite Off ZTest Always Cull Off
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_shadowcollector
        ENDCG } }
    Fallback Off
}
