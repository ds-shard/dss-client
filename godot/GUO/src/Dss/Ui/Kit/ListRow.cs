// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using Godot;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>A line of a list that is pressed whole, with a picture before it when it is about an item.</summary>
    internal sealed partial class ListRow : Button, IReadOut
    {
        public const int Height = 24, TallHeight = 40;

        private const int Pad = 6, BarWidth = 64, Small = 14;

        private static readonly Color Under = new("e0b050", 0.55f), Over = new("e0b050", 0.25f), Rule = new("5c554a", 0.35f),
            Empty = new("1c1812", 0.18f), Done = new("7a4e12");

        private RowText _text;
        private ItemLook _look;
        private Texture2D _picture;
        private bool _picked, _faint;

        public ListRow(Action does = null)
        {
            CustomMinimumSize = new Vector2(0, Height);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            FocusMode = FocusModeEnum.None;
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            if (does != null)
                Pressed += does;
        }

        public string ReadOut => string.Join(" | ", new[] { _text.Name, _text.Said, _text.Below }.Where(said => !string.IsNullOrEmpty(said)));

        /// <summary>The item the line is about, or 0.</summary>
        public uint Serial => _look.Serial;

        /// <summary>Says what the line says now. It costs nothing when that is what it said before.</summary>
        public void Fill(RowText text, bool picked = false, bool faint = false, ItemLook look = default)
        {
            if (text == _text && picked == _picked && faint == _faint && look == _look)
                return;
            if (look.Graphic != _look.Graphic || look.Hue != _look.Hue)
                _picture = null;
            (_text, _picked, _faint, _look) = (text, picked, faint, look);
            CustomMinimumSize = new Vector2(0, string.IsNullOrEmpty(text.Below) && look.Graphic == 0 ? Height : TallHeight);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (_picture == null && _look.Graphic != 0 && IsVisibleInTree() && (_picture = ItemArt.Of(_look)) != null)
                QueueRedraw();
        }

        public override void _Draw()
        {
            if (_picked || GetDrawMode() != DrawMode.Normal)
                DrawRect(new Rect2(Vector2.Zero, Size), _picked ? Under : Over);
            DrawRect(new Rect2(Pad, Size.Y - 1, Size.X - 2 * Pad, 1), Rule);

            Font font = UoTheme.Font;
            float left = Pad, right = Size.X - Pad;
            if (_look.Graphic != 0)
            {
                if (_picture != null)
                {
                    var room = new Vector2(36, Size.Y - 4);
                    Vector2 size = _picture.GetSize();
                    float shrink = 1f;
                    while (size.X * shrink > room.X || size.Y * shrink > room.Y)
                        shrink /= 2f;
                    size = (size * shrink).Round();
                    DrawTextureRect(_picture, new Rect2((new Vector2(left, 2) + (room - size) / 2f).Round(), size), false);
                }
                left += 36 + Pad;
            }

            bool two = !string.IsNullOrEmpty(_text.Below);
            float middle = two ? Size.Y * 0.32f : Size.Y / 2f;
            float line = Line(font, middle, UoTheme.FontSize);
            Color ink = _faint ? UoTheme.Muted : UoTheme.Ink;
            if (!string.IsNullOrEmpty(_text.Said))
            {
                float wide = Wide(font, _text.Said, UoTheme.FontSize);
                DrawString(font, new Vector2(right - wide, line), _text.Said, HorizontalAlignment.Left, -1, UoTheme.FontSize, ink);
                right -= wide + Pad;
            }
            if (_text.Far is float far)
            {
                var whole = new Rect2(right - BarWidth, MathF.Round(middle) - 3, BarWidth, 6);
                DrawRect(whole, Empty);
                DrawRect(whole with { Size = new Vector2(MathF.Round(BarWidth * Math.Clamp(far, 0f, 1f)), 6) }, Done);
                right -= BarWidth + Pad;
            }
            DrawString(font, new Vector2(left, line), Cut(font, _text.Name ?? "", right - left, UoTheme.FontSize), HorizontalAlignment.Left, -1, UoTheme.FontSize, ink);
            if (two)
                DrawString(font, new Vector2(left, Line(font, Size.Y * 0.72f, Small)), Cut(font, _text.Below, Size.X - Pad - left, Small),
                    HorizontalAlignment.Left, -1, Small, UoTheme.Muted);
        }

        private static float Line(Font font, float middle, int size) =>
            MathF.Round(middle - font.GetHeight(size) / 2f + font.GetAscent(size));

        private static float Wide(Font font, string text, int size) => font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;

        /// <summary>A text that does not fit ends in three dots: after a word, or inside the only one there is.</summary>
        public static string Cut(Font font, string text, float width, int size)
        {
            if (Wide(font, text, size) <= width)
                return text;
            string cut = text;
            for (int end = text.LastIndexOf(' '); end > 0; end = text.LastIndexOf(' ', end - 1))
            {
                cut = text[..end].TrimEnd(' ', ',', ';', ':', '&') + "...";
                if (Wide(font, cut, size) <= width)
                    return cut;
            }
            for (int end = text.Length - 1; end > 0; end--)
                if (Wide(font, cut = text[..end].TrimEnd() + "...", size) <= width)
                    return cut;
            return "";
        }
    }
}
