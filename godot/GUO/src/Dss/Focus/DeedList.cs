// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Focus
{
    /// <summary>
    /// The card with everything that can be done with a thing: its name, a line for each deed, and how to
    /// leave. <see cref="VerbMenu"/> puts it on the screen.
    /// </summary>
    internal sealed partial class DeedList : PanelContainer
    {
        private const int Narrowest = 210, Widest = 440;

        private readonly Action<DeedLine> _does;
        private readonly Label _name = TipCard.Head();
        private readonly Label _empty = Parts.Text("", UoTheme.Muted);
        private readonly VBoxContainer _column = Parts.Column(0);
        private readonly ScrollContainer _scroll;
        private readonly HBoxContainer _foot = Parts.Row(12);
        private readonly List<DeedRow> _rows = new();

        public DeedList(Action<DeedLine> does)
        {
            _does = does;
            Theme = Guise.Theme;
            MouseFilter = MouseFilterEnum.Ignore;
            AddThemeStyleboxOverride("panel", Guise.Slip(10));
            VBoxContainer body = Parts.Column(4);
            body.AddChild(_name);
            _scroll = Parts.Scroll(_column);
            VBoxContainer held = Parts.Column(0);
            // The lines keep off the edge of the sheet by themselves.
            var inside = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
            foreach (string side in new[] { "margin_left", "margin_right" })
                inside.AddThemeConstantOverride(side, 6);
            inside.AddChild(_empty);
            held.AddChild(inside);
            held.AddChild(_scroll);
            var room = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
            room.AddThemeConstantOverride("margin_top", 1);
            room.AddThemeConstantOverride("margin_bottom", 1);
            room.AddChild(held);
            body.AddChild(Parts.Sheet(room));
            body.AddChild(_foot);
            AddChild(body);
        }

        /// <summary>The lines on it, from the first.</summary>
        public IEnumerable<DeedRow> Rows => _rows.Where(row => row.Visible);

        /// <summary>What answers to the mouse and the keyboard.</summary>
        public IEnumerable<Control> Controls => _rows.Append<Control>(_scroll.GetVScrollBar());

        /// <summary>
        /// Says what can be done with <paramref name="name"/>, and gives the size of the card, never higher
        /// than <paramref name="most"/>. With no lines it says <paramref name="empty"/>.
        /// </summary>
        public Vector2I Fill(string name, IReadOnlyList<DeedLine> lines, string empty, IReadOnlyList<KeyHint> foot, Vector2 most)
        {
            Parts.Fill(_column, _rows, lines, () => new DeedRow(_does), (row, line) => row.Fill(line));
            Parts.Clear(_foot);
            _foot.Visible = foot.Count > 0;
            foreach (KeyHint hint in foot)
                _foot.AddChild(Parts.Hint(hint.Key, hint.Does));

            float high = lines.Count * DeedRow.High, around = GetThemeStylebox("panel").GetMinimumSize().X + 10 + 2;
            float widest = Math.Min(Widest, most.X - around), wide = Math.Max(Narrowest, _foot.GetCombinedMinimumSize().X);
            foreach (DeedRow row in Rows)
                wide = Math.Max(wide, row.Wants);
            float named = _name.GetThemeFont("font").GetStringSize(name, fontSize: _name.GetThemeFontSize("font_size")).X + 8;
            wide = MathF.Ceiling(Math.Min(widest, Math.Max(wide, named)));
            _empty.Visible = lines.Count == 0;
            _empty.Text = empty;
            _scroll.Visible = lines.Count > 0;
            _scroll.CustomMinimumSize = new Vector2(wide, 0);
            TipCard.Write(_name, name, wide);

            float besides = GetCombinedMinimumSize().Y;
            bool scrolls = besides + high > most.Y;
            // The bar takes its room beside the lines, and not from them.
            _scroll.CustomMinimumSize = new Vector2(Math.Min(widest, wide + (scrolls ? _scroll.GetVScrollBar().GetCombinedMinimumSize().X + 2 : 0)),
                scrolls ? Math.Max(3 * DeedRow.High, MathF.Floor((most.Y - besides) / DeedRow.High) * DeedRow.High) : high);
            var size = (Vector2I) GetCombinedMinimumSize().Ceil();
            Size = size;
            return size;
        }
    }

    /// <summary>
    /// A line of the list: the number that does it, its name in the shard's words, what there is to know of
    /// it, and the key that does it without the list.
    /// </summary>
    internal sealed partial class DeedRow : Button, IReadOut
    {
        public const int High = 24;

        private const int Pad = 5, Letters = UoTheme.FontSize, Small = 14, CapWide = 19, CapHigh = 18;

        private static readonly Color Over = new("e0b050", 0.40f), Rule = new("5c554a", 0.35f), Plate = new("e6dcc2"), PlateEdge = new("6d5a35");

        private DeedLine _line;
        private DeedLine? _down;

        public DeedRow(Action<DeedLine> does)
        {
            CustomMinimumSize = new Vector2(0, High);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            FocusMode = FocusModeEnum.None;
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            // The shard may change the list while the button is down: only what the player aimed at is done.
            ButtonDown += () => _down = _line;
            Pressed += () =>
            {
                if (_down is { } aimed && aimed.Deed == _line.Deed)
                    does(_line);
            };
        }

        public DeedLine Line => _line;

        public string ReadOut => string.Join(" | ", new[] { _line.Number, _line.Deed.Name, _line.Note, _line.Key }.Where(said => !string.IsNullOrEmpty(said)));

        /// <summary>The width at which nothing of it is cut.</summary>
        public float Wants => Left + Wide(_line.Deed.Name, Letters) + Pad + 1 + Ends;

        private static float Left => Pad + CapWide + Pad + 2;

        /// <summary>The room that what stands at its end takes.</summary>
        private float Ends => (_line.Note.Length > 0 ? 10 + Wide(_line.Note, Small) : 0) + (_line.Key.Length > 0 ? 8 + CapOf(_line.Key) : 0);

        public void Fill(DeedLine line)
        {
            if (line == _line)
                return;
            _line = line;
            Disabled = !line.Ready;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (!Disabled && GetDrawMode() != DrawMode.Normal)
                DrawRect(new Rect2(Vector2.Zero, Size), Over);
            DrawRect(new Rect2(Pad, Size.Y - 1, Size.X - 2 * Pad, 1), Rule);

            Color ink = !_line.Ready ? UoTheme.Muted : _line.Deed.IsHostile ? UoTheme.Danger : UoTheme.Ink;
            if (_line.Number.Length > 0)
                Cap(Pad, CapWide, _line.Number);
            float right = Size.X - Pad;
            if (_line.Key.Length > 0)
            {
                float wide = CapOf(_line.Key);
                Cap(right - wide, wide, _line.Key, hint: true);
                right -= wide + 8;
            }
            if (_line.Note.Length > 0)
            {
                float wide = Wide(_line.Note, Small);
                Say(right - wide, _line.Note, Small, _line.Ready ? ink : UoTheme.Muted);
                right -= wide + 10;
            }
            string name = ListRow.Cut(UoTheme.Font, _line.Deed.Name ?? "", right - Left, Letters);
            Say(Left, name, Letters, ink);
            // The whole of a name that is cut comes up beside the pointer.
            Parts.Tip(this, name == _line.Deed.Name ? "" : _line.Deed.Name);
        }

        /// <summary>A key as a small plate, faint when it does nothing now. A hint, of a key that works without the list, is smaller and fainter too.</summary>
        private void Cap(float x, float wide, string key, bool hint = false)
        {
            int letters = hint ? FocusView.HintSize : Letters;
            var plate = new Rect2(x, MathF.Round((High - CapHigh) / 2f) - 1, wide, CapHigh);
            float seen = !_line.Ready ? 0.45f : hint ? 0.5f : 1f;
            if (hint)
                DrawRect(new Rect2(plate.Position + new Vector2(0.5f, 0.5f), plate.Size - Vector2.One), new Color(UoTheme.Ink, seen * 0.6f), filled: false, width: 1);
            else
            {
                DrawRect(plate, new Color(PlateEdge, seen));
                DrawRect(new Rect2(plate.Position + Vector2.One, plate.Size - new Vector2(2, 3)), new Color(Plate, seen));
            }
            Say(x + MathF.Round((wide - Wide(key, letters)) / 2f), key, letters, !_line.Ready ? UoTheme.Muted : hint ? new Color(UoTheme.Ink, FocusView.HintSeen) : UoTheme.Ink);
        }

        private void Say(float x, string text, int letters, Color ink)
        {
            Font font = UoTheme.Font;
            float line = MathF.Round((High - 2) / 2f - font.GetHeight(letters) / 2f + font.GetAscent(letters));
            this.Write(font, new Vector2(x, line), text, HorizontalAlignment.Left, -1, letters, ink);
        }

        private static float CapOf(string key) => Math.Max(CapWide, MathF.Ceiling(Wide(key, FocusView.HintSize)) + 10);

        private static float Wide(string text, int letters) => UoTheme.Font.GetStringSize(text ?? "", HorizontalAlignment.Left, -1, letters).X;
    }
}
