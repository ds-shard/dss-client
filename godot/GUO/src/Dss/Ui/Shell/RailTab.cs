// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;
using GUO.Input;

namespace GUO.Dss.Ui
{
    /// <summary>A page's name on the rail of the panel, with its key at the end; the open one is lit.</summary>
    internal sealed partial class RailTab : Button, IReadOut
    {
        public const int Height = 24;

        private static readonly Color Lit = new("e0b050", 0.22f), Over = new("eeeade", 0.10f), Plate = new("eeeade", 0.07f);

        private readonly string _name;
        private string _key = "";
        private bool _open, _out;

        public RailTab(PageId id, Action does)
        {
            Id = id;
            _name = PanelMap.Name(id);
            CustomMinimumSize = new Vector2(0, Height);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            FocusMode = FocusModeEnum.None;
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            Pressed += does;
        }

        public PageId Id { get; }

        public string ReadOut => _name;

        /// <param name="outside">Whether the page has a window of its own: its name is fainter then.</param>
        public void Fill(string key, bool open, bool outside)
        {
            if ((key, open, outside) == (_key, _open, _out))
                return;
            (_key, _open, _out) = (key, open, outside);
            QueueRedraw();
        }

        public override void _Draw()
        {
            bool over = GetDrawMode() != DrawMode.Normal;
            if (_open || over)
                DrawRect(new Rect2(Vector2.Zero, Size), _open ? Lit : Over);
            if (_open)
                DrawRect(new Rect2(0, 0, 3, Size.Y), UoTheme.Gold);

            Color ink = _open ? UoTheme.Gold : new Color(UoTheme.Cream, _out ? 0.6f : 1f);
            Font font = _open && !PlayerFont.Classic ? GameFont.Bold.Open() : UoTheme.Font;
            const int textSize = 13, capSize = 11, capHeight = 15;
            float line = MathF.Round((Size.Y - font.GetHeight(textSize)) / 2f + font.GetAscent(textSize));
            this.Write(font, new Vector2(8, line), _name, HorizontalAlignment.Left, -1, textSize, ink);
            if (_key.Length == 0 || InputMode.Current != InputKind.KeyboardMouse)
                return;
            float wide = MathF.Max(15, UoTheme.Font.GetStringSize(_key, HorizontalAlignment.Left, -1, capSize).X + 6);
            var cap = new Rect2(Size.X - 6 - wide, MathF.Round((Size.Y - capHeight) / 2f), wide, capHeight);
            DrawRect(cap, Plate);
            float small = MathF.Round(cap.Position.Y + (capHeight - UoTheme.Font.GetHeight(capSize)) / 2f + UoTheme.Font.GetAscent(capSize));
            this.Write(UoTheme.Font, new Vector2(cap.Position.X, small), _key, HorizontalAlignment.Center, wide, capSize, new Color(UoTheme.Cream, 0.6f));
        }
    }
}
