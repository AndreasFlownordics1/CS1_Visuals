using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Colors, shapes and small builders for the panel. Places and sizes are given in units of 1/1080 of the screen height, like the
    /// game's own interface, but drawn in whole screen pixels. That keeps text and lines sharp on large screens.
    /// </summary>
    public class UiKit
    {
        // Neutral greys: a colored panel would change how the picture next to it looks. The game keeps few steps of dark colors, so
        // red, green and blue must be equal there or they drift apart. The accent marks only what the player has chosen.
        public static readonly Color32 Ground = Grey(29), Raise = Grey(46), Chosen = Grey(64), Line = Grey(70), Faint = Grey(116), Soft = Grey(170);
        public static readonly Color32 Light = new Color32(237, 235, 231, 255);
        public static readonly Color32 Accent = new Color32(217, 183, 124, 255);

        public const string Box = "box", Thin = "thin", Thick = "thick", Corner = "corner", Sheet = "sheet", Shadow = "shadow", Fade = "fade", Dot = "dot", Bar = "bar";
        public const string Close = "close", Undo = "undo", Reset = "reset", Less = "less", More = "more", Before = "before", Next = "next", Down = "down", Folder = "folder", Split = "split", Tick = "tick";
        public const float IconSize = 24, TickSize = 15, ShadowSize = 26;
        /// <summary>The game places text this many screen pixels too high to look centered, on every screen.</summary>
        private const int TextDrop = 2;

        public readonly UITextureAtlas Atlas;
        /// <summary>Screen pixels for each unit.</summary>
        public readonly float Scale;
        private readonly Camera _screen;
        private readonly int _wide, _tall;
        private readonly UIFont _regular, _bold;
        private UIFont _tallFont;
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private readonly List<Drawing> _drawings = new List<Drawing>();

        private static Color32 Grey(byte v) { return new Color32(v, v, v, 255); }

        /// <summary>How much of a pixel a shape covers, from 0 to 1. y grows downwards.</summary>
        private delegate float Cover(float x, float y);

        private class Drawing
        {
            public string Name;
            public int Wide, High, Border;
            public Cover Cover;
        }

        public UiKit()
        {
            UIView view = UIView.GetAView();
            _screen = view.uiCamera;
            _wide = _screen.pixelWidth;
            _tall = _screen.pixelHeight;
            Scale = Mathf.Clamp(_tall / (float)view.fixedHeight, 0.5f, 4f);
            _regular = Find("OpenSans-Regular", view.defaultFont);
            _bold = Find("OpenSans-Semibold", view.defaultFont);
            DrawShapes();
            Atlas = Pack(view.defaultAtlas.material);
        }

        /// <summary>True when the player has picked another resolution. Then the panel has to be built again.</summary>
        public bool Outdated { get { return _screen != null && (_screen.pixelWidth != _wide || _screen.pixelHeight != _tall); } }

        private static UIFont Find(string name, UIFont other)
        {
            foreach (UIFont f in Resources.FindObjectsOfTypeAll<UIFont>()) if (f.name == name && f.isValid) return f;
            return other;
        }

        public void Destroy()
        {
            foreach (UnityEngine.Object o in _owned) if (o != null) UnityEngine.Object.Destroy(o);
            _owned.Clear();
        }

        public T Own<T>(T o) where T : UnityEngine.Object { _owned.Add(o); return o; }

        // Shapes. All are white and get their color from the control.

        private void DrawShapes()
        {
            float round = 4f * Scale, thin = Mathf.Max(1f, Mathf.Round(Scale * 0.75f)), thick = Mathf.Max(2f, Mathf.Round(Scale * 1.5f));
            int edge = Mathf.CeilToInt(round) + 1, all = 2 * edge + 2;
            Stretchy(Box, all, edge, delegate(float x, float y) { return Inside(Rounded(x, y, all, round)); });
            Stretchy(Thin, all, edge, delegate(float x, float y) { return Ring(Rounded(x, y, all, round), thin); });
            Stretchy(Thick, all, edge, delegate(float x, float y) { return Ring(Rounded(x, y, all, round), thick); });
            // Covers the square corners of a picture, so that it looks round.
            Stretchy(Corner, all, edge, delegate(float x, float y) { return 1f - Inside(Rounded(x, y, all, round)); });
            int sheet = Mathf.CeilToInt(7f * Scale) + 1, whole = 2 * sheet + 2;
            Stretchy(Sheet, whole, sheet, delegate(float x, float y) { return Inside(Rounded(x, y, whole, 7f * Scale)); });
            float soft = ShadowSize * Scale;
            int far = Mathf.CeilToInt(soft * 1.4f), wide = 2 * far + 2;
            Stretchy(Shadow, wide, far, delegate(float x, float y)
            {
                float near = Mathf.Clamp01(-Rounded(x, y, wide, soft * 1.2f) / soft);
                return near * near * (3f - 2f * near);
            });
            Add(Bar, 8, 8, 0, delegate { return 1f; });
            int tall = Mathf.CeilToInt(48f * Scale);
            Add(Fade, 8, tall, 0, delegate(float x, float y) { float t = y / tall; return t * t * (3f - 2f * t); });
            int dot = Mathf.CeilToInt(16f * Scale);
            Add(Dot, dot, dot, 0, delegate(float x, float y) { return Inside(Rounded(x, y, dot, dot / 2f)); });

            // Icons, in lines on a grid of 24 by 24.
            Icon(Close, 7.5f, 7.5f, 16.5f, 16.5f, 16.5f, 7.5f, 7.5f, 16.5f);
            Icon(Less, 7.5f, 12, 16.5f, 12);
            Icon(More, 7.5f, 12, 16.5f, 12, 12, 7.5f, 12, 16.5f);
            Icon(Before, 13.5f, 7.5f, 9, 12, 9, 12, 13.5f, 16.5f);
            Icon(Next, 10.5f, 7.5f, 15, 12, 15, 12, 10.5f, 16.5f);
            Icon(Down, 7.5f, 10.5f, 12, 15, 12, 15, 16.5f, 10.5f);
            Icon(Folder, 5, 7.5f, 10, 7.5f, 10, 7.5f, 12, 9.5f, 12, 9.5f, 19, 9.5f, 19, 9.5f, 19, 17.5f, 19, 17.5f, 5, 17.5f, 5, 17.5f, 5, 7.5f);
            Icon(Undo, delegate(float x, float y) { return Arc(x, y, 14.5f, 14f, 4f, -90f, 90f); }, 5.5f, 10, 14.5f, 10, 14.5f, 18, 10, 18, 5.5f, 10, 9, 6.5f, 5.5f, 10, 9, 13.5f);
            Icon(Reset, delegate(float x, float y) { return Arc(x, y, 12f, 12.5f, 5f, -90f, 180f); }, 12, 7.5f, 9.5f, 7.5f, 9.5f, 7.5f, 12, 5, 9.5f, 7.5f, 12, 10);
            Icon(Tick, TickSize, null, 3.8f, 7.8f, 6.4f, 10.4f, 6.4f, 10.4f, 11.4f, 4.8f);
            // A circle with one half filled, for before and after.
            int size = Mathf.RoundToInt(IconSize * Scale);
            Add(Split, size, size, 0, delegate(float x, float y)
            {
                float from = Mathf.Sqrt((x - size / 2f) * (x - size / 2f) + (y - size / 2f) * (y - size / 2f)) - 6.5f * Scale;
                return Mathf.Max(Ring(from, 1.5f * Scale), Mathf.Min(Inside(from), Inside(size / 2f - x)));
            });
        }

        private void Stretchy(string name, int size, int border, Cover cover) { Add(name, size, size, border, cover); }

        private void Add(string name, int wide, int high, int border, Cover cover)
        {
            _drawings.Add(new Drawing { Name = name, Wide = wide, High = high, Border = border, Cover = cover });
        }

        private void Icon(string name, params float[] lines) { Icon(name, IconSize, null, lines); }

        private void Icon(string name, Cover bend, params float[] lines) { Icon(name, IconSize, bend, lines); }

        /// <param name="grid">Width and height in units, which the lines count in too.</param>
        /// <param name="bend">Distance to a curved part, or null.</param>
        /// <param name="lines">Start x, start y, end x and end y of each line.</param>
        private void Icon(string name, float grid, Cover bend, params float[] lines)
        {
            int size = Mathf.RoundToInt(grid * Scale);
            Add(name, size, size, 0, delegate(float px, float py)
            {
                float x = px * grid / size, y = py * grid / size, near = bend == null ? 99f : bend(x, y);
                for (int i = 0; i < lines.Length; i += 4) near = Mathf.Min(near, ToLine(x, y, lines[i], lines[i + 1], lines[i + 2], lines[i + 3]));
                return Mathf.Clamp01((0.75f - near) * Scale + 0.5f);
            });
        }

        /// <summary>Distance to the edge of a square with round corners. Below 0 is inside.</summary>
        private static float Rounded(float x, float y, float size, float radius)
        {
            float dx = Mathf.Abs(x - size / 2f) - size / 2f + radius, dy = Mathf.Abs(y - size / 2f) - size / 2f + radius;
            float ax = Mathf.Max(dx, 0f), ay = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
        }

        private static float Inside(float distance) { return Mathf.Clamp01(0.5f - distance); }

        private static float Ring(float distance, float width) { return Inside(distance) - Inside(distance + width); }

        private static float ToLine(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
            dx = x - ax - t * dx; dy = y - ay - t * dy;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Distance to a part of a circle. Angles are in degrees, clockwise from the right.</summary>
        private static float Arc(float x, float y, float cx, float cy, float radius, float from, float to)
        {
            x -= cx; y -= cy;
            float middle = (from + to) / 2f, off = Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(y, x) * Mathf.Rad2Deg, middle));
            if (off <= (to - from) / 2f) return Mathf.Abs(Mathf.Sqrt(x * x + y * y) - radius);
            float a = from * Mathf.Deg2Rad, b = to * Mathf.Deg2Rad;
            float ax = x - radius * Mathf.Cos(a), ay = y - radius * Mathf.Sin(a), bx = x - radius * Mathf.Cos(b), by = y - radius * Mathf.Sin(b);
            return Mathf.Sqrt(Mathf.Min(ax * ax + ay * ay, bx * bx + by * by));
        }

        /// <summary>Puts all drawings side by side in one texture.</summary>
        private UITextureAtlas Pack(Material like)
        {
            const int gap = 2;
            int wide = gap, high = 0;
            foreach (Drawing d in _drawings) { wide += d.Wide + gap; high = Mathf.Max(high, d.High); }
            Color32[] pixels = new Color32[wide * high];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 0);
            Texture2D t = Own(new Texture2D(wide, high, TextureFormat.ARGB32, false));
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            UITextureAtlas atlas = Own(ScriptableObject.CreateInstance<UITextureAtlas>());
            atlas.name = "CS1_Visuals";
            Material m = Own(new Material(like));
            m.mainTexture = t;
            atlas.material = m;
            int left = gap;
            foreach (Drawing d in _drawings)
            {
                for (int y = 0; y < d.High; y++)
                    for (int x = 0; x < d.Wide; x++)
                        pixels[(d.High - 1 - y) * wide + left + x] = new Color32(255, 255, 255, (byte)(d.Cover(x + 0.5f, y + 0.5f) * 255f + 0.5f));
                // The plain bar is stretched a lot, so its edges must not touch the empty pixels next to it.
                float inset = d.Name == Bar ? 2f : d.Name == Fade ? 1f : 0f;
                Rect place = new Rect((left + inset) / wide, d.Name == Bar ? inset / high : 0f, (d.Wide - 2f * inset) / wide, (d.High - (d.Name == Bar ? 2f * inset : 0f)) / high);
                atlas.AddSprite(new UITextureAtlas.SpriteInfo { name = d.Name, texture = t, region = place, border = new RectOffset(d.Border, d.Border, d.Border, d.Border) });
                left += d.Wide + gap;
            }
            t.SetPixels32(pixels);
            t.Apply(false);
            _drawings.Clear();
            return atlas;
        }

        // Builders

        /// <summary>A part of the interface with nothing around it. Everything inside is drawn in screen pixels.</summary>
        public T Root<T>(string name, float w, float h) where T : UIComponent
        {
            T c = UIView.GetAView().AddUIComponent(typeof(T)) as T;
            c.name = name;
            c.transform.localScale = new Vector3(1f / Scale, 1f / Scale, 1f);
            c.size = new Vector2(Mathf.Round(w * Scale), Mathf.Round(h * Scale));
            return c;
        }

        public static T Add<T>(UIComponent parent) where T : UIComponent
        {
            T c = parent.AddUIComponent<T>();
            // Unity lets a new part keep its size on the screen, so it has to be told to follow the scale of the root.
            c.transform.localScale = Vector3.one;
            return c;
        }

        /// <summary>Places a part inside another. Both edges are rounded, so neighbours never leave a gap.</summary>
        public void Put(UIComponent c, float x, float y, float w, float h)
        {
            float left = Mathf.Round(x * Scale), top = Mathf.Round(y * Scale);
            c.size = new Vector2(Mathf.Round((x + w) * Scale) - left, Mathf.Round((y + h) * Scale) - top);
            c.relativePosition = new Vector3(left, top);
        }

        public UIPanel Area(UIComponent parent, float x, float y, float w, float h)
        {
            UIPanel p = Add<UIPanel>(parent);
            Put(p, x, y, w, h);
            return p;
        }

        public UISlicedSprite Shape(UIComponent parent, string sprite, Color32 color, float x, float y, float w, float h)
        {
            UISlicedSprite s = Add<UISlicedSprite>(parent);
            s.atlas = Atlas;
            // Before the size, because a sprite with borders cannot be smaller than them.
            s.spriteName = sprite;
            s.color = color;
            s.isInteractive = false;
            Put(s, x, y, w, h);
            return s;
        }

        /// <summary>A line one screen pixel wide, or two on the largest screens.</summary>
        public UISlicedSprite Rule(UIComponent parent, float x, float y, float w)
        {
            UISlicedSprite s = Shape(parent, Bar, Line, x, y, w, 1f);
            s.height = Mathf.Max(1f, Mathf.Round(Scale * 0.6f));
            return s;
        }

        public UITextureSprite Picture(UIComponent parent, Texture texture, float x, float y, float w, float h)
        {
            UITextureSprite s = Add<UITextureSprite>(parent);
            s.texture = texture;
            s.isInteractive = false;
            Put(s, x, y, w, h);
            return s;
        }

        /// <param name="size">Height of the letters' line in units, 16 for the game's normal text.</param>
        public UILabel Label(UIComponent parent, string text, float size, bool bold, Color32 color, float x, float y, float w, float h, UIHorizontalAlignment align)
        {
            UILabel l = Add<UILabel>(parent);
            l.autoSize = false;
            l.font = bold ? _bold : _regular;
            l.textScale = TextScale(size);
            // More than one line fits only in a tall label.
            bool lines = h > 2f * size;
            l.wordWrap = lines;
            l.textColor = color;
            l.textAlignment = align;
            l.verticalAlignment = lines ? UIVerticalAlignment.Top : UIVerticalAlignment.Middle;
            l.text = text;
            l.isInteractive = false;
            Put(l, x, y, w, h);
            l.relativePosition += new Vector3(0, TextDrop);
            return l;
        }

        /// <summary>A line to type in. The plain bar draws the cursor and marks what is selected.</summary>
        public UITextField TextField(UIComponent parent, float size, float x, float y, float w, float h)
        {
            UITextField t = Add<UITextField>(parent);
            // Around the letters, from the top of a capital to the foot of a y.
            int line = Mathf.RoundToInt(1.15f * size * Scale);
            t.atlas = Atlas;
            t.font = FontFor(line);
            t.textScale = TextScale(size);
            t.textColor = Light;
            t.horizontalAlignment = UIHorizontalAlignment.Left;
            t.normalBgSprite = t.hoveredBgSprite = t.focusedBgSprite = t.disabledBgSprite = "";
            t.selectionSprite = Bar;
            t.selectionBackgroundColor = Line;
            t.cursorWidth = Mathf.Max(1, Mathf.RoundToInt(Scale));
            t.cursorBlinkTime = 0.5f;
            t.maxLength = 48;
            t.builtinKeyNavigation = true;
            t.readOnly = false;
            t.selectOnFocus = true;
            Put(t, x, y, w, h);
            // The game begins a capital letter exactly at the upper edge, and the cursor fills everything between the edges. So they lie close around the letters.
            int air = Mathf.Max(0, Mathf.RoundToInt((t.height - 0.92f * size * Scale) / 2f)), side = Mathf.RoundToInt(10f * Scale);
            t.padding = new RectOffset(side, side, air, Mathf.Max(0, (int)t.height - air - line));
            return t;
        }

        /// <summary>The game marks selected text as high as a line is in the font, whatever the size of the letters. On large screens that is too little, so there the font is copied with taller lines.</summary>
        private UIFont FontFor(int line)
        {
            UIDynamicFont font = _regular as UIDynamicFont;
            if (font == null || font.lineHeight >= line) return _regular;
            if (_tallFont != null && _tallFont.lineHeight >= line) return _tallFont;
            UIDynamicFont copy = Own(UnityEngine.Object.Instantiate(font));
            // The letters stay where they are as long as the space below them does.
            copy.baseline += line - copy.lineHeight;
            copy.lineHeight = line;
            _tallFont = copy;
            return copy;
        }

        /// <summary>The game draws letters in whole pixels and rounds up, which on small screens cuts text off. So the size is rounded here.</summary>
        private float TextScale(float size) { return Mathf.Floor(size * Scale + 0.5f) / 16f; }

        /// <summary>How wide a line of text is, in units.</summary>
        public float Measure(string text, float size)
        {
            using (UIFontRenderer r = _regular.ObtainRenderer())
            {
                r.maxSize = new Vector2(4096, 4096);
                r.pixelRatio = 1f;
                r.textScale = TextScale(size);
                return r.MeasureString(text).x / Scale;
            }
        }

        /// <summary>Shortens a text that is too wide, such as the name of a LUT from the Workshop.</summary>
        public string Fit(string text, float size, float width)
        {
            if (Measure(text, size) <= width) return text;
            while (text.Length > 1 && Measure(text + "...", size) > width) text = text.Substring(0, text.Length - 1);
            return text.TrimEnd() + "...";
        }

        /// <summary>A button with text and no background until it is pointed at.</summary>
        public UIButton Button(UIComponent parent, string text, float size, float x, float y, float w, float h, Action click)
        {
            UIButton b = Add<UIButton>(parent);
            Style(b, text, size);
            Put(b, x, y, w, h);
            OnClick(b, click);
            Choose(b, false);
            return b;
        }

        public void Style(UIButton b, string text, float size)
        {
            b.atlas = Atlas;
            b.font = _regular;
            b.text = text;
            b.textScale = TextScale(size);
            b.textHorizontalAlignment = UIHorizontalAlignment.Center;
            b.textVerticalAlignment = UIVerticalAlignment.Middle;
            Inset(b, 0, 0);
        }

        /// <summary>Keeps the text of a button away from its sides.</summary>
        public void Inset(UIButton b, float left, float right)
        {
            // Half of the space above moves centered text down.
            b.textPadding = new RectOffset(Mathf.RoundToInt(left * Scale), Mathf.RoundToInt(right * Scale), 2 * TextDrop, 0);
        }

        public UIButton IconButton(UIComponent parent, string icon, float x, float y, Action click)
        {
            UIButton b = Button(parent, "", 12, x, y, IconSize, IconSize, click);
            ShowIcon(b, icon);
            Tint(b, Soft);
            return b;
        }

        public static void ShowIcon(UIButton b, string icon)
        {
            b.normalBgSprite = b.hoveredBgSprite = b.pressedBgSprite = b.focusedBgSprite = b.disabledBgSprite = "";
            b.normalFgSprite = b.hoveredFgSprite = b.pressedFgSprite = b.focusedFgSprite = b.disabledFgSprite = icon;
            b.foregroundSpriteMode = UIForegroundSpriteMode.Stretch;
        }

        public static void Tint(UIButton b, Color32 rest)
        {
            b.color = b.focusedColor = rest;
            b.hoveredColor = b.pressedColor = Light;
            b.disabledColor = Line;
        }

        public static void OnClick(UIComponent c, Action click)
        {
            if (click == null) return;
            MouseEventHandler handler = delegate(UIComponent x, UIMouseEventParameter e) { e.Use(); click(); };
            c.eventClick += handler;
            // The game reports a quick second click only as a double click.
            c.eventDoubleClick += handler;
        }

        /// <summary>One of several choices. Quiet until it is chosen or pointed at.</summary>
        public static void Choose(UIButton b, bool chosen)
        {
            b.normalBgSprite = b.focusedBgSprite = chosen ? Box : "";
            b.hoveredBgSprite = b.pressedBgSprite = Box;
            b.disabledBgSprite = "";
            b.color = b.focusedColor = Chosen;
            b.hoveredColor = b.pressedColor = chosen ? Chosen : Raise;
            Ink(b, chosen ? Light : Soft);
        }

        /// <summary>Only text, like a link.</summary>
        public static void Plain(UIButton b, Color32 rest)
        {
            ShowIcon(b, "");
            Ink(b, rest);
        }

        public static void Ink(UIButton b, Color32 rest)
        {
            b.textColor = b.focusedTextColor = rest;
            b.hoveredTextColor = b.pressedTextColor = Light;
            b.disabledTextColor = Faint;
        }
    }
}
