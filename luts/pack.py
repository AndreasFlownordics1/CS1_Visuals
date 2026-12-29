"""The LUTs that come with the mod. Made from scratch for this mod; see recipe.py for what the numbers mean."""

# Tone curves. All of them lift the middle, so the picture is fresh by day, and keep detail in the dark, so nights stay readable.
REAL = [(0, 0), (.1, .072), (.2, .163), (.35, .348), (.5, .592), (.65, .772), (.8, .9), (.9, .958), (1, 1)]
SOFT = [(0, .008), (.1, .1), (.2, .206), (.35, .372), (.5, .562), (.65, .722), (.8, .858), (.9, .934), (1, 1)]
DEEP = [(0, 0), (.1, .052), (.2, .13), (.35, .325), (.5, .612), (.65, .815), (.8, .93), (.9, .974), (1, 1)]
FILM = [(0, 0), (.1, .066), (.2, .158), (.35, .352), (.5, .606), (.65, .78), (.8, .893), (.9, .945), (1, .99)]
FADE = [(0, .055), (.1, .125), (.2, .212), (.35, .37), (.5, .572), (.65, .732), (.8, .855), (.9, .918), (1, .968)]

# In the order of the panel, three in a row.
PACK = [
    # Neutral greys and true colors. The game's grass and trees are more yellow and vivid than real ones, so they are calmed.
    ('Real', dict(curve=REAL, strength=1.0, hues=dict(yellow=(.9, 4, 0), leaf=(.84, 7, 0), green=(.8, 4, 0), sky=(1.04, -2, 0)))),
    ('Real Soft', dict(curve=SOFT, strength=1.0, hues=dict(yellow=(.9, 4, 0), leaf=(.84, 7, .01), green=(.8, 4, 0), sky=(1.02, -2, 0)))),
    ('Real Deep', dict(curve=DEEP, strength=.96, hues=dict(yellow=(.9, 4, 0), leaf=(.84, 7, 0), green=(.8, 4, 0), sky=(1.06, -2, -.02)))),
    # Like a good print: calm greens, a little warmth in the light and a little blue in the dark.
    ('Film', dict(curve=FILM, film=.7, strength=.95, hues=dict(yellow=(.86, 2, 0), leaf=(.7, 6, 0), green=(.66, 8, -.02), teal=(.95, 6, 0), sky=(1.08, -5, -.02)), shadows=(-.003, -.006), lights=(.004, .012))),
    ('Film Warm', dict(curve=FILM, film=.7, strength=.98, hues=dict(red=(1.04, 4, 0), orange=(1.06, 0, 0), yellow=(.94, -4, 0), leaf=(.74, -4, .01), green=(.66, 0, -.02), sky=(.86, -8, 0), blue=(.85, -6, 0)), shadows=(.004, .002), lights=(.010, .028))),
    ('Film Cool', dict(curve=FILM, film=.7, strength=.9, hues=dict(red=(.95, 0, 0), orange=(.86, 2, 0), yellow=(.78, 6, 0), leaf=(.66, 14, 0), green=(.7, 10, -.02), sky=(1.12, 2, 0), blue=(1.05, 0, 0)), shadows=(-.004, -.012), lights=(-.004, -.008))),
    # Moods and places.
    ('Vivid', dict(curve=REAL, strength=1.24, hues=dict(yellow=(.94, 5, 0), leaf=(.94, 10, 0), green=(.95, 4, 0), sky=(1.06, -2, -.02)))),
    ('Postcard', dict(curve=FADE, film=.7, strength=.84, hues=dict(red=(1.05, 6, 0), yellow=(.95, -4, 0), leaf=(.72, 0, 0), green=(.66, 10, 0), sky=(.95, -14, 0), blue=(.85, -14, 0)), shadows=(.002, -.010), lights=(.006, .024))),
    ('Nordic', dict(curve=REAL, strength=.72, hues=dict(red=(1.08, 0, 0), orange=(.95, 0, 0), yellow=(.8, 6, .02), leaf=(.82, 12, .02), green=(.8, 10, 0), sky=(1.2, 0, .02)), shadows=(-.003, -.008), lights=(-.004, -.010))),
    ('Meadow', dict(curve=REAL, strength=1.02, hues=dict(yellow=(1.02, 8, .03), leaf=(1.06, 14, .03), green=(1.04, 4, .01), sky=(1.04, 0, .02)), shadows=(-.003, .002), lights=(-.002, .010))),
    ('Riviera', dict(curve=SOFT, strength=1.16, hues=dict(orange=(1.02, 2, .02), yellow=(.96, -2, .03), leaf=(.86, 4, .02), green=(.9, 8, 0), teal=(1.25, 0, .02), sky=(1.14, -14, .03), blue=(1.08, -10, .03)), night=.2, shadows=(-.004, -.004), lights=(.004, .012))),
    ('Desert', dict(curve=SOFT, strength=.98, hues=dict(red=(1.04, 6, 0), orange=(1.04, 4, .02), yellow=(.94, -10, .03), leaf=(.7, -16, .02), green=(.6, -12, 0), teal=(.8, 0, 0), sky=(.72, -10, .02), blue=(.75, -6, 0)), shadows=(.005, .004), lights=(.010, .032))),
]
