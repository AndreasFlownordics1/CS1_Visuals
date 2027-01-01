"""Makes the pictures on the cards in the panel from a picture test: python card-pictures.py [folder of the test]

Without a folder it takes the newest test that shows everything. The presets, the game's own picture and the living sky are cut out of the screenshots. The LUTs are calculated from the
screenshot without a LUT, so a new LUT gets its picture without a new test. The report shows how far those are from the screenshots with each LUT.
"""
import glob
import os
import sys

import numpy as np
from PIL import Image

root = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(root, 'luts'))
import make

tests = os.path.join(os.environ['LOCALAPPDATA'], 'Colossal Order', 'Cities_Skylines', 'CS1_Visuals_Test')
run = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(max(glob.glob(os.path.join(tests, '*', '* without lut.jpg'))))

# Left, top, right and bottom in thousandths of a 16:9 screen, inside what the game's own panels leave free, and the size of the card.
# They fit the camera of the test on 24 December 2026 at 15:01. Choose them again when the camera stands somewhere else.
LARGE = (90, 95, 830, 628), (720, 292)
SMALL = (100, 98, 560, 567), (230, 132)
LUT = (100, 98, 560, 596), (230, 140)
DAY = (100, 150, 750, 641), (240, 102)
NIGHT = (425, 170, 985, 593), (240, 102)


def find(name):
    return [f for f in glob.glob(os.path.join(run, '*.jpg')) if os.path.basename(f).split(' ', 1)[1] == name + '.jpg']


def cut(name, place):
    found = find(name)
    if len(found) != 1:
        raise SystemExit('%d pictures named "%s" in %s' % (len(found), name, run))
    p = Image.open(found[0]).convert('RGB')
    box, size = place
    return p.resize(size, Image.LANCZOS, [v / 1000 * (p.width, p.height)[i % 2] for i, v in enumerate(box)])


print('from', run)
looks = os.path.join(root, 'assets', 'Looks')
for name, title, place in [('Game', 'game day', LARGE), ('Recommended', 'look Recommended', LARGE)] + [(n, 'look ' + n, SMALL) for n in ('Clear air', 'Golden', 'Soft haze')] \
        + [('Sky', 'look Recommended, sky', DAY), ('Sky at night', 'look Recommended, moon', NIGHT)]:
    cut(title, place).save(os.path.join(looks, name + '.jpg'), quality=90)
plain = np.asarray(cut('without lut', LUT), float) / 255
Image.fromarray((make.looked_up(plain) * 255 + .5).astype(np.uint8)).save(make.scene, optimize=True)
make.build()
for name, _ in make.PACK:
    if not find('lut ' + name):
        continue
    # Averages of 10 x 10 pixels, because the game also sharpens and smooths edges after the LUT.
    card, real = (np.asarray(p, float).reshape(14, 10, 23, 10, 3).mean((1, 3)) for p in (Image.open(os.path.join(make.out, name + '.jpg')), cut('lut ' + name, LUT)))
    print('%-10s %.1f of 255 away from the screenshot' % (name, np.abs(card - real).mean()))
