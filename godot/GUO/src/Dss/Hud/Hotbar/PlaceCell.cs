// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Hud
{
    /// <summary>
    /// One place of the bar of keys: its key in the corner, what is in it, how many there are, and a word
    /// over it when the key would do nothing.
    /// </summary>
    internal sealed partial class PlaceCell : Button, IReadOut
    {
        private const int Small = 11, Number = 13;

        private static readonly Color Bed = new("14100b", 0.80f), EmptyBed = new("14100b", 0.45f), Lit = new("e0b050", 0.30f),
            Edge = new("8a6a2c"), Plate = new("e6dcc2"), PlateEdge = new("6d5a35"), Band = new("14100b", 0.88f);

        private readonly DragStart _drag = new();
        private Place _place = Place.None;
        private PlaceState _state;
        private int _amount;
        private bool _taken, _filled, _lit, _quiet;
        private Texture2D _picture;
        private string _letters = "", _name = "";

        /// <summary>The player clicked it, or pressed Enter on it.</summary>
        public Action<PlaceCell> Clicked;

        /// <summary>The player drags what is in it.</summary>
        public Action<PlaceCell> Dragged;

        /// <summary>The button that dragged came up.</summary>
        public Action<PlaceCell> LetGo;

        public PlaceCell(int at)
        {
            At = at;
            FocusMode = FocusModeEnum.None;
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            Pressed += () =>
            {
                if (!_drag.Dragged)
                    Clicked?.Invoke(this);
            };
        }

        /// <summary>Which place it is, from 0.</summary>
        public int At { get; }

        public Texture2D Picture => _picture;

        public string ReadOut
        {
            get
            {
                string said = $"{HotbarModel.Cap(At)} | {(_place.Kind == PlaceKind.Empty ? "vazio" : _place.Name)}";
                if (_amount > 0)
                    said += $" | {_amount}";
                return HotbarModel.Sign(_state) is { Length: > 0 } sign ? $"{said} | {sign}" : said;
            }
        }

        /// <summary>Whether the pointer is on it.</summary>
        public void Light(bool lit)
        {
            _lit = lit;
            QueueRedraw();
        }

        /// <summary>Gives it a size, in art pixels.</summary>
        public void SetSide(int side)
        {
            CustomMinimumSize = Size = new Vector2(side, side);
            _filled = false; // as much of a name fits as there is room for
        }

        /// <summary>Shows a place. It costs nothing when that is what it showed. <paramref name="quiet"/>: with no tip, which would lie over the place's menu.</summary>
        public void Fill(Place place, PlaceState state, int amount, bool taken, bool quiet)
        {
            if (_filled && ReferenceEquals(place, _place) && state == _state && amount == _amount && taken == _taken && quiet == _quiet)
                return;
            if (place.Picture != _place.Picture || place.Hue != _place.Hue)
                _picture = null;
            (_place, _state, _amount, _taken, _quiet, _filled) = (place, state, amount, taken, quiet, true);
            _letters = place.Kind is PlaceKind.Skill or PlaceKind.Macro ? HotbarModel.Letters(place.Name) : "";
            _name = _letters.Length > 0 ? Short(place.Name) : "";
            Parts.Tip(this, quiet ? "" : HotbarModel.Tip(At, place, state, amount, taken));
            QueueRedraw();
        }

        /// <summary>As much of a name as fits under its letters.</summary>
        private string Short(string name)
        {
            Font font = UoTheme.Font;
            float room = CustomMinimumSize.X - 4;
            for (int end = name.Length; end > 0; end--)
                if (font.GetStringSize(name[..end], HorizontalAlignment.Left, -1, Small).X <= room)
                    return name[..end].TrimEnd();
            return "";
        }

        public override void _GuiInput(InputEvent e)
        {
            if (_drag.Begins(e) && _place.Kind != PlaceKind.Empty)
                Dragged?.Invoke(this);
            else if (_drag.Dragged && e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
                LetGo?.Invoke(this);
        }

        public override void _Process(double delta)
        {
            // The client reads a picture when it is first asked for, and has it a frame later.
            if (_picture == null && _place.Picture != 0 && (_picture = ItemArt.Of(_place.Picture, _place.Hue, _place.Partial)) != null)
                QueueRedraw();
        }

        public override void _Draw()
        {
            var whole = new Rect2(Vector2.Zero, Size);
            bool empty = _place.Kind == PlaceKind.Empty, idle = _state is not (PlaceState.Ready or PlaceState.Empty);
            DrawRect(whole, empty ? EmptyBed : Bed);
            if (_lit)
                DrawRect(whole, Lit);
            DrawRect(new Rect2(0.5f, 0.5f, Size.X - 1, Size.Y - 1), Edge, filled: false, width: 1);

            Font font = UoTheme.Font;
            float faint = idle ? 0.4f : 1f;
            if (_picture != null)
            {
                // Whole pixels: a picture larger than the place is halved until it goes in.
                Vector2 size = _picture.GetSize();
                float shrink = 1f;
                while (size.X * shrink > Size.X - 4 || size.Y * shrink > Size.Y - 4)
                    shrink /= 2f;
                size = (size * shrink).Round();
                DrawTextureRect(_picture, new Rect2(((Size - size) / 2f).Round(), size), false, new Color(1, 1, 1, faint));
            }
            else if (_letters.Length > 0)
            {
                Font title = PlayerFont.Classic ? font : GameFont.Title.Open();
                DrawString(title, new Vector2(0, Size.Y - 14), _letters, HorizontalAlignment.Center, Size.X, 18, new Color(UoTheme.Gold, faint));
                if (!idle)
                    DrawString(font, new Vector2(0, Size.Y - 4), _name, HorizontalAlignment.Center, Size.X, Small, UoTheme.Cream);
            }

            // The key, unless it does something else.
            string cap = _taken ? "–" : HotbarModel.Cap(At);
            var key = new Rect2(1, 1, 11, 13);
            DrawRect(key, _taken ? Band : Plate);
            DrawRect(new Rect2(key.Position + new Vector2(0.5f, 0.5f), key.Size - Vector2.One), PlateEdge, filled: false, width: 1);
            DrawString(font, new Vector2(key.Position.X, key.End.Y - 3), cap, HorizontalAlignment.Center, key.Size.X, Small, _taken ? UoTheme.Cream : UoTheme.Ink);

            string sign = HotbarModel.Sign(_state);
            if (sign.Length > 0)
            {
                DrawRect(new Rect2(1, Size.Y - 14, Size.X - 2, 13), Band);
                DrawString(font, new Vector2(1, Size.Y - 4), sign, HorizontalAlignment.Center, Size.X - 2, Small, UoTheme.Cream);
            }
            else if (_amount > 0)
            {
                string many = Words.Many(_amount);
                float wide = font.GetStringSize(many, HorizontalAlignment.Left, -1, Number).X;
                var at = new Vector2(Size.X - 3 - wide, Size.Y - 4);
                DrawRect(new Rect2(at.X - 2, at.Y - 10, wide + 4, 12), Band);
                DrawString(font, at, many, HorizontalAlignment.Left, -1, Number, UoTheme.Cream);
            }
        }
    }
}
