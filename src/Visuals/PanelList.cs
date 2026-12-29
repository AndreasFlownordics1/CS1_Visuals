using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Fields that show the name of what is chosen, and the list of names that opens from them. The game has such lists too, but draws them in
    /// its own units, so on most screens they would be blurred. Only one can be open at a time, so all fields share it.
    /// </summary>
    public partial class Panel
    {
        private const float LineHeight = 24, ListEdge = 5, ListGap = 4, SearchHeight = 28, MoreHeight = 26, ListBar = 12;
        /// <summary>A list this long gets a line to search in. The other number is how many names show at most.</summary>
        private const int SearchFrom = 14, MostLines = 19;

        /// <summary>A name to choose, or a heading when it has no key.</summary>
        private class Line
        {
            public string Key, Name;
            /// <summary>True for something of the player's own, which can be deleted in the list.</summary>
            public bool Own;
        }

        private class ListRow
        {
            public Line Line;
            public UIButton Button, Delete;
            public UILabel Heading;
            public UISlicedSprite Tick;
        }

        /// <summary>What a list is about.</summary>
        private class Choice
        {
            public Func<List<Line>> Lines;
            /// <summary>The key of the one in use, or null.</summary>
            public Func<string> Used;
            public Func<string, string> Help;
            public Action<string> Take, Delete;
            /// <summary>Two kinds of things that the Workshop has more of: the word for each, and what to open there.</summary>
            public string[][] More;
        }

        private readonly List<ListRow> _listRows = new List<ListRow>();
        /// <summary>All names of the open list, and those that fit the search.</summary>
        private List<Line> _lines;
        private readonly List<Line> _found = new List<Line>();
        private UIPanel _list, _listNames, _listTrack, _veil;
        private UISlicedSprite _listThumb, _searchEdge, _moreRule;
        private readonly UIButton[] _more = new UIButton[2];
        private UITextField _search;
        /// <summary>What has been typed there. The game's own line forgets that when the player clicks somewhere else.</summary>
        private string _sought = "";
        private UILabel _searchHint;
        /// <summary>Null while the list is closed.</summary>
        private Choice _choice;
        private int _topLine, _marked, _linesShown;
        private float _grabbed;

        /// <summary>A field with a name and a small arrow.</summary>
        private UIButton Field(UIComponent parent, float x, float y, float w, Func<string> help, Action open)
        {
            _kit.Shape(parent, UiKit.Thin, UiKit.Line, x, y, w, ChoiceHeight);
            UIButton b = _kit.Button(parent, "", 13, x, y, w, ChoiceHeight, open);
            b.textHorizontalAlignment = UIHorizontalAlignment.Left;
            _kit.Inset(b, 10, 26);
            UiKit.Ink(b, UiKit.Light);
            _kit.Shape(b, UiKit.Down, UiKit.Soft, w - 25, 1, UiKit.IconSize, UiKit.IconSize);
            Explain(b, help);
            return b;
        }

        /// <summary>Shortens a name to what a field has room for.</summary>
        private void ShowName(UIButton field, string name) { field.text = _kit.Fit(name, 13, field.width / _kit.Scale - 38); }

        private void BuildList()
        {
            // Lies below the list and above everything else, so a click beside the list only closes it.
            _veil = _kit.Area(_root, 0, 0, Width, Height);
            _veil.eventMouseDown += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); CloseList(); };
            _list = _kit.Area(_root, Pad, Top, Inner, 100);
            _list.canFocus = true;
            _list.eventMouseWheel += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); Scroll(e.wheelDelta > 0f ? -3 : 3); };
            const float around = UiKit.ShadowSize;
            _kit.Shape(_list, UiKit.Shadow, new Color(0f, 0f, 0f, ShadowDark), -around, 6 - around, Inner + 2 * around, 100 + 2 * around).anchor = UIAnchorStyle.All;
            _kit.Shape(_list, UiKit.Box, UiKit.Raise, 0, 0, Inner, 100).anchor = UIAnchorStyle.All;
            _kit.Shape(_list, UiKit.Thin, UiKit.Line, 0, 0, Inner, 100).anchor = UIAnchorStyle.All;

            const float wide = Inner - 2 * ListEdge;
            _searchEdge = _kit.Shape(_list, UiKit.Box, UiKit.Ground, ListEdge, ListEdge, wide, SearchHeight);
            _search = _kit.TextField(_list, 13, ListEdge, ListEdge, wide, SearchHeight);
            _searchHint = _kit.Label(_list, Text.SearchHint, 13, false, UiKit.Faint, ListEdge + 10, ListEdge + 2, wide - 20, SearchHeight - 4, UIHorizontalAlignment.Left);
            _search.eventTextChanged += delegate(UIComponent c, string text) { if (_choice == null || text == _sought) return; _sought = text; _topLine = 0; Search(); };
            _search.eventTextCancelled += delegate { if (_choice != null) _search.text = _sought; };

            _listNames = _kit.Area(_list, ListEdge, ListEdge, wide, MostLines * LineHeight);
            for (int i = 0; i < MostLines; i++)
            {
                ListRow r = new ListRow();
                r.Button = _kit.Button(_listNames, "", 13, 0, i * LineHeight, wide - ListBar, LineHeight, delegate { TakeLine(r.Line); });
                r.Button.textHorizontalAlignment = UIHorizontalAlignment.Left;
                _kit.Inset(r.Button, 26, 0);
                r.Tick = _kit.Shape(r.Button, UiKit.Tick, UiKit.Accent, 6, 5, UiKit.TickSize, UiKit.TickSize);
                r.Button.eventMouseEnter += delegate { Mark(_found.IndexOf(r.Line)); };
                Explain(r.Button, delegate { return LineHelp(r.Line); });
                r.Heading = _kit.Label(_listNames, "", 11, true, UiKit.Soft, 8, i * LineHeight + 2, wide - ListBar - 8, LineHeight - 2, UIHorizontalAlignment.Left);
                // Placed after the name, so it lies on top and gets its own clicks.
                r.Delete = _kit.IconButton(_listNames, UiKit.Close, wide - ListBar - 26, i * LineHeight, delegate { DeleteLine(r.Line); });
                Explain(r.Delete, Text.DeleteHelp);
                _listRows.Add(r);
            }

            _moreRule = _kit.Rule(_list, ListEdge, 0, wide);
            for (int i = 0; i < _more.Length; i++)
            {
                int which = i;
                _more[i] = _kit.Button(_list, "", 12.5f, ListEdge + i * wide / 2f, 0, wide / 2f, MoreHeight, delegate { string what = _choice.More[which][1]; CloseList(); _controller.OpenWorkshop(what); });
                Explain(_more[i], delegate { return _choice == null ? "" : string.Format(Text.FindMoreHelp, _choice.More[which][0].ToLowerInvariant()); });
            }

            _listTrack = _kit.Area(_list, Inner - ListEdge - ListBar, ListEdge, ListBar, 100);
            _listThumb = _kit.Shape(_listTrack, UiKit.Bar, UiKit.Faint, ListBar - 5, 0, 4, 20);
            _listTrack.eventMouseDown += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); if ((e.buttons & UIMouseButton.Left) != 0) DragBar(e, true); };
            _listTrack.eventMouseMove += delegate(UIComponent c, UIMouseEventParameter e) { if ((e.buttons & UIMouseButton.Left) != 0) DragBar(e, false); };
        }

        /// <summary>Opens the list below a field, or above it when there is more room.</summary>
        /// <param name="top">Where the field begins, from the top of the panel.</param>
        private void OpenList(float top, Choice choice)
        {
            if (_list == null) BuildList();
            _choice = choice;
            _lines = choice.Lines();
            bool search = _lines.Count >= SearchFrom, workshop = choice.More != null;
            float head = ListEdge + (search ? SearchHeight + ListGap : 0f), foot = ListEdge + (workshop ? MoreHeight + ListGap : 0f);
            float below = Top + Content - (top + ChoiceHeight + ListGap), above = top - ListGap - Top;
            _linesShown = Mathf.Clamp((int)((Mathf.Max(below, above) - head - foot) / LineHeight), 1, Mathf.Min(_lines.Count, MostLines));
            float tall = head + _linesShown * LineHeight + foot;
            _kit.Put(_list, Pad, above > below ? top - ListGap - tall : top + ChoiceHeight + ListGap, Inner, tall);
            _kit.Put(_listNames, ListEdge, head, Inner - 2 * ListEdge, _linesShown * LineHeight);
            _kit.Put(_listTrack, Inner - ListEdge - ListBar, head, ListBar, _linesShown * LineHeight);
            _moreRule.isVisible = workshop;
            for (int i = 0; i < _more.Length; i++)
            {
                _more[i].isVisible = workshop;
                if (workshop) _more[i].text = string.Format(Text.FindMore, choice.More[i][0].ToLowerInvariant());
                _more[i].relativePosition = new Vector3(_more[i].relativePosition.x, Mathf.Round((tall - ListEdge - MoreHeight) * _kit.Scale));
            }
            _moreRule.relativePosition = new Vector3(_moreRule.relativePosition.x, Mathf.Round((tall - foot + 1f) * _kit.Scale));
            _search.text = _sought = "";
            _search.isVisible = _searchEdge.isVisible = search;
            _veil.isVisible = _list.isVisible = true;
            _veil.BringToFront();
            _list.BringToFront();
            string used = choice.Used();
            _topLine = used == null ? 0 : _lines.FindIndex(delegate(Line l) { return l.Key == used; }) - _linesShown / 2;
            Search();
            HoldKeys();
        }

        /// <summary>While a list is open the keys belong to it and not to the game, also after a click on its bar or on a cross.</summary>
        private void HoldKeys()
        {
            UIComponent holder = _search.isVisible ? (UIComponent)_search : _list;
            if (holder.hasFocus) return;
            holder.Focus();
            if (_sought.Length > 0) _search.MoveToEnd();
        }

        private void CloseList()
        {
            if (_choice == null) return;
            _choice = null;
            _veil.isVisible = _list.isVisible = false;
            _pointed = null;
            ShowHelp();
        }

        /// <summary>Call when there is something new to choose from.</summary>
        private void RefreshList()
        {
            if (_choice == null) return;
            _lines = _choice.Lines();
            Search();
        }

        /// <summary>Keeps the names that have every word the player has typed.</summary>
        private void Search()
        {
            string[] words = _sought.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            _searchHint.isVisible = _search.isVisible && _sought.Length == 0;
            _found.Clear();
            Line heading = null;
            foreach (Line l in _lines)
            {
                if (l.Key == null) { heading = l; continue; }
                Line line = l;
                if (!Array.TrueForAll(words, delegate(string w) { return line.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0; })) continue;
                if (heading != null) _found.Add(heading);
                heading = null;
                _found.Add(l);
            }
            if (_found.Count == 0) _found.Add(new Line { Name = Text.NothingFound });
            string used = _choice.Used();
            _marked = words.Length > 0 ? _found.FindIndex(delegate(Line l) { return l.Key != null; }) : _found.FindIndex(delegate(Line l) { return l.Key != null && l.Key == used; });
            ShowLines();
        }

        private void ShowLines()
        {
            int most = Mathf.Max(0, _found.Count - _linesShown);
            _topLine = Mathf.Clamp(_topLine, 0, most);
            string used = _choice.Used();
            for (int i = 0; i < _listRows.Count; i++)
            {
                ListRow r = _listRows[i];
                int n = _topLine + i;
                r.Line = i < _linesShown && n < _found.Count ? _found[n] : null;
                bool name = r.Line != null && r.Line.Key != null;
                r.Button.isVisible = name;
                r.Heading.isVisible = r.Line != null && !name;
                r.Delete.isVisible = name && r.Line.Own;
                if (!name) { r.Heading.text = r.Line == null ? "" : r.Line.Name; continue; }
                r.Button.text = _kit.Fit(r.Line.Name, 13, Inner - 2 * ListEdge - ListBar - 30 - (r.Line.Own ? 26 : 0));
                r.Tick.isVisible = r.Line.Key == used;
                // The mouse and the arrow keys mark a name in the same way.
                r.Button.normalBgSprite = r.Button.hoveredBgSprite = r.Button.pressedBgSprite = r.Button.focusedBgSprite = n == _marked ? UiKit.Box : "";
                r.Button.color = r.Button.hoveredColor = r.Button.pressedColor = r.Button.focusedColor = UiKit.Line;
                UiKit.Ink(r.Button, UiKit.Light);
            }
            _listTrack.isVisible = most > 0;
            float all = _linesShown * LineHeight, thumb = ThumbHeight;
            _kit.Put(_listThumb, ListBar - 5, most == 0 ? 0f : (all - thumb) * _topLine / most, 4, thumb);
            ShowHelp();
        }

        private float ThumbHeight { get { return Mathf.Max(24f, _linesShown * LineHeight * _linesShown / Mathf.Max(_linesShown, _found.Count)); } }

        private void Mark(int line)
        {
            if (line < 0 || line == _marked) return;
            _marked = line;
            ShowLines();
        }

        private void Scroll(int lines)
        {
            int was = _topLine;
            _topLine += lines;
            // What is marked stays below the mouse.
            int most = Mathf.Max(0, _found.Count - _linesShown);
            if (_marked >= 0) _marked = Mathf.Clamp(_marked + Mathf.Clamp(_topLine, 0, most) - was, 0, _found.Count - 1);
            ShowLines();
        }

        private void DragBar(UIMouseEventParameter e, bool begin)
        {
            Vector2 hit;
            if (!_listTrack.GetHitPosition(e.ray, out hit)) return;
            float at = hit.y / _kit.Scale, thumb = ThumbHeight, room = _linesShown * LineHeight - thumb, top = _listThumb.relativePosition.y / _kit.Scale;
            // The bar follows from where it was taken hold of. A click beside it brings its middle there.
            if (begin) _grabbed = at >= top && at <= top + thumb ? at - top : thumb / 2f;
            _topLine = Mathf.RoundToInt((at - _grabbed) / Mathf.Max(1f, room) * Mathf.Max(0, _found.Count - _linesShown));
            ShowLines();
        }

        private string LineHelp(Line l) { return _choice == null || l == null || l.Key == null ? "" : _choice.Help(l.Key); }

        private void TakeLine(Line l)
        {
            if (_choice == null || l == null || l.Key == null) return;
            Action<string> take = _choice.Take;
            CloseList();
            take(l.Key);
        }

        private void DeleteLine(Line l)
        {
            if (_choice == null || l == null || !l.Own) return;
            _choice.Delete(l.Key);
            RefreshList();
        }

        /// <summary>The arrow keys go through the names and Enter takes one. Returns false for a key that means nothing here.</summary>
        private bool PressInList(KeyCode key)
        {
            int step = key == KeyCode.DownArrow ? 1 : key == KeyCode.UpArrow ? -1 : key == KeyCode.PageDown ? _linesShown - 1 : key == KeyCode.PageUp ? 1 - _linesShown : 0;
            if (key == KeyCode.Return || key == KeyCode.KeypadEnter) { if (_marked >= 0) TakeLine(_found[_marked]); return true; }
            if (step == 0) return false;
            int to = Mathf.Clamp(_marked + step, 0, _found.Count - 1), on = step > 0 ? 1 : -1;
            // Headings are passed over, and at an end the step back leads to the last name.
            while (to >= 0 && to < _found.Count && _found[to].Key == null) to += on;
            if (to < 0 || to >= _found.Count) return true;
            _marked = to;
            Line marked = _found[to];
            _pointed = delegate { return LineHelp(marked); };
            _topLine = Mathf.Clamp(_topLine, to - _linesShown + 1, to);
            // The heading above the first name shows too.
            if (_topLine > 0 && _topLine == to && _found[to - 1].Key == null) _topLine--;
            ShowLines();
            return true;
        }

        /// <summary>Closes the list when the player clicks on the city.</summary>
        private void TickList()
        {
            if (_choice == null) return;
            if (!Input.GetMouseButton(0)) { HoldKeys(); return; }
            Vector3[] corners = _root.GetCorners();
            Vector3 at = _root.GetUIView().uiCamera.ScreenToWorldPoint(Input.mousePosition);
            if (at.x < corners[0].x || at.x > corners[1].x || at.y > corners[0].y || at.y < corners[2].y) CloseList();
        }
    }
}
