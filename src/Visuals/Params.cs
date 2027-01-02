using System;
using System.Globalization;

namespace CS1Visuals
{
    public enum P
    {
        Strength,
        Brightness, Contrast, Saturation, Warmth, Tint, Darks, Brights, ColorTable,
        Time, TimeLapse, Exposure, Sun, Moon, Sky, SunDirection, SunHeight, Overcast,
        SunWarmth, SunTint, DuskWarmth, ShadeLight, ShadeWarmth, ShadeTint, GroundLight, MoonWarmth, MoonTint,
        BlueSky, PaleSky, SunHaze, SunAnisotropy, SunSize, MoonSize, Stars, NightSky, NightWarmth,
        Haze, HazeStart, Smog, Clouds, CloudWhite, Fog, Rain, NorthernLights,
        Shadow, Softness, ShadowRange, Corners, CornerSize, Glow, GlowReach, GlowSense, Reflections, ReflectionLight, Edges, Sharpness, Blur, Grain,
        Variety, GroundDetail, DryGrass, GrassLight, Fertile, EarthLight, PavingLight, RoadLight, RockLight,
        GrassSprites, HaySprites, RockSprites,
        RealWater, WaterMirror, Glitter, WaterBlue, WaterLight, ClearWater, DirtyWater, Waves, Foam,
        SkyShare, SkyTurn, SkyLight, SkyDims, Daylight, FollowSun, MovingClouds,
        FarTrees, FarProps, FarBuildings, FarRoads, FarVehicles, FarPeople,
        ProblemIcons, Borders, RoadNames, Buildings, DistrictNames, DarkInfoViews,
        Contours, Zones, Districts,
        ToolColors, ZoneGrid, ToolText, ZoneColors, ToolSizes, ToolViews,
        RoadEdges, RoadEdgeStrength,
        FertileLight, FertileColor, FertileWarmth, Forest, ForestLight, ForestColor, ForestWarmth,
        CitySpeed,
        GrassSize, EarthSize, GravelSize, PavingSize, RockSize, SandSize, OreSize, OilSize
    }

    /// <summary>A switch is only off or on, 0 or 1. A choice is the number of one of Params.Choices, and a lapse that of a length of the day.</summary>
    public enum Unit { Signed, Percent, Degrees, Meters, Clock, Switch, Choice, Lapse, Pace }

    /// <summary>One slider or switch: its range, step, unit and the value that means "as the game made it".</summary>
    public class Param
    {
        public P Id;
        public string Group, Name, Help;
        public float Min, Max, Step, Game;
        public Unit Unit;
        /// <summary>True when looks set this value and Strength scales it.</summary>
        public bool PartOfLook;
        /// <summary>True when it needs our own shaders. Without them the slider is not shown.</summary>
        public bool NeedsShaders
        {
            get
            {
                return Id == P.Corners || Id == P.CornerSize || Id == P.Sharpness || Id == P.Softness || Id == P.Edges || Id == P.Reflections || Id == P.ReflectionLight
                    || Id == P.RealWater || Id == P.WaterMirror || Id == P.Waves || Id == P.Foam || Group == Params.Ground && Unit != Unit.Switch;
            }
        }

        public float Snap(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return Game;
            v = Min + (float)Math.Round((v - Min) / Step) * Step;
            return v < Min ? Min : v > Max ? Max : v;
        }

        public string Show(float v)
        {
            int n = (int)Math.Round(v);
            switch (Unit)
            {
                case Unit.Percent: return n.ToString(CultureInfo.InvariantCulture) + " %";
                case Unit.Pace: return (n / 100f).ToString("0.0#", CultureInfo.InvariantCulture) + "x";
                case Unit.Meters: return n.ToString(CultureInfo.InvariantCulture) + " m";
                case Unit.Switch: return n > 0 ? "on" : "off";
                case Unit.Choice: return Params.Choices[n];
                case Unit.Lapse:
                    int length = Params.DayLength(v);
                    return length == 0 ? "off" : length < 60 ? length + " min" : length / 60 + " h";
                case Unit.Clock:
                    int minutes = (int)Math.Floor(v * 60f + 0.01f) % 1440;
                    return (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
                default: return (n > 0 ? "+" : "") + n.ToString(CultureInfo.InvariantCulture) + (Unit == Unit.Degrees ? "\u00b0" : "");
            }
        }
    }

