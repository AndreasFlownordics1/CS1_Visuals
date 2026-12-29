"""Builds the LUTs that come with the mod: python luts/make.py

Writes assets/LUTs/<name>.png, the table, and <name>.jpg, a small preview. A new name must also go into LutPack.cs. scene.png is a corner of a city in the light of the
Recommended preset, as the game looks its colors up, so the preview goes through the same steps as the picture in the game. card-pictures.py makes it from a picture test.
"""
import os

import numpy as np
from PIL import Image

from pack import PACK
from recipe import apply, picture, table

here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(here, '..', 'assets', 'LUTs')
scene = os.path.join(here, 'scene.png')
LUMA = [.2126, .7152, .0722]
# The color sliders of the Recommended preset.
BRIGHTNESS, DARKS, CONTRAST, SATURATION = .08, 0, .20, 1 + .6 * .06


def tone(v):
    v = np.clip(v, 0, 1) ** (2 ** (-.6 * BRIGHTNESS))
    v = v + .9 * DARKS * v * (1 - v) ** 3
    return v + (v * v * (3 - 2 * v) - v) * CONTRAST


def shown(v):
    """From the game's square root of light to a normal picture, with the color sliders of the Recommended preset. The formulas are those of Grading.cs."""
    v = tone(v)
    grey = (v @ LUMA)[..., None]
    light = np.clip(grey + (v - grey) * SATURATION, 0, 1) ** 2
    return np.where(light <= .0031308, light * 12.92, 1.055 * light ** (1 / 2.4) - .055)


def looked_up(p):
    """The other way: what the game looked up, from a screenshot in the Recommended preset without a LUT."""
    v = np.sqrt(np.where(p <= .04045, p / 12.92, ((p + .055) / 1.055) ** 2.4))
    grey = (v @ LUMA)[..., None]
    steps = np.linspace(0, 1, 4096)
    return np.interp(np.clip(grey + (v - grey) / SATURATION, 0, 1), tone(steps), steps)


def build():
    light = np.asarray(Image.open(scene).convert('RGB'), float) / 255
    os.makedirs(out, exist_ok=True)
    for old in os.listdir(out):
        if old.endswith(('.png', '.jpg')) and old[:-4] not in dict(PACK):
            os.remove(os.path.join(out, old))
    total = 0
    for name, recipe in PACK:
        Image.fromarray(picture(table(recipe))).save(os.path.join(out, name + '.png'), optimize=True)
        Image.fromarray((shown(apply(recipe, light)) * 255 + .5).astype(np.uint8)).save(os.path.join(out, name + '.jpg'), quality=88)
        total += sum(os.path.getsize(os.path.join(out, name + e)) for e in ('.png', '.jpg'))
    print(len(PACK), 'LUTs,', total // 1024, 'KB')


if __name__ == '__main__':
    build()
