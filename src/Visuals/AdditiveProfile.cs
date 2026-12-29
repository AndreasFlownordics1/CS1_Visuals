// Based in part on ShaderData.cs in Visibility Control, https://github.com/algernon-A/VisibilityControl
// Copyright (c) algernon (K. Algernon A. Sheppard), Quistar (Simon Ueng), aubergine10, Ronyx69. MIT license, see THIRD-PARTY.txt.
using System;
using System.Globalization;

namespace CS1Visuals
{
    /// <summary>
    /// The light of an additive shader asset, read from the name of its mesh.
    /// Formats from Ronyx69 and Quistar: times as numbers, or AlwaysOn, DayTime and NightTime.
    /// </summary>
    public struct AdditiveProfile
    {
        public enum Kind { None, Times, AlwaysOn, DayTime, NightTime, Modded, Container }

        public Kind Type;
        public float OnTime, OffTime, Fade, Intensity;

        public bool AlwaysLit { get { return Type == Kind.AlwaysOn || Type == Kind.Container || Type == Kind.Modded || Type == Kind.Times && OnTime == OffTime; } }
        public bool ByTwilight { get { return Type == Kind.DayTime || Type == Kind.NightTime; } }
        public bool OverlapsMidnight { get { return Type == Kind.Times && OnTime > OffTime; } }

        /// <summary>True when the mesh name belongs to an additive shader asset.</summary>
        public static bool Named(string meshName)
        {
            return !string.IsNullOrEmpty(meshName) && meshName.StartsWith("AdditiveShader", StringComparison.Ordinal);
        }

        /// <summary>Reads the times, fade and intensity from a mesh name. False when the name is not one of those assets.</summary>
        public static bool TryParse(string meshName, out AdditiveProfile profile)
        {
            profile = new AdditiveProfile();
            if (!Named(meshName) || meshName.Length < 15) return false;
            string text = meshName.Substring(14).Trim();
            if (text.Length == 0) return false;
            try
            {
                if (text[0] >= '0' && text[0] <= '9')
                {
                    int at;
                    profile.Type = Kind.Times;
                    profile.OnTime = ParseFloat(text, 0, out at);
                    profile.OffTime = ParseFloat(text, at, out at);
                    profile.Fade = ParseFloat(text, at, out at);
                    profile.Intensity = ParseFloat(text, at, out at);
                    return true;
                }
                if (text.StartsWith("AlwaysOn", StringComparison.Ordinal)) profile.Type = Kind.AlwaysOn;
                else if (text.StartsWith("Modded", StringComparison.Ordinal)) profile.Type = Kind.Modded;
                else if (text.StartsWith("DayTime", StringComparison.Ordinal)) { profile.Type = Kind.DayTime; profile.OnTime = 5f; profile.OffTime = 20f; }
                else if (text.StartsWith("NightTime", StringComparison.Ordinal)) { profile.Type = Kind.NightTime; profile.OnTime = 20f; profile.OffTime = 5f; }
                else if (text.StartsWith("Container", StringComparison.Ordinal)) profile.Type = Kind.Container;
                else return false;
                ParseFadeIntensity(text, ref profile);
                return true;
            }
            catch (Exception)
            {
                profile = new AdditiveProfile();
                return false;
            }
        }

        /// <summary>Whether the light is on at this hour. Night is the game's own night, or the hour Visuals shows.</summary>
        public bool Lit(float hour, bool night)
        {
            if (AlwaysLit) return true;
            if (Type == Kind.DayTime) return !night;
            if (Type == Kind.NightTime) return night;
            if (Type != Kind.Times) return false;
            if (OnTime == OffTime) return true;
            if (OverlapsMidnight) return hour >= OnTime || hour < OffTime;
            return hour >= OnTime && hour < OffTime;
        }

        private static void ParseFadeIntensity(string text, ref AdditiveProfile profile)
        {
            int at = text.IndexOf(' ');
            if (at < 0) return;
            profile.Fade = ParseFloat(text, at + 1, out at);
            profile.Intensity = ParseFloat(text, at, out at);
        }

        private static float ParseFloat(string text, int start, out int end)
        {
            int at = start;
            while (at < text.Length && text[at] != ' ') at++;
            end = at < text.Length ? at + 1 : at;
            if (at <= start) throw new FormatException("A number is missing in the mesh name.");
            return float.Parse(text.Substring(start, at - start), CultureInfo.InvariantCulture);
        }
    }
}