    /// <summary>Every slider and switch in the mod. The panel, the file and Reset are all built from this table.</summary>
    public static class Params
    {
        public const string Ground = "Ground", Distance = "Distance", View = "View";
        public static readonly string[] Groups = { "Color", "Light", "Tones", "Sky", "Air", "Ground", "Water", "Shadows", "Effects", "Detail", Distance, View };
        public static readonly Param[] All = new Param[Enum.GetValues(typeof(P)).Length];
        /// <summary>For something the game shows only now and then.</summary>
        public static readonly string[] Choices = { "Game", "Always", "Never" };
        public const int AsGame = 0, Always = 1, Never = 2;
        /// <summary>How long a day can take, in minutes. At 0 the time stands still.</summary>
        private static readonly int[] Days = { 0, 120, 60, 30, 20, 15, 10, 5, 3, 2, 1 };
        public static int DayLength(float choice) { return Days[(int)Math.Round(choice)]; }
        /// <summary>The weather a slider belongs to, or null when it works in every weather.</summary>
        public static string WeatherOf(P id) { return id == P.Fog ? "Fog" : id == P.Rain ? "Rain" : null; }

        private static readonly P[] FertileSoil = { P.Fertile, P.FertileLight, P.FertileColor, P.FertileWarmth }, ForestSoil = { P.Forest, P.ForestLight, P.ForestColor, P.ForestWarmth };
        /// <summary>For a part of the ground that is only a color: how clearly it shows, its brightness, its color and its warmth. Null for the others.</summary>
        public static P[] SoilOf(Part p) { return p == Part.Fertile ? FertileSoil : p == Part.Forest ? ForestSoil : null; }
        /// <summary>The slider for how large the texture of a part is, alone in a list. Null for a part without one.</summary>
        private static P[] SizeOf(Part p)
        {
            switch (p)
            {
                case Part.Grass: return new P[] { P.GrassSize };
                case Part.Earth: return new P[] { P.EarthSize };
                case Part.Gravel: return new P[] { P.GravelSize };
                case Part.Paving: return new P[] { P.PavingSize };
                case Part.Rock: return new P[] { P.RockSize };
                case Part.Sand: return new P[] { P.SandSize };
                case Part.Ore: return new P[] { P.OreSize };
                case Part.Oil: return new P[] { P.OilSize };
                default: return null;
            }
        }
        /// <summary>The sliders that the Themes page has for a part of the ground, or null.</summary>
        public static P[] OfPart(Part p) { return SoilOf(p) ?? SizeOf(p); }
        public static bool IsSize(P id) { return id >= P.GrassSize && id <= P.OilSize; }
        /// <summary>Whether a slider belongs to a part of the ground, so that the Themes page shows it and a mix keeps it.</summary>
        public static bool IsOfPart(P id) { return IsSize(id) || Array.IndexOf(FertileSoil, id) >= 0 || Array.IndexOf(ForestSoil, id) >= 0; }

