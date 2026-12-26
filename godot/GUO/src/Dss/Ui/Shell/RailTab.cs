// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>A page's name on the rail of the panel, with its key at the end; the open one is lit.</summary>
    internal sealed partial class RailTab : Button, IReadOut
    {
        public const int Height = 30;

        private static readonly Color Lit = new("e0b050", 0.22f), Over = new("eeeade", 0.10f), Plate = new("eeeade", 0.14f);

        private readonly string _name;
        private string _key = "";
        private bool _open;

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

        public void Fill(string key, bool open)
        {
            if ((key, open) == (_key, _open))
                return;
            (_key, _open) = (key, open);
            QueueRedraw();
        }

        public override void _Draw()
        {
            bool over = GetDrawMode() != DrawMode.Normal;
            if (_open || over)
                DrawRect(new Rect2(Vector2.Zero, Size), _open ? Lit : Over);
            if (_open)
                DrawRect(new Rect2(0, 0, 3, Size.Y), UoTheme.Gold);

            Color ink = _open ? UoTheme.Gold : UoTheme.Cream;
            Font font = _open && !PlayerFont.Classic ? GameFont.Bold.Open() : UoTheme.Font;
            float line = MathF.Round((Size.Y - font.GetHeight(UoTheme.FontSize)) / 2f + font.GetAscent(UoTheme.FontSize));
            DrawString(font, new Vector2(12, line), _name, HorizontalAlignment.Left, -1, UoTheme.FontSize, ink);
            if (_key.Length == 0)
                return;
            float wide = MathF.Max(18, UoTheme.Font.GetStringSize(_key, HorizontalAlignment.Left, -1, 14).X + 8);
            var cap = new Rect2(Size.X - 8 - wide, MathF.Round(Size.Y / 2f) - 9, wide, 18);
            DrawRect(cap, Plate);
            float small = MathF.Round(cap.Position.Y + (18 - UoTheme.Font.GetHeight(14)) / 2f + UoTheme.Font.GetAscent(14));
            DrawString(UoTheme.Font, new Vector2(cap.Position.X, small), _key, HorizontalAlignment.Center, wide, 14, new Color(UoTheme.Cream, 0.85f));
        }
    }
}
