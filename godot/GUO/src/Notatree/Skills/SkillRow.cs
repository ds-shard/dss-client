// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Input.Touch;

namespace GUO.Notatree.Skills
{
    /// <summary>
    /// A line of the skills window that is pressed whole: a name, and at its end a number, with a bar
    /// before it that shows how far a skill has come.
    /// </summary>
    internal sealed partial class SkillRow : Button
    {
        public const int Height = 20;

        private const int Pad = 6, Bar = 56, LockWidth = 12, SkillNumber = 40, PlainNumber = 26;

        private static readonly Color Own = new("7a4e12"), Lent = new("a8946a"), Empty = new("1c1812", 0.18f),
            Under = new("e0b050", 0.55f), Over = new("e0b050", 0.25f);

        private string _name = "", _number = "";
        private int _indent;
        private float? _far;
        private bool _lent, _stopped, _picked, _faint;

        public SkillRow(Action does)
        {
            CustomMinimumSize = new Vector2(0, Height);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            FocusMode = FocusModeEnum.None;
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            Pressed += does;
        }

        /// <summary>A plain line: a name and a number.</summary>
        public void Fill(string name, string number, bool picked) => Set(name, number, 0, null, false, false, picked, false);

        /// <summary>
        /// A skill's line. <paramref name="far"/> is how far it has come, from 0 to 1, <paramref name="lent"/>
        /// whether another skill gives it that, and <paramref name="stopped"/> whether practice teaches it nothing.
        /// </summary>
        public void Fill(string name, string number, int indent, float far, bool lent, bool stopped, bool picked) =>
            Set(name, number, indent, far, lent, stopped, picked, far <= 0f);

        private void Set(string name, string number, int indent, float? far, bool lent, bool stopped, bool picked, bool faint)
        {
            if ((name, number, indent, far, lent, stopped, picked, faint) == (_name, _number, _indent, _far, _lent, _stopped, _picked, _faint))
                return;
            (_name, _number, _indent, _far, _lent, _stopped, _picked, _faint) = (name, number, indent, far, lent, stopped, picked, faint);
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_picked || GetDrawMode() != DrawMode.Normal)
                DrawRect(new Rect2(Vector2.Zero, Size), _picked ? Under : Over);

            Font font = UoTheme.Font;
            float line = MathF.Round((Size.Y - font.GetHeight(UoTheme.FontSize)) / 2f + font.GetAscent(UoTheme.FontSize));
            float right = Size.X - Pad;
            int number = _far == null ? PlainNumber : SkillNumber;
            Color ink = _faint ? UoTheme.Muted : UoTheme.Ink;
            DrawString(font, new Vector2(right - number, line), _number, HorizontalAlignment.Right, number, UoTheme.FontSize, ink);
            right -= number + Pad;
            if (_far is float far)
            {
                var whole = new Rect2(right - Bar, MathF.Round(Size.Y / 2f) - 3, Bar, 6);
                DrawRect(whole, Empty);
                DrawRect(whole with { Size = new Vector2(far > 0f ? MathF.Max(1f, MathF.Round(Bar * MathF.Min(far, 1f))) : 0f, 6) }, _lent ? Lent : Own);
                right -= Bar + Pad;
                if (_stopped)
                    DrawLock(new Vector2(right - LockWidth + 2, MathF.Round(Size.Y / 2f)));
                right -= LockWidth;
            }
            float left = Pad + _indent;
            DrawString(font, new Vector2(left, line), Cut(font, _name, right - left), HorizontalAlignment.Left, -1, UoTheme.FontSize, ink);
        }

        /// <summary>A padlock of a few pixels: practice teaches this one nothing.</summary>
        private void DrawLock(Vector2 middle)
        {
            Color ink = UoTheme.Danger;
            DrawRect(new Rect2(middle + new Vector2(0, -1), new Vector2(9, 6)), ink);
            DrawRect(new Rect2(middle + new Vector2(1, -5), new Vector2(1, 4)), ink);
            DrawRect(new Rect2(middle + new Vector2(7, -5), new Vector2(1, 4)), ink);
            DrawRect(new Rect2(middle + new Vector2(2, -6), new Vector2(5, 1)), ink);
        }

        /// <summary>A name that does not fit ends in three dots, after the last word that does.</summary>
        private static string Cut(Font font, string name, float width)
        {
            float Long(string text) => font.GetStringSize(text, HorizontalAlignment.Left, -1, UoTheme.FontSize).X;
            string cut = name;
            for (int end = name.Length; end > 0 && Long(cut) > width; cut = name[..end].TrimEnd(' ', ',', '&') + "...")
                end = Math.Max(0, name.LastIndexOf(' ', end - 1));
            return cut;
        }
    }
}