        static Params()
        {
            // Those without a group have their own places in the panel instead of a slider page.
            Add(P.Strength, null, "Strength", "How much of the preset to use. At 0 you see the game's own picture.", 0, 100, 1, 100, Unit.Percent, false);
            Add(P.ColorTable, null, "LUT strength", "How much of the LUT to use. At 0 it changes nothing.", 0, 100, 1, 100, Unit.Percent, true);

            // For a picture of a sky, which goes with every preset.
            Add(P.SkyShare, null, "Sky picture", "How much of the picture shows in the sky. At 0 only water and windows mirror it.", 0, 100, 1, 100, Unit.Percent, false);
            Add(P.SkyTurn, null, "Turn the sky", "Turns the picture around the city.", -180, 180, 1, 0, Unit.Degrees, false);
            Add(P.SkyLight, null, "Picture brightness", "Makes the picture darker or lighter. It follows the hour by itself.", -100, 100, 1, 0, Unit.Signed, false);
            Add(P.SkyDims, null, "Light from the picture", "How far a grey sky in the picture dims the sun and softens the shadows.", 0, 100, 1, 60, Unit.Percent, false);
            Add(P.Daylight, null, "Day colors", "White clouds and blue sky while the sun is high. The evening keeps the picture's own colors.", 0, 1, 1, 1, Unit.Switch, false);
            Add(P.FollowSun, null, "Follow the sun", "Turns the picture with the hour, so its brightest place stays where the sun is.", 0, 1, 1, 1, Unit.Switch, false);
            Add(P.MovingClouds, null, "Moving clouds", "The game's own clouds move in front of the picture. In rain they always do.", 0, 1, 1, 0, Unit.Switch, false);

            // For the colors that a map theme gives the grass, which go with every preset too.
            Soil(P.Fertile, "Fertile land", "How clearly fertile land and fields show. At 0 they look like the grass around them.");
            Soil(P.FertileLight, "Fertile land brightness", "Makes fertile land and fields darker or lighter.");
            Soil(P.FertileColor, "Fertile land color", "From fresh green to brown soil.");
            Soil(P.FertileWarmth, "Fertile land warmth", "From cool, grey soil to warm, yellow soil.");
            Soil(P.Forest, "Forest floor", "How clearly the ground under trees shows. At 0 trees leave no color on the grass.");
            Soil(P.ForestLight, "Forest floor brightness", "Makes the ground under trees darker or lighter.");
            Soil(P.ForestColor, "Forest floor color", "From green moss to brown leaves and needles.");
            Soil(P.ForestWarmth, "Forest floor warmth", "From cool, grey shade to warm, yellow soil.");

            // How large each texture is laid out.
            Size(P.GrassSize, "Grass size", "How large the grass texture is. Larger repeats less, smaller looks finer.");
            Size(P.EarthSize, "Earth size", "How large the texture of bare dirt is. Larger repeats less, smaller looks finer.");
            Size(P.GravelSize, "Gravel size", "How large the gravel texture is. Larger repeats less, smaller looks finer.");
            Size(P.PavingSize, "Paving size", "How large the slabs of paved ground are.");
            Size(P.RockSize, "Rock size", "How large the texture of cliffs is. Larger repeats less, smaller looks finer.");
            Size(P.SandSize, "Sand size", "How large the sand texture is. Larger repeats less, smaller looks finer.");
            Size(P.OreSize, "Ore size", "How large the ore texture is. Larger repeats less, smaller looks finer.");
            Size(P.OilSize, "Oil size", "How large the oil texture is. Larger repeats less, smaller looks finer.");

            Balance(P.Brightness, "Color", "Brightness", "Makes the whole picture lighter or darker.");
            Balance(P.Contrast, "Color", "Contrast", "The difference between light and dark areas.");
            Balance(P.Saturation, "Color", "Color strength", "From grey to vivid colors.");
            Balance(P.Warmth, "Color", "Warmth", "From cool blue tones to warm yellow ones.");
            Balance(P.Tint, "Color", "Tint", "From green to pink. Use it to remove a color cast.");
            Balance(P.Darks, "Color", "Dark areas", "Opens up or deepens the dark parts only.");
            Balance(P.Brights, "Color", "Bright areas", "Lifts or calms the bright parts only.");

            Add(P.Time, "Light", "Time of day", "The light you see. The city keeps its own clock. Reset follows the game again.", 0, 23.75f + 1f / 6f, 1f / 12f, 12, Unit.Clock, false);
            Add(P.TimeLapse, "Light", "Time lapse", "A whole day passes in this time, in the picture only. It runs while the game is paused too.", 0, Days.Length - 1, 1, 0, Unit.Lapse, false);
            Add(P.Exposure, "Light", "Exposure", "All light outdoors at once: sun, moon, sky and shade. Lamps keep theirs.", 25, 300, 1, 100, Unit.Percent, true);
            Add(P.Sun, "Light", "Sunlight", "Strength of direct sunlight.", 0, 200, 1, 100, Unit.Percent, true);
            Add(P.Moon, "Light", "Moonlight", "Strength of moonlight. Raise it for brighter nights.", 0, 400, 5, 100, Unit.Percent, true);
            Add(P.Sky, "Light", "Sky brightness", "Brightness of the sky and clouds, without changing the sunlight.", 50, 200, 1, 100, Unit.Percent, true);
            Add(P.SunDirection, "Light", "Sun direction", "Turns the sun's path around the city, so shadows fall another way.", -180, 180, 1, 0, Unit.Degrees, false);
            Add(P.SunHeight, "Light", "Sun height", "A lower sun gives longer shadows.", -40, 40, 1, 0, Unit.Degrees, false);
            Add(P.Overcast, "Light", "Grey skies in rain", "Rain and fog hide the sun and turn the sky grey. At 0 the sun shines through them.", 0, 100, 1, 0, Unit.Percent, true);

            Balance(P.SunWarmth, "Tones", "Sun warmth", "The color of sunlight only. Shaded sides keep theirs.");
            Balance(P.SunTint, "Tones", "Sun tint", "Sunlight from green to pink.");
            Balance(P.DuskWarmth, "Tones", "Sunset warmth", "Extra color at sunrise and sunset.");
            Add(P.ShadeLight, "Tones", "Light in the shade", "How bright the sides away from the sun are, and at night those away from the moon.", 25, 500, 5, 100, Unit.Percent, true);
            Balance(P.ShadeWarmth, "Tones", "Shade warmth", "The color of light from the sky, seen where the sun does not reach.");
            Balance(P.ShadeTint, "Tones", "Shade tint", "Light from the sky, from green to pink.");
            Add(P.GroundLight, "Tones", "Light from the ground", "Sunny streets and grass light up the walls around them. The game leaves this out.", 0, 100, 1, 0, Unit.Percent, true);
            Balance(P.MoonWarmth, "Tones", "Moonlight warmth", "From blue nights to neutral or warm ones.");
            Balance(P.MoonTint, "Tones", "Moonlight tint", "Moonlight from green to pink.");

            Add(P.BlueSky, "Sky", "Blue sky", "From the map's own sky color to the blue of a clear day on Earth.", 0, 100, 1, 0, Unit.Percent, true);
            Add(P.PaleSky, "Sky", "Pale sky", "From a deep, dark sky to a pale one with redder light.", 50, 130, 1, 100, Unit.Percent, true);
            Add(P.SunHaze, "Sky", "Haze around the sun", "The bright haze in the sky near the sun.", 0, 300, 5, 100, Unit.Percent, true);
            Balance(P.SunAnisotropy, "Sky", "Sun anisotropy", "From light spread over the whole sky to a small, bright glow around the sun.");
            Add(P.SunSize, "Sky", "Sun size", "How large the sun looks. It shines as strongly as before.", 25, 400, 5, 100, Unit.Percent, true);
            Add(P.MoonSize, "Sky", "Moon size", "How large the moon looks. It shines as strongly as before.", 25, 400, 5, 100, Unit.Percent, true);
            Add(P.Stars, "Sky", "Stars", "How clearly stars show at night.", 0, 300, 5, 100, Unit.Percent, true);
            Add(P.NightSky, "Sky", "Night sky", "How bright the sky and the distance are at night.", 0, 300, 5, 100, Unit.Percent, true);
            Balance(P.NightWarmth, "Sky", "Night sky warmth", "From a deep blue night sky to a neutral or warm one.");

            Balance(P.Haze, "Air", "Distant haze", "Lower gives a clear view to the mountains. Higher lets the city fade into the air.");
            Add(P.HazeStart, "Air", "Clear distance", "How far away haze and fog begin.", 10, 300, 5, 100, Unit.Percent, true);
            Add(P.Smog, "Air", "Pollution haze", "How clearly air pollution shows. The pollution itself does not change.", 0, 200, 5, 100, Unit.Percent, true);
            Add(P.Clouds, "Air", "Clouds", "Fewer clouds than the weather brings, or more. Above 100 there are clouds in clear weather too.", 0, 200, 5, 100, Unit.Percent, true);
            Add(P.CloudWhite, "Air", "White clouds", "From the game's brown clouds to bright, white ones. They still take color at sunset.", 0, 100, 1, 0, Unit.Percent, true);
            Add(P.Fog, "Air", "Fog", "From a light morning mist to thick fog. Moving it turns on Fog under Weather.", 5, 100, 5, 70, Unit.Percent, false);
            Add(P.Rain, "Air", "Rain or snow", "How hard it rains, or snows on winter maps. Moving it turns on Rain under Weather.", 5, 100, 5, 60, Unit.Percent, false);
            Add(P.NorthernLights, "Air", "Northern lights", "Green light in the sky on dark nights, also when the weather brings none.", 0, 100, 5, 0, Unit.Percent, false);

            Add(P.Variety, Ground, "Variety", "Patches and changes from place to place, without a pattern that repeats.", 0, 200, 5, 0, Unit.Percent, true);
            Balance(P.GroundDetail, Ground, "Ground detail", "From smooth ground to clear blades of grass, stones and grain.");
            Balance(P.DryGrass, Ground, "Dry grass", "From fresh green to dry and yellow.");
            Balance(P.GrassLight, Ground, "Grass brightness", "Makes grass darker or lighter.");
            Balance(P.EarthLight, Ground, "Earth brightness", "Bare earth and gravel, darker or lighter.");
            Balance(P.PavingLight, Ground, "Pavement brightness", "Sidewalks and paved ground, darker or lighter.");
            Balance(P.RoadLight, Ground, "Road brightness", "From fresh, dark asphalt to old and pale.");
            Balance(P.RockLight, Ground, "Rock and sand brightness", "Cliffs, slopes and beaches, darker or lighter.");
            // The first word is what the panel shows.
            Switch(P.GrassSprites, Ground, "Grass sprites", "Small tufts of grass on lawns and meadows.");
            Switch(P.HaySprites, Ground, "Hay sprites", "Small tufts of hay on fertile land.");
            Switch(P.RockSprites, Ground, "Rock sprites", "Small loose rocks on cliffs and steep slopes.");

            Add(P.RealWater, "Water", "Real water", "Dark when you look down into it and a mirror toward the horizon, as real water is.", 0, 100, 1, 0, Unit.Percent, true);
            Add(P.WaterMirror, "Water", "Water reflections", "How strongly the water mirrors the sky.", 0, 300, 5, 100, Unit.Percent, true);
            Add(P.Glitter, "Water", "Sun glitter", "How brightly the sun and the moon sparkle on the waves.", 0, 400, 5, 100, Unit.Percent, true);
            Balance(P.WaterBlue, "Water", "Water color", "From green to blue.");
            Balance(P.WaterLight, "Water", "Water brightness", "From deep, dark water to light water.");
            Balance(P.ClearWater, "Water", "Clear water", "From murky water to water that shows the bottom.");
            Add(P.DirtyWater, "Water", "Polluted water", "How clearly pollution shows in the water. The pollution itself does not change.", 0, 200, 5, 100, Unit.Percent, true);
            Add(P.Waves, "Water", "Waves", "From a flat mirror to rough water.", 0, 300, 5, 100, Unit.Percent, true);
            Add(P.Foam, "Water", "Foam", "White foam on the waves and where water flows fast.", 0, 200, 5, 100, Unit.Percent, true);

            Balance(P.Shadow, "Shadows", "Shadow darkness", "How dark shadows are on buildings and streets.");
            Add(P.Softness, "Shadows", "Shadow softness", "Edges get softer the farther a shadow falls, as in real sunlight. At 0 they are the game's own.", 0, 100, 1, 0, Unit.Percent, true);
            Add(P.ShadowRange, "Shadows", "Shadow distance", "How far away shadows are drawn, next to the game's own setting. Shadows farther away can slow the game.", 50, 200, 5, 100, Unit.Percent, false);
            Add(P.Corners, "Shadows", "Corner shading", "Soft shade where walls meet the ground and in narrow gaps.", 0, 100, 1, 0, Unit.Percent, true);
            Add(P.CornerSize, "Shadows", "Corner shading size", "How far the soft shade reaches from a corner.", 1, 20, 1, 6, Unit.Meters, true);

            Balance(P.Glow, "Effects", "Glow", "Lets lamps, windows and the sun shine past their edges.");
            Add(P.GlowReach, "Effects", "Glow size", "How far the glow spreads.", 25, 300, 5, 100, Unit.Percent, true);
            Balance(P.GlowSense, "Effects", "Glow sensitivity", "Higher lets weaker lights glow too.");
            Add(P.Reflections, "Effects", "Real reflections", "Windows, wet streets and water mirror the sky of the moment instead of the game's fixed picture.", 0, 100, 1, 0, Unit.Percent, true);
            Add(P.ReflectionLight, "Effects", "Reflection strength", "How strongly windows and wet streets mirror. Water has a strength of its own under Water.", 0, 300, 5, 100, Unit.Percent, true);

            Add(P.Edges, "Detail", "Smooth edges", "Clean lines on roofs, wires and trees, without flicker. At 0 the game smooths them itself.", 0, 100, 1, 0, Unit.Percent, true);
            Add(P.Sharpness, "Detail", "Sharpness", "Brings out fine detail without hard edges.", 0, 100, 1, 0, Unit.Percent, true);
            Add(P.Blur, "Detail", "Distant blur", "Share of the blur set in the game's options. At 0 distant buildings are sharp.", 0, 100, 5, 100, Unit.Percent, true);
            Add(P.Grain, "Detail", "Film grain", "Share of the film grain set in the game's options.", 0, 100, 5, 100, Unit.Percent, true);
            Add(P.RoadEdges, "Detail", "Road edges", "Hides black edges where two roads lie close at different heights.", 0, 1, 1, 0, Unit.Switch, true);
            Add(P.RoadEdgeStrength, "Detail", "Edge strength", "How far the slope under a road is pulled toward flat. 100 % is usual.", 0, 128, 1, 100, Unit.Percent, true);

            Far(P.FarTrees, "Trees", "How far away trees are drawn in full. Farther is prettier, and slower.", 400);
            Far(P.FarProps, "Props", "How far away lamps, benches, fences and other small things are drawn.", 400);
            Far(P.FarBuildings, "Buildings", "How far away buildings keep all their detail. Beyond that they get simpler.", 400);
            Far(P.FarRoads, "Roads", "How far away roads, rails and wires keep all their detail.", 400);
            Far(P.FarVehicles, "Vehicles", "How far away cars, trains, ships and planes are drawn, and how long in full.", 400);
            // The game looks for people no farther away than this.
            Far(P.FarPeople, "People", "How far away people are drawn, and how long in full.", 200);

            Add(P.CitySpeed, Distance, "City speed", "Lower lets the city live more slowly and saves processor time. The camera keeps its speed.", 10, 100, 5, 100, Unit.Pace, false);

            Show(P.ProblemIcons, "Problem icons", "Signs above buildings with a problem. Without them the problems are still there.", 1);
            Show(P.Borders, "City borders", "The line around the land you own.", 1);
            Show(P.RoadNames, "Road names", "Street names on the roads. The game's own option for them has to be on too.", 1);
            Show(P.Buildings, "Buildings", "Hide them to see the streets and the ground between them.", 1);
            Show(P.DistrictNames, "District names", "Names and icons of districts, parks and other areas.", 1);
            Show(P.DarkInfoViews, "Dark info views", "A dark city in the info views, so their colors stand out.", 0);
            Pick(P.Contours, "Contour lines", "Lines that show how high the land is.");
            Pick(P.Zones, "Zones", "The squares along the roads, with their colors.");
            Pick(P.Districts, "Districts", "The colored land of districts, parks and other areas.");
            Show(P.ToolColors, "Tool colors", "The colored light on what you build or point at. What cannot be built stays red.", 1);
            Show(P.ZoneGrid, "Zone grid", "The lines of the squares along the roads.", 1);
            Show(P.ToolText, "Cost and errors", "The price and what is wrong, next to the mouse while you build.", 1);
            Show(P.ZoneColors, "Zone colors", "The colors in the squares along the roads.", 1);
            Show(P.ToolSizes, "Lengths and angles", "The numbers along a road while you draw it.", 1);
            Show(P.ToolViews, "Info views by tools", "Placing a school or a pipe opens its info view. Without it the city stays as it is.", 1);
        }

