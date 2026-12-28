// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// The stone arch of the classic paperdoll with the person in it. What is seen on the body is picked on
    /// the body; what is worn but covered lies on the stone beside it, and the backpack under that. The
    /// person's name is on the slab.
    /// </summary>
    internal sealed partial class Arch : Control
    {
        private const ushort Stone = 0x07D0, Pack = 0x0050;

        // Where things are in that picture, in its own pixels.
        private static readonly Vector2I Whole = new(262, 324), Feet = new(8, 19);
        private static readonly Rect2 Void = new(23, 38, 148, 209), Strip = new(181, 44, 70, 196), Slab = new(18, 262, 206, 44);

        private const int Between = 4;

        private static readonly Color Dark = new("08060a"), Hole = new("14100c", 0.80f), Shade = new("1a100e");

        private readonly float _scale;
        private readonly Action<EquipLayer> _picks, _uses, _drags;
        private readonly List<ItemCell> _cells = new();
        private readonly Dictionary<EquipLayer, BodySpot> _spots = new();
        private readonly Dictionary<uint, EquipLayer> _layers = new();
        private readonly Texture2D _stone = Opened(), _glow = Glow();
        private readonly PackSpot _pack;
        private Doll _doll;
        private IReadOnlyList<DollPiece> _pieces = Array.Empty<DollPiece>();
        private string _name = "", _title = "";

        /// <summary>
        /// It is drawn as large as goes into <paramref name="room"/>, in art pixels, with every pixel of the stone a
        /// whole number of pixels of the screen: <paramref name="art"/> of those are one of the pane's.
        /// </summary>
        public Arch(Vector2 room, int art, Action<EquipLayer> picks, Action<EquipLayer> uses, Action<EquipLayer> drags, Action opensPack)
        {
            (_picks, _uses, _drags) = (picks, uses, drags);
            _scale = Math.Max(1, (int) Math.Min(room.X * art / Whole.X, room.Y * art / Whole.Y)) / (float) art;
            CustomMinimumSize = (Vector2) Whole * _scale;
            SizeFlagsVertical = SizeFlags.ShrinkBegin;
            MouseFilter = MouseFilterEnum.Ignore;
            AddChild(_pack = new PackSpot(opensPack));
        }

        /// <summary>The closed backpack on the stone.</summary>
        public Button Backpack => _pack;

        /// <summary>What can be picked on it: on the body, and on the stone.</summary>
        public IEnumerable<Control> Spots => _spots.Values.Concat(_cells).Concat<Control>(new[] { _pack }).Where(spot => spot.Visible);

        /// <summary>The control that stands for a layer, or null when nothing is worn there.</summary>
        public Control Of(EquipLayer layer) => _spots.Values.Concat(_cells).FirstOrDefault(cell => cell.Visible && LayerOf(cell) == layer);

        /// <summary>The layer a control of it stands for, or <see cref="EquipLayer.Invalid"/>.</summary>
        public EquipLayer LayerOf(Control spot) => spot is ItemCell cell && _layers.TryGetValue(cell.Serial, out EquipLayer layer) ? layer : EquipLayer.Invalid;

        public void Fill(IReadOnlyList<DollPiece> pieces, IReadOnlyCollection<EquipItem> worn, EquipLayer picked, uint held, string name, string title)
        {
            bool changed = (name, title) != (_name, _title);
            (_name, _title) = (name, title);
            if ((_doll == null || !_pieces.SequenceEqual(pieces)) && Doll.Dress(pieces) is { } doll)
            {
                (_doll, _pieces) = (doll, pieces.ToArray());
                changed = true;
            }
            _layers.Clear();
            foreach (EquipItem item in worn)
                _layers[item.Look.Serial] = item.Layer;
            FillBody(worn, picked, changed);
            FillStone(worn.Where(item => _doll?.Pieces.ContainsKey((byte) item.Layer) != true).ToList(), picked, held);
            if (changed)
                QueueRedraw();
        }

        private void FillBody(IReadOnlyCollection<EquipItem> worn, EquipLayer picked, bool changed)
        {
            foreach (BodySpot spot in _spots.Values)
                spot.Visible = false;
            foreach (EquipItem item in worn)
            {
                if (_doll?.Pieces.ContainsKey((byte) item.Layer) != true)
                    continue;
                if (!_spots.TryGetValue(item.Layer, out BodySpot spot))
                    AddChild(_spots[item.Layer] = spot = Tells(new BodySpot((byte) item.Layer, _scale)));
                spot.Visible = true;
                spot.Fill(item.Look, picked == item.Layer);
                if (changed)
                    spot.Stand(_doll, Feet);
            }
        }

        /// <summary>The covered things in as few columns as go on the stone, so that each is as large as can be.</summary>
        private void FillStone(IReadOnlyList<EquipItem> covered, EquipLayer picked, uint held)
        {
            Rect2 strip = Part(Strip);
            _pack.Position = new Vector2(strip.GetCenter().X - _pack.Size.X / 2f, strip.End.Y - _pack.Size.Y).Round();
            float high = _pack.Position.Y - strip.Position.Y;
            int columns = 1, side;
            do
                side = Math.Min(ItemCell.Side, (int) ((strip.Size.X + Between) / ++columns) - Between);
            while (columns * (int) (high / (side + Between)) < covered.Count && side > 12);

            int step = side + Between;
            float left = strip.GetCenter().X - (columns * step - Between) / 2f;
            Parts.Fill(this, _cells, covered, () => Tells(new ItemCell { Ground = Hole, Large = true }), (cell, item) =>
            {
                int at = _cells.IndexOf(cell);
                cell.CustomMinimumSize = cell.Size = new Vector2(side, side);
                cell.Position = new Vector2(left + at % columns * step, strip.Position.Y + at / columns * step).Round();
                cell.Fill(item.Look, item.Layer == picked, item.Look.Serial == held && held != 0);
            });
        }

        private T Tells<T>(T cell) where T : ItemCell
        {
            cell.Clicked = it => _picks(LayerOf(it));
            cell.Used = it => _uses(LayerOf(it));
            cell.Dragged = it => _drags(LayerOf(it));
            return cell;
        }

        private Rect2 Part(Rect2 of) => new(of.Position * _scale, of.Size * _scale);

        public override void _Draw()
        {
            DrawRect(Part(Void), Dark);
            DrawTextureRect(_glow, Part(Void), false);
            if (_doll != null)
                DrawTextureRect(_doll.Picture, new Rect2((Vector2) Feet * _scale, _doll.Picture.GetSize() * _scale), false);
            if (_stone != null)
                DrawTextureRect(_stone, new Rect2(Vector2.Zero, (Vector2) Whole * _scale), false);
            Engrave(_name, GameFont.Display, _title.Length > 0 ? 0.52f : 0.66f, 30);
            Engrave(_title, GameFont.Text, 0.88f, 16);
        }

        /// <summary>Writes a line on the slab, smaller until it goes in.</summary>
        private void Engrave(string text, GameFont letters, float line, int size)
        {
            Rect2 slab = Part(Slab);
            Font font = PlayerFont.Classic ? UoTheme.Font : letters.Open();
            while (size > 12 && font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X > slab.Size.X)
                size--;
            var at = new Vector2(slab.Position.X, MathF.Round(slab.Position.Y + slab.Size.Y * line));
            foreach (Vector2 way in new[] { Vector2.Right, Vector2.Left, Vector2.Down, Vector2.Up, Vector2.One })
                this.Write(font, at + way, text, HorizontalAlignment.Center, slab.Size.X, size, Shade);
            this.Write(font, at, text, HorizontalAlignment.Center, slab.Size.X, size, UoTheme.Cream);
        }

        /// <summary>The arch with nothing in it: its black is a part of the picture, and the person stands behind the stone.</summary>
        private static Texture2D Opened()
        {
            if (UoTheme.GumpImage(Stone) is not { } whole || whole.GetSize() != Whole)
                return UoTheme.GumpTexture(Stone);
            var open = (Image) whole.Duplicate();
            for (int y = (int) Void.Position.Y; y < Void.End.Y; y++)
                for (int x = (int) Void.Position.X; x < Void.End.X; x++)
                    if (open.GetPixel(x, y) is { R: < 0.06f, G: < 0.06f, B: < 0.06f })
                        open.SetPixel(x, y, Colors.Transparent);
            return ImageTexture.CreateFromImage(open);
        }

        /// <summary>The light of a torch behind the person.</summary>
        private static Texture2D Glow() => new GradientTexture2D
        {
            Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color("6a3f1c", 0.62f), new Color("6a3f1c", 0f) } },
            Width = 74, Height = 104, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.55f), FillTo = new Vector2(0.5f, 1.05f),
        };

        /// <summary>What is seen of a worn thing on the body. It answers to a click as its cell would, and is lit when it is picked.</summary>
        private sealed partial class BodySpot : ItemCell, IShaped
        {
            private readonly byte _layer;
            private readonly float _scale;
            private Doll _doll;
            private Rect2I _where;

            public BodySpot(byte layer, float scale) : base(1) => (_layer, _scale) = (layer, scale);

            /// <summary>Goes to where the piece is seen on a figure that stands at <paramref name="feet"/>.</summary>
            public void Stand(Doll doll, Vector2I feet)
            {
                (_doll, _where) = (doll, doll.Pieces[_layer]);
                Position = (Vector2) (feet + _where.Position) * _scale;
                Size = (Vector2) _where.Size * _scale;
                QueueRedraw();
            }

            public Vector2 Inside => ((Vector2) (_doll.Middle(_layer) - _where.Position) + new Vector2(0.5f, 0.5f)) * _scale;

            public bool Covers(Vector2 at) => _doll != null && _doll.At(_where.Position + (Vector2I) (at / _scale).Floor()) == _layer;

            public override bool _HasPoint(Vector2 point) => Covers(point);

            public override void _Draw()
            {
                if (_doll?.Lit(_layer) is { } lit && (Picked || GetDrawMode() != DrawMode.Normal))
                    DrawTextureRect(lit, new Rect2((Vector2) (-_where.Position) * _scale, lit.GetSize() * _scale), false);
            }
        }

        /// <summary>The closed backpack: it opens the bag, and takes what is let go over it.</summary>
        private sealed partial class PackSpot : Button, IReadOut
        {
            private static readonly Color Lit = new(1.35f, 1.3f, 1.2f), Out = new(0.5f, 0.5f, 0.5f);

            private readonly Texture2D _picture = UoTheme.GumpTexture(Pack);

            public PackSpot(Action opens)
            {
                CustomMinimumSize = Size = _picture?.GetSize() ?? new Vector2(56, 50);
                FocusMode = FocusModeEnum.None;
                foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                    AddThemeStyleboxOverride(state, new StyleBoxEmpty());
                Pressed += opens;
                Parts.Tip(this, "Abrir a mochila. O que for solto aqui vai para dentro dela.");
            }

            public string ReadOut => "Mochila";

            public override void _Draw()
            {
                if (_picture != null)
                    DrawTexture(_picture, Vector2.Zero, Disabled ? Out : GetDrawMode() == DrawMode.Normal ? Colors.White : Lit);
            }
        }
    }
}
