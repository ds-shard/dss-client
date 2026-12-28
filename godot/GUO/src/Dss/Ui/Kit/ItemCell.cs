// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// A square with an item in it, or an empty place for one. One click picks it, two use it, a drag takes
    /// the item in the hand. The page is told of a right-click and of what is let go over it
    /// (<see cref="PanelPage"/>). With the keyboard Enter uses it and the key of the actions lists them.
    /// </summary>
    internal partial class ItemCell : Button, IReadOut
    {
        public const int Side = 46;

        /// <summary>How far the pointer goes with the button down before it is a drag, in device pixels.</summary>
        private const float DragFrom = 5f;

        /// <summary>How soon a second click makes it two, in milliseconds.</summary>
        private const ulong Twice = 400;

        private static readonly Color Bed = new("1c1812", 0.16f), Edge = new("5a3a0c", 0.45f), Lit = new("e0b050", 0.30f),
            Chosen = new("e0b050", 0.55f), ChosenEdge = new("8a5a14");

        private ItemLook _look;
        private Texture2D _picture;
        private bool _picked, _faint, _dragged;
        private Vector2? _from;
        private ulong _clicked;

        /// <summary>The player clicked it once.</summary>
        public Action<ItemCell> Clicked;

        /// <summary>The player asks to use what is in it, with two clicks or Enter.</summary>
        public Action<ItemCell> Used;

        /// <summary>
        /// The player drags what is in it. Null picks the item up; a page that wants something else, such as
        /// to ask how many of a pile, says so here.
        /// </summary>
        public Action<ItemCell> Dragged;

        /// <summary>What is written in an empty cell, as the place on the body it stands for.</summary>
        public string EmptyName = "";

        public ItemCell(int side = Side)
        {
            CustomMinimumSize = new Vector2(side, side);
            SizeFlagsVertical = SizeFlags.ShrinkBegin;
            FocusMode = FocusModeEnum.None;
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            Pressed += Click;
        }

        /// <summary>Its ground, where it lies on something else than paper.</summary>
        public Color Ground { get; init; } = Bed;

        /// <summary>Whether a small picture is drawn twice as large where it goes in, for a cell with little beside it.</summary>
        public bool Large { get; init; }

        public ItemLook Look => _look;

        /// <summary>Whether it is the one that was picked.</summary>
        protected bool Picked => _picked;

        public string ReadOut => _look.Graphic == 0 ? EmptyName : _look.Amount > 1 ? $"{_look.Name} | {_look.Amount}" : _look.Name;

        /// <summary>The item in it, or 0.</summary>
        public uint Serial => _look.Serial;

        /// <summary>Shows an item, or none for <c>default</c>. <paramref name="faint"/> is for what a search leaves out.</summary>
        public void Fill(ItemLook look, bool picked = false, bool faint = false)
        {
            if (look == _look && picked == _picked && faint == _faint)
                return;
            if (look.Graphic != _look.Graphic || look.Hue != _look.Hue)
                _picture = null;
            (_look, _picked, _faint) = (look, picked, faint);
            QueueRedraw();
        }

        private void Click()
        {
            if (_dragged)
                return;
            ulong now = Godot.Time.GetTicksMsec();
            bool twice = now - _clicked < Twice;
            _clicked = twice ? 0 : now;
            (twice ? Used : Clicked)?.Invoke(this);
        }

        public override void _GuiInput(InputEvent e)
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                    (_from, _dragged) = (press.Position, false);
                    break;
                case InputEventMouseButton { ButtonIndex: MouseButton.Left }:
                    _from = null;
                    break;
                case InputEventMouseMotion motion when _from is Vector2 from && _look.Serial != 0 && motion.Position.DistanceTo(from) >= DragFrom:
                    (_from, _dragged, _clicked) = (null, true, 0);
                    if (Dragged != null)
                        Dragged(this);
                    else
                        Hand.Take(_look.Serial);
                    break;
            }
        }

        public override void _Process(double delta)
        {
            // The client reads a picture when it is first asked for, and has it a frame later.
            if (_picture == null && _look.Graphic != 0 && IsVisibleInTree() && (_picture = ItemArt.Of(_look)) != null)
                QueueRedraw();
        }

        public override void _Draw()
        {
            var whole = new Rect2(Vector2.Zero, Size);
            DrawRect(whole, Ground);
            if (_picked || GetDrawMode() != DrawMode.Normal)
                DrawRect(whole, _picked ? Chosen : Lit);
            DrawRect(new Rect2(0.5f, 0.5f, Size.X - 1, Size.Y - 1), _picked ? ChosenEdge : Edge, filled: false, width: 1);

            Font font = UoTheme.Font;
            if (_look.Graphic == 0)
            {
                if (EmptyName.Length > 0)
                    this.Write(font, new Vector2(2, MathF.Round(Size.Y / 2f) + 4), EmptyName, HorizontalAlignment.Center, Size.X - 4, 11, UoTheme.Muted);
                return;
            }
            if (_picture != null)
            {
                // Whole pixels: a picture larger than the cell is halved until it goes in.
                Vector2 size = _picture.GetSize();
                float times = Large ? 2f : 1f;
                while (size.X * times > Size.X - 4 || size.Y * times > Size.Y - 4)
                    times /= 2f;
                size = (size * times).Round();
                DrawTextureRect(_picture, new Rect2(((Size - size) / 2f).Round(), size), false, new Color(1, 1, 1, _faint ? 0.3f : 1f));
            }
            if (_look.Amount > 1)
            {
                string many = Words.Many(_look.Amount);
                float wide = font.GetStringSize(many, HorizontalAlignment.Left, -1, 13).X;
                var at = new Vector2(Size.X - 3 - wide, Size.Y - 4);
                DrawRect(new Rect2(at.X - 2, at.Y - 10, wide + 4, 12), new Color("14100b", 0.8f));
                this.Write(font, at, many, HorizontalAlignment.Left, -1, 13, UoTheme.Cream);
            }
        }
    }
}
