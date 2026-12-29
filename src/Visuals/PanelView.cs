using System;
using System.Collections.Generic;
using ColossalFramework.UI;

namespace CS1Visuals
{
    /// <summary>The page about what the game shows on top of the city. It has no sliders, only what is on, off or left to the game.</summary>
    public partial class Panel
    {
        private void BuildView(UIPanel page)
        {
            string off = Taken(Params.View);
            if (off != null) { Note(page, off, 0); return; }
            float y = Heading(page, Text.InCity, 0);
            y = Pairs(page, y, P.ProblemIcons, P.Borders, P.RoadNames, P.DistrictNames, P.Buildings, P.DarkInfoViews);
            _kit.Rule(Block(page, Pad, y + 9, Inner, 2), 0, 0, Inner);
            y = Heading(page, Text.WhileBuilding, y + 20);
            foreach (P id in new P[] { P.Contours, P.Zones, P.Districts }) { AddPick(page, id, y); y += 32; }
            y = Pairs(page, y + 2, P.ToolColors, P.ZoneGrid, P.ToolText, P.ZoneColors, P.ToolSizes, P.ToolViews);
            if (_controller.ToggleItToo) Note(page, Text.ToggleItToo, y + 8);
        }

        private float Heading(UIComponent page, string text, float y)
        {
            _kit.Label(Block(page, Pad, y, Inner, 20), text, 12, false, UiKit.Soft, 0, 0, Inner, 20, UIHorizontalAlignment.Left);
            return y + 24;
        }

        /// <summary>Two switches in each row. Returns where the next row would begin.</summary>
        private float Pairs(UIComponent page, float y, params P[] ids)
        {
            for (int i = 0; i < ids.Length; i += 2, y += 28) AddSwitches(page, null, null, new List<Param> { Params.Get(ids[i]), Params.Get(ids[i + 1]) }, y);
            return y;
        }

        private void AddPick(UIComponent page, P id, float y)
        {
            Pick pick = new Pick { Id = id };
            Choices(page, y, Params.Get(id).Name, pick.Buttons, Params.Choices, delegate(string name) { return Text.ChoiceHelp(id, Array.IndexOf(Params.Choices, name)); }, delegate(Settings x, int choice) { x[id] = choice; });
            _picks.Add(pick);
        }
    }
}
