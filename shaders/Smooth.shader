// Smooth edges. For every picture the camera is moved by a part of a pixel, and this adds the new picture to the ones before. An edge then
// gets as many steps as there are pictures, thin wires stop flickering, and the grain of soft shadows disappears.
// The older pictures follow the camera. What they show too much of, for example a car that has driven on, is cut away.
// Lines and colors of the game's tools often look nearly like the ground below them, so they are compared on their own.
Shader "Hidden/CS1_Visuals/Smooth"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            Texture2D _MainTex, _CS1VBefore;
            Texture2D<float> _CameraDepthTexture, _CS1VChanged;
            SamplerState sampler_CS1VBefore;
            // _Full: size of the picture and one divided by it. _CS1VMove: from what the camera sees now to what it saw before.
            // _CS1VLens: tangent of half the view angle, now and before. _CS1VShift: xy: how far the picture is moved, where the screen is
            // 2 wide, z: how many pictures to add up when nothing moves, w: how many when the camera moves
            // _CS1VChanged: where a tool has moved on or has just come, from the second pass. Black when there is nothing to compare
            float4 _Full, _CS1VLens, _CS1VShift;
            float4x4 _CS1VMove;

            // Compares colors about as the eye does, with the brightness on its own.
            float3 Eye(float3 c)
            {
                c = sqrt(max(c, 0));
                return float3(dot(c, float3(0.25, 0.5, 0.25)), dot(c, float3(0.5, 0, -0.5)), dot(c, float3(-0.25, 0.5, -0.25)));
            }

            float3 Light(float3 e)
            {
                float3 c = max(float3(e.x + e.y - e.z, e.x + e.z, e.x - e.y - e.z), 0);
                return c * c;
            }

            float4 Before(float2 uv) { return _CS1VBefore.SampleLevel(sampler_CS1VBefore, uv, 0); }

            // Reads between pixels without the blur of a plain average, and a little sharper than usual because it happens again in every picture.
            // Five reads give nearly the same as the full sixteen.
            float3 Between(float2 uv)
            {
                float2 at = uv * _Full.xy, middle = floor(at - 0.5) + 0.5, f = at - middle;
                float2 a = -0.65 * f * (1 - f * (2 - f)), b = 1 + f * f * (1.35 * f - 2.35), c = f * (0.65 + f * (1.7 - 1.35 * f)), d = -0.65 * f * f * (1 - f), bc = b + c;
                float2 p0 = (middle - 1) * _Full.zw, p3 = (middle + 2) * _Full.zw, p12 = (middle + c / bc) * _Full.zw;
                float4 sum = float4(Before(float2(p12.x, p0.y)).rgb, 1) * (bc.x * a.y) + float4(Before(float2(p0.x, p12.y)).rgb, 1) * (a.x * bc.y)
                    + float4(Before(p12).rgb, 1) * (bc.x * bc.y) + float4(Before(float2(p3.x, p12.y)).rgb, 1) * (d.x * bc.y) + float4(Before(float2(p12.x, p3.y)).rgb, 1) * (bc.x * d.y);
                return max(sum.rgb / sum.a, 0);
            }

            // How far outside the box a color lies, where 1 is the edge of the box.
            float Outside(float3 e, float3 middle, float3 half1)
            {
                float3 far = abs(e - middle) / half1;
                return max(far.x, max(far.y, far.z));
            }

            // Whether a place has long looked like the box.
            bool Calm(int2 at, float3 middle, float3 half1)
            {
                float4 old = _CS1VBefore.Load(int3(clamp(at, 0, int2(_Full.xy) - 1), 0));
                return old.a >= 8 && Outside(Eye(old.rgb), middle, half1) <= 1;
            }

            float4 frag(v2f_img i) : SV_Target
            {
                int2 at = int2(i.uv * _Full.xy), last = int2(_Full.xy) - 1;
                float2 shift = _CS1VShift.xy * 0.5 * _Full.xy;
                float3 now = 0, soft = 0, sum = 0, squares = 0, low = 1e9, high = -1e9;
                float nearest = 0, total = 0;
                float changed = 0;
                [unroll] for (int k = 0; k < 9; k++)
                {
                    int2 to = int2(k % 3 - 1, k / 3 - 1);
                    int3 p = int3(clamp(at + to, 0, last), 0);
                    float3 c = _MainTex.Load(p).rgb, e = Eye(c);
                    float2 off = to + shift;
                    float weight = exp(-2.3 * dot(off, off)), z = _CameraDepthTexture.Load(p);
                #if !defined(UNITY_REVERSED_Z)
                    z = 1 - z;
                #endif
                    nearest = max(nearest, z);
                    if (k == 4) now = c;
                    soft += c * weight; total += weight;
                    sum += e; squares += e * e;
                    low = min(low, e); high = max(high, e);
                    changed = max(changed, _CS1VChanged.Load(p));
                }
                soft /= total;
                sum /= 9;

                // Where was this before the camera moved? The nearest thing decides, so the edge of a building moves with the building.
            #if !defined(UNITY_REVERSED_Z)
                nearest = 1 - nearest;
            #endif
                float z = LinearEyeDepth(nearest);
                float2 here = i.uv * 2 - 1 + _CS1VShift.xy;
                float3 there = mul(_CS1VMove, float4(here * _CS1VLens.xy * z, z, 1)).xyz;
                float2 move = (there.xy / (max(there.z, 1e-3) * _CS1VLens.zw) - here) * 0.5, from = i.uv + move;
                float pixels = length(move * _Full.xy), moving = saturate(pixels * 4 - 0.1);

                float count = 0;
                float3 before = 0;
                [branch] if (all(from > 0) && all(from < 1))
                {
                    if (pixels < 0.02) { float4 old = _CS1VBefore.Load(int3(at, 0)); before = old.rgb; count = old.a; }
                    else { before = Between(from); count = Before(from).a; }
                    count *= 1 - changed;
                }
                count = min(count, lerp(_CS1VShift.z, _CS1VShift.w, moving));

                // The colors around this place right now form a box. An older color outside it belongs to something that is gone.
                float3 spread = sqrt(max(squares / 9 - sum * sum, 0));
                float3 middle = lerp((low + high) * 0.5, sum, moving), half1 = lerp((high - low) * 0.5, spread * 1.25, moving) + 0.006;
                float3 eye = Eye(before);
                float far = Outside(eye, middle, half1);
                [branch] if (far > 1 && count > 0)
                {
                    // Wires and fences are thinner than a pixel, so many pictures miss them. What lies on both sides has not changed then.
                    bool thin = false;
                    [branch] if (moving == 0)
                        thin = (Calm(at + int2(2, 0), middle, half1) && Calm(at - int2(2, 0), middle, half1)) || (Calm(at + int2(0, 2), middle, half1) && Calm(at - int2(0, 2), middle, half1))
                            || (Calm(at + int2(2, 2), middle, half1) && Calm(at - int2(2, 2), middle, half1)) || (Calm(at + int2(2, -2), middle, half1) && Calm(at - int2(2, -2), middle, half1));
                    if (!thin)
                    {
                        before = Light(middle + (eye - middle) / far);
                        count = lerp(count, min(count, 1), saturate((far - 1) * 0.5));
                    }
                }
                // One picture alone has steps along its edges, so a new place starts out a little soft.
                now = lerp(soft, now, saturate(count * 0.25));
                return float4(lerp(before, now, 1 / (count + 1)), count + 1);
            }
            ENDCG }

        // Compares what the tools draw now with what they drew in the picture before.
        Pass { CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            Texture2D _CS1VTools, _CS1VToolsBefore;
            Texture2D<float> _CameraDepthTexture;
            // See the first pass.
            float4 _Full, _CS1VLens, _CS1VShift;
            float4x4 _CS1VMove;

            float4 frag(v2f_img i) : SV_Target
            {
                int2 at = int2(i.uv * _Full.xy), last = int2(_Full.xy) - 1;
                float z = LinearEyeDepth(_CameraDepthTexture.Load(int3(at, 0)));
                float2 here = i.uv * 2 - 1 + _CS1VShift.xy;
                float3 there = mul(_CS1VMove, float4(here * _CS1VLens.xy * z, z, 1)).xyz;
                float2 move = (there.xy / (max(there.z, 1e-3) * _CS1VLens.zw) - here) * 0.5;
                int2 from = int2(floor((i.uv + move) * _Full.xy));
                float4 low = 1, high = 0, lowBefore = 1, highBefore = 0, now = 0, before = 0;
                [unroll] for (int k = 0; k < 9; k++)
                {
                    int2 to = int2(k % 3 - 1, k / 3 - 1);
                    float4 a = _CS1VTools.Load(int3(clamp(at + to, 0, last), 0)), b = _CS1VToolsBefore.Load(int3(clamp(from + to, 0, last), 0));
                    low = min(low, a); high = max(high, a); lowBefore = min(lowBefore, b); highBefore = max(highBefore, b);
                    if (k == 4) { now = a; before = b; }
                }
                // Edges may be off by a pixel, because the camera moves by a part of one for every picture.
                float4 other = max(max(before - high, low - before), max(now - highBefore, lowBefore - now));
                return saturate((max(max(other.r, other.g), max(other.b, other.a)) - 0.008) * 40);
            }
            ENDCG }
    }
    Fallback Off
}
