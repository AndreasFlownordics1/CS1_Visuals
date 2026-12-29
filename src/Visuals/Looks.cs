using System;

namespace CS1Visuals
{
    /// <summary>A preset that comes with the mod: a LUT and a value for every slider and switch that is part of a look.</summary>
    public class Look
    {
        public readonly string Name, Description, Lut;
        private readonly float[] _values = new float[Params.All.Length];

        /// <param name="lut">Name of one of the mod's own LUTs.</param>
        /// <param name="changes">
        /// Pairs of slider and value. Everything else stays as the game made it, but with smooth edges, real reflections, real water and lively ground,
        /// without grain and sprites on the ground, with grey skies in rain, and without the black edges under roads that lie close.
        /// </param>
        public Look(string name, string description, string lut, params object[] changes)
        {
            Name = name;
            Description = description;
            Lut = LutPack.Key(lut);
            foreach (Param p in Params.All) _values[(int)p.Id] = p.Game;
            _values[(int)P.Grain] = _values[(int)P.GrassSprites] = _values[(int)P.HaySprites] = _values[(int)P.RockSprites] = 0;
            _values[(int)P.Overcast] = 100;
            _values[(int)P.Edges] = 100;
            _values[(int)P.Reflections] = 100;
            _values[(int)P.RealWater] = 100;
            // On real waves the sun glitters more than twice as brightly as on the game's.
            _values[(int)P.Glitter] = 200;
            _values[(int)P.Variety] = 100;
            _values[(int)P.RoadEdges] = 1;
            for (int i = 0; i < changes.Length; i += 2) _values[(int)(P)changes[i]] = Convert.ToSingle(changes[i + 1]);
        }

        public float this[P id] { get { return _values[(int)id]; } }

        public void CopyTo(Settings s)
        {
            s.Look = Name;
            s.Lut = Lut;
            foreach (Param p in Params.All) if (p.PartOfLook) s[p.Id] = this[p.Id];
        }
    }

    public static class Looks
    {
        /// <summary>What the mod starts with: the best picture we know how to make. The others are moods to go on from.</summary>
        public const string Default = "Recommended";

        public static readonly Look[] All =
        {
            new Look(Default, "Blue sky, white clouds, true colors and nights you can see in.", "Real",
                P.Brightness, 8, P.Contrast, 20, P.Saturation, 6, P.Exposure, 115, P.Moon, 150, P.MoonWarmth, 30, P.SunWarmth, -34, P.SunTint, 12, P.DuskWarmth, 45, P.ShadeLight, 460, P.ShadeWarmth, 26, P.ShadeTint, 28, P.GroundLight, 100,
                P.BlueSky, 80, P.Haze, -55, P.Smog, 25, P.Clouds, 130, P.CloudWhite, 85,
                P.Shadow, 80, P.Softness, 35, P.Corners, 75, P.CornerSize, 8, P.Glow, -5, P.Blur, 0, P.Sharpness, 20),
            new Look("Clear air", "Crisp and colorful, with a view to the mountains.", "Real Deep",
                P.ColorTable, 70, P.Brightness, 10, P.Contrast, 16, P.Saturation, 14, P.Darks, 2, P.Exposure, 114, P.Moon, 150, P.MoonWarmth, 20, P.SunWarmth, -38, P.SunTint, 6, P.DuskWarmth, 45, P.ShadeLight, 435, P.ShadeWarmth, 24, P.ShadeTint, 26, P.GroundLight, 90,
                P.BlueSky, 88, P.Haze, -85, P.Smog, 15, P.Clouds, 125, P.CloudWhite, 90,
                P.Shadow, 85, P.Softness, 25, P.Corners, 75, P.CornerSize, 8, P.Glow, -20, P.Blur, 0, P.Sharpness, 30),
            new Look("Golden", "Warm light, like late afternoon.", "Film Warm",
                P.ColorTable, 70, P.Brightness, 6, P.Contrast, 16, P.Saturation, 6, P.Warmth, 6, P.Exposure, 110, P.Moon, 145, P.MoonWarmth, 40, P.SunWarmth, 2, P.SunTint, 4, P.DuskWarmth, 18, P.ShadeLight, 400, P.ShadeWarmth, 16, P.ShadeTint, 26, P.GroundLight, 100,
                P.BlueSky, 50, P.Haze, -10, P.Smog, 30, P.Clouds, 140, P.CloudWhite, 50,
                P.Shadow, 70, P.Softness, 45, P.Corners, 65, P.Glow, 20, P.Blur, 60, P.Sharpness, 10),
            new Look("Soft haze", "Calm colors and misty distance.", "Real Soft",
                P.Brightness, 8, P.Contrast, -10, P.Saturation, -12, P.Darks, 6, P.Exposure, 108, P.Moon, 130, P.MoonWarmth, 30, P.SunWarmth, -28, P.SunTint, 8, P.DuskWarmth, 32, P.ShadeLight, 435, P.ShadeWarmth, 24, P.ShadeTint, 26, P.GroundLight, 90,
                P.BlueSky, 50, P.Haze, 45, P.Smog, 45, P.Clouds, 140, P.CloudWhite, 65,
                P.Shadow, 40, P.Softness, 60, P.Corners, 45, P.Glow, 20)
        };

        public static bool Exists(string name) { return Array.Exists(All, delegate(Look l) { return l.Name == name; }); }
        public static Look Get(string name) { return Array.Find(All, delegate(Look l) { return l.Name == name; }) ?? All[0]; }
    }
}
