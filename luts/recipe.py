"""Turns a recipe into a color table (LUT) for Cities: Skylines 1.

The game looks colors up after its tone mapping, by the square root of linear light. A recipe works there on four things:
curve    points (in, out) of the tone curve, joined smoothly
film     how much the curve works on red, green and blue apart, like film, and not on brightness alone
hues     per color: strength, turn in degrees, brightness. Colors in between get values in between
night    how much of strength and hues is left in the dark. Moonlight is blue, so a sky that turns far by day would color the whole night
shadows, lights   a tint for dark and for bright parts, as (green to red, blue to yellow)
"""
import numpy as np

SIZE = 32
# Where each color lies on the OKLab hue circle, in degrees.
HUES = dict(red=29, orange=60, yellow=100, leaf=125, green=148, teal=195, sky=240, blue=264, purple=315)

M1 = np.array([[.4122214708, .5363325363, .0514459929], [.2119034982, .6806995451, .1073969566], [.0883024619, .2817188376, .6299787005]])
M2 = np.array([[.2104542553, .7936177850, -.0040720468], [1.9779984951, -2.4285922050, .4505937099], [.0259040371, .7827717662, -.8086757660]])
I1, I2 = np.linalg.inv(M1), np.linalg.inv(M2)


def to_lab(linear):
    return np.cbrt(np.maximum(linear, 0) @ M1.T) @ M2.T


def from_lab(lab):
    return (lab @ I2.T) ** 3 @ I1.T


def smooth_curve(points):
    """A curve through the points that never turns back (Fritsch-Carlson), as a function."""
    x, y = np.array(points, float).T
    d = np.diff(y) / np.diff(x)
    m = np.concatenate([[d[0]], (d[:-1] + d[1:]) / 2, [d[-1]]])
    for i in range(len(d)):
        if d[i] == 0:
            m[i] = m[i + 1] = 0
            continue
        a, b = m[i] / d[i], m[i + 1] / d[i]
        s = a * a + b * b
        if s > 9:
            m[i], m[i + 1] = 3 * a / s ** .5 * d[i], 3 * b / s ** .5 * d[i]

    def curve(v):
        i = np.clip(np.searchsorted(x, v, 'right') - 1, 0, len(d) - 1)
        h = x[i + 1] - x[i]
        t = (v - x[i]) / h
        return ((2 * t ** 3 - 3 * t ** 2 + 1) * y[i] + (t ** 3 - 2 * t ** 2 + t) * h * m[i]
                + (3 * t ** 2 - 2 * t ** 3) * y[i + 1] + (t ** 3 - t ** 2) * h * m[i + 1])
    return curve


def per_hue(hues, angle):
    """Strength, turn and brightness for every angle. Colors that are not named are left alone."""
    names = sorted(HUES, key=HUES.get)
    at = np.array([HUES[n] for n in names], float)
    values = np.array([hues.get(n, (1, 0, 0)) for n in names], float)
    at = np.concatenate([[at[-1] - 360], at, [at[0] + 360]])
    values = np.concatenate([values[-1:], values, values[:1]])
    # Angles below the first color belong to the end of the circle.
    angle = np.where(angle < at[0], angle + 360, np.where(angle > at[-1], angle - 360, angle))
    i = np.clip(np.searchsorted(at, angle, 'right') - 1, 0, len(at) - 2)
    t = (angle - at[i]) / (at[i + 1] - at[i])
    t = (t * t * (3 - 2 * t))[..., None]
    return values[i] * (1 - t) + values[i + 1] * t


def apply(recipe, v):
    """v holds colors as the game looks them up. Returns the new ones in the same form."""
    r = dict(curve=[(0, 0), (1, 1)], film=.5, strength=1, hues={}, night=1, shadows=(0, 0), lights=(0, 0))
    r.update(recipe)
    curve = smooth_curve(r['curve'])
    v = np.clip(np.asarray(v, float), 0, 1)
    luma = np.sqrt((v * v) @ [.2126, .7152, .0722])[..., None]
    apart = curve(v)
    together = v * (curve(luma) / np.maximum(luma, 1e-6))
    lab = to_lab(np.maximum(apart * r['film'] + together * (1 - r['film']), 0) ** 2)
    c = np.hypot(lab[..., 1], lab[..., 2])
    h = np.degrees(np.arctan2(lab[..., 2], lab[..., 1])) % 360
    change = per_hue(r['hues'], h)
    light = lab[..., 0]
    day = np.clip((light - .2) / .3, 0, 1)
    day = r['night'] + (1 - r['night']) * day * day * (3 - 2 * day)
    # Nearly grey colors have no clear hue, so they change little.
    clear = np.clip(c / .04, 0, 1) * day
    c2 = c * (1 + (r['strength'] - 1) * day) * (1 + (change[..., 0] - 1) * clear)
    h2 = np.radians(h + change[..., 1] * clear)
    out = np.stack([light * (1 + change[..., 2] * np.clip(c / .12, 0, 1) * day), c2 * np.cos(h2), c2 * np.sin(h2)], -1)
    # Black and white themselves get no tint.
    dark = np.clip(light / .12, 0, 1) * np.clip((.62 - light) / .5, 0, 1)
    bright = np.clip((light - .45) / .4, 0, 1) * np.clip((1 - light) / .1, 0, 1)
    for weight, tint in ((dark, r['shadows']), (bright, r['lights'])):
        weight = weight * weight * (3 - 2 * weight)
        out[..., 1] += weight * tint[0]
        out[..., 2] += weight * tint[1]
    # Cutting off each part by itself keeps neighbors close. Taking out color instead makes bright yellow and cyan jump.
    return np.sqrt(np.clip(from_lab(out), 0, 1))


def table(recipe, size=SIZE):
    """[blue][green][red] -> color, the order the game uses."""
    x = np.linspace(0, 1, size)
    b, g, r = np.meshgrid(x, x, x, indexing='ij')
    return apply(recipe, np.stack([r, g, b], -1))


def picture(t):
    """The table as a picture: one square per step of blue, red to the right, green down."""
    n = t.shape[0]
    return (np.clip(t, 0, 1).transpose(1, 0, 2, 3).reshape(n, n * n, 3) * 255 + .5).astype(np.uint8)
