// The color of the game's sky and haze, and pictures of a sky that lie over it. What is seen and what is mirrored both use this, so they fit.

// The game tells all its shaders about air, dust, sun, night sky and haze in every frame.
float3 _BetaR, _BetaM, _MieConst, _MiePhase_g, _SunDir;
float4 _SkyMultiplier, _NightZenithColor, _NightHorizonColor, _ColorCorrection, _FogParams1, _FogPollutionParams;

// One picture for the day and one for the night, from src/Visuals/Skies.cs.
samplerCUBE _CS1VDay, _CS1VNight;
// x, y: cosine and sine of how far it is turned, z: how bright, w: how much of it shows.
float4 _CS1VDayPlace, _CS1VNightPlace;
// x: 1 for white clouds on black, y: the small copy that tells how bright a wide part of the sky is, z: the copy that is as wide as what is mirrored.
float4 _CS1VDayKind, _CS1VNightKind;
// The color of the light on clear sky and on clouds. w: how dark it is, and for clouds alone how much brighter they are near the sun.
float4 _CS1VDayClear, _CS1VNightClear, _CS1VDayClouds, _CS1VNightClouds;
// For a photo while the sun is high. x: how far the colors of the middle of the day take the place of its own, y: how bright the player wants it,
// z: wide parts of it that are darker than this get more light, w: clouds as bright as this are in the sun.
float4 _CS1VDayHigh, _CS1VNightHigh;

// The game's color of the sky. The way is how high above the horizon it is, which decides how much air lies in between.
float3 Air(float3 d, float way, float glare)
{
    float air = 8 / way, dust = 1.2 / way, sun = dot(d, _SunDir);
    float3 night = _NightZenithColor.rgb * air;
    night *= 2 - night;
    float3 through = exp(-(_BetaR * air + _BetaM * dust));
    float3 light = _SkyMultiplier.x * (1 - through - through * night) + through * night;
    float3 glow = dust * glare * light / max(light.r, 1e-6) * _MieConst * _MiePhase_g.x * pow(max(_MiePhase_g.y - _MiePhase_g.z * sun, 1e-6), -1.5);
    float3 sum = (0.75 * light + glow) * (1 + sun * sun) * _SkyMultiplier.y + night * _NightHorizonColor.rgb;
    return pow(max((1 - exp(-sum)) * _ColorCorrection.x, 0), _ColorCorrection.y);
}

float3 Haze(float3 d) { return Air(d, _FogParams1.y, _FogParams1.z); }