        public static Param Get(P id) { return All[(int)id]; }

        private static void Balance(P id, string group, string name, string help) { Add(id, group, name, help, -100, 100, 1, 0, Unit.Signed, true); }

        /// <summary>The first one for each part is a share, and the others change what the theme has.</summary>
        private static void Soil(P id, string name, string help)
        {
            bool share = id == P.Fertile || id == P.Forest;
            Add(id, null, name, help, share ? 0 : -100, share ? 200 : 100, 1, share ? 100 : 0, share ? Unit.Percent : Unit.Signed, false);
        }

        /// <summary>A share of the size the theme gives a texture.</summary>
        private static void Size(P id, string name, string help) { Add(id, null, name, help, 25, 400, 5, 100, Unit.Percent, false); }

        /// <summary>A share of the distance the game has for this kind of thing. More costs time in every frame, so no preset changes it.</summary>
        private static void Far(P id, string name, string help, float max) { Add(id, Distance, name, help, 25, max, 5, 100, Unit.Percent, false); }

        private static void Show(P id, string name, string help, float game) { Add(id, View, name, help, 0, 1, 1, game, Unit.Switch, false); }

        private static void Pick(P id, string name, string help) { Add(id, View, name, help, 0, Choices.Length - 1, 1, AsGame, Unit.Choice, false); }

        private static void Switch(P id, string group, string name, string help) { Add(id, group, name, help, 0, 1, 1, 1, Unit.Switch, true); }

        private static void Add(P id, string group, string name, string help, float min, float max, float step, float game, Unit unit, bool look)
        {
            All[(int)id] = new Param { Id = id, Group = group, Name = name, Help = help, Min = min, Max = max, Step = step, Game = game, Unit = unit, PartOfLook = look };
        }
    }
}