float Brightness(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

// A photo has been through a camera, and the game sends its picture through something very similar at the end. This is the light that comes out
// of it as the photo shows it.
float3 Opened(float3 c)
{
    float l = min(Brightness(c), 1);
    return c * (0.9 + 1.5 * l) / (1 - 0.6 * l);
}

// 0 for white and all warm colors, 1 for the deepest blue.
float Blue(float3 c) { return saturate((c.b - c.r) / max(c.b, 1e-4)); }

// 0 where the sky is clear and blue, 1 where there are clouds.
float Covered(float3 c) { return 1 - smoothstep(0.15, 0.75, Blue(c)); }

// The light on clouds: from the moon, from a high sun, and from the sky where that sun does not reach.
static const float3 Moonlit = float3(0.62, 0.95, 1.55), Sunlit = float3(1.019, 0.999, 0.959), Shaded = float3(0.909, 1.01, 1.171);

// Most photos have a low sun and its colors. In the middle of the day clouds are white and as bright as the sun can make them, and the sky between
// them has the color of the game's own. So every color is moved to the line from white to that one, and stays as blue as it was.
float3 AtNoon(float3 color, float3 c, float cloud, float3 d, float4 high)
{
    float3 sky = high.y * Air(d, max(d.y, 0) + 0.06, 1);
    float light = Brightness(color), own = max(Brightness(sky), 1e-5), blue = Blue(c);
    float3 tone = lerp(lerp(Shaded, Sunlit, saturate(light / max(high.w, 1e-5))), sky / own, saturate(blue / max(Blue(sky), 0.2)));
    light = lerp(light, own, 0.3 * (1 - cloud)) * (1 + 0.4 * (1 - smoothstep(0, 0.3, blue)));
    return lerp(color, tone * light, 0.85 * high.x);
}

float3 Turned(float3 d, float4 place) { return float3(d.x * place.x + d.z * place.y, d.y, d.z * place.x - d.x * place.y); }

// Color of the picture and how much it hides of the sky behind it. The first three numbers are already multiplied by the last one.
float4 InPicture(float3 c, float3 wide, float3 low, float3 d, float4 place, float4 kind, float4 clear, float4 clouds, float4 high)
{
    float hides;
    float3 color;
    [branch] if (kind.x > 0.5)
    {
        // Pictures of clouds are made to be seen as they are, so the number that says how thick they are is not a light.
        float v = c.g <= 0.0031308 ? 12.92 * c.g : 1.055 * pow(max(c.g, 0.0031308), 1 / 2.4) - 0.055, near = saturate(dot(d, _SunDir) * 2.5 - 1.5);
        color = place.z * clouds.rgb * (0.45 + 0.55 * v) * (1 + clouds.w * near * near * near);
        hides = pow(saturate(1.15 * v), 0.9) * saturate(12 * d.y);
    }
    else
    {
        float cloud = Covered(c), dark = high.z / max(Brightness(Opened(wide)), 1e-5), g;
        color = Opened(c);
        g = Brightness(color);
        // At night only the shapes of the clouds are left, and between them the game's own night sky.
        color = place.z * lerp(color, 1.6 * g / (1 + g) * Moonlit, clear.w) * lerp(clear.rgb, clouds.rgb, cloud);
        hides = 1 - clear.w * (1 - cloud);
        // With a low sun the side away from it is far too dark for the middle of the day. It is lit as a whole, so that light and shade on its
        // clouds stay as they are.
        color *= pow(1 + dark * dark, 0.4);
        [branch] if (high.x > 0) color = AtNoon(color, c, cloud, d, high);
        // Low in the sky it takes on the color of the game's haze, or a line would show where they meet. Clouds stay visible in it.
        float near = saturate(1 - d.y / 0.22);
        [branch] if (near > 0) color = lerp(color, Haze(d) * clamp(g / max(Brightness(Opened(low)), 1e-5), 0.4, 1.8), near * near);
    }
    hides *= place.w;
    return float4(color * hides, hides);
}

// The direction in which the color low in the sky is looked up. The smallest copies of the picture are as wide as a hand held out.
float3 Low(float3 p) { return float3(p.x, 0.08 * length(p), p.z); }

float4 OneOf(samplerCUBE all, float3 c, float3 d, float4 place, float4 kind, float4 clear, float4 clouds, float4 high)
{
    float3 p = Turned(d, place);
    return InPicture(c, texCUBElod(all, float4(p, kind.y)).rgb, texCUBElod(all, float4(Low(p), kind.y)).rgb, d, place, kind, clear, clouds, high);
}

float4 Over(float4 behind, float4 front) { return behind * (1 - front.a) + front; }

// Both pictures together, with the one for the night in front. The last two are the colors they have in this direction.
float4 Pictures(float3 d, float3 day, float3 night)
{
    float4 all = 0;
    [branch] if (_CS1VDayPlace.w > 0)
        all = OneOf(_CS1VDay, day, d, _CS1VDayPlace, _CS1VDayKind, _CS1VDayClear, _CS1VDayClouds, _CS1VDayHigh);
    [branch] if (_CS1VNightPlace.w > 0)
        all = Over(all, OneOf(_CS1VNight, night, d, _CS1VNightPlace, _CS1VNightKind, _CS1VNightClear, _CS1VNightClouds, _CS1VNightHigh));
    return all;
}
