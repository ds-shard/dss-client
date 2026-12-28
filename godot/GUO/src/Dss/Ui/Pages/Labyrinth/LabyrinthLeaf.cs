// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;
using ShardUiNode = GUO.Dss.ShardUi.UiNode;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// What the shard sent for a part of the Labyrinth page, written on the two pages of the book
    /// (<see cref="LabyrinthLeafModel"/>). Without a table there is nothing to pick, so the left page tells
    /// what the part is about and the right one what the shard says.
    /// </summary>
    internal sealed class LabyrinthLeaf
    {
        private const int NameWidth = 112, LongName = 34;

        private static readonly Color Fills = new("7a4e12");

        private readonly LabyrinthLeafModel _model = new();
        private readonly Action<ushort> _press;
        private readonly Label _title, _about, _at;
        private readonly VBoxContainer _leftNotes, _rightNotes, _list, _entry;
        private readonly HBoxContainer _turns;
        private readonly Button _back, _on;
        private readonly ScrollContainer _leftScroll, _rightScroll;
        private readonly List<ListRow> _rows = new();

        /// <summary>When each countdown ends on the engine's clock, in milliseconds. What the shard does not send again goes on.</summary>
        private Dictionary<ShardUiNode, ulong> _ends = new();

        private readonly List<(Label Label, ulong Ends)> _clocks = new();
        private readonly List<Button> _buttons = new();

        /// <summary>Every widget that is written among the notes: a change takes another in the place of one, deep inside or not.</summary>
        private List<ShardUiNode> _written;

        private bool _inTable;
        private string _entryKey;

        public LabyrinthLeaf(Action<ushort> press)
        {
            _press = press;
            Left = Parts.Column(6);
            VBoxContainer left = Parts.Column(6);
            left.AddChild(_title = GameFont.Heading(""));
            left.AddChild(_about = Parts.Prose("", UoTheme.Muted));
            left.AddChild(_leftNotes = Parts.Column(4));
            left.AddChild(_list = Parts.Column(0));
            Left.AddChild(_leftScroll = Parts.Scroll(left));

            _turns = Parts.Row(8);
            _turns.AddChild(_back = Parts.Press("", () => _press(_model.Pager.Held[0].Id), 90));
            _at = Parts.Text("", UoTheme.Muted);
            _at.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _at.HorizontalAlignment = HorizontalAlignment.Center;
            _turns.AddChild(_at);
            _turns.AddChild(_on = Parts.Press("", () => _press(_model.Pager.Held[2].Id), 90));
            Left.AddChild(_turns);

            Right = Parts.Column(6);
            VBoxContainer right = Parts.Column(6);
            right.AddChild(_rightNotes = Parts.Column(6));
            right.AddChild(_entry = Parts.Column(6));
            Right.AddChild(_rightScroll = Parts.Scroll(right));
        }

        public VBoxContainer Left { get; }

        public VBoxContainer Right { get; }

        /// <summary>Whether the shard sent anything. Until then the right page says why not (<see cref="LabyrinthPage"/>).</summary>
        public bool Written { set => _rightScroll.Visible = value; }

        /// <summary>All that answers on both pages.</summary>
        public IEnumerable<Control> Controls => _rows.Concat<Control>(new Control[] { _back, _on }).Concat(_buttons)
            .Append(_leftScroll.GetVScrollBar()).Append(_rightScroll.GetVScrollBar());

        /// <summary>The picked line, or null without a table.</summary>
        public Control Start => _rows.FirstOrDefault(row => row.Visible && At(row) == _model.Picked) ?? (Control) _buttons.FirstOrDefault();

        /// <summary>The keyboard stands on a line: its entry is on the right page.</summary>
        public void Stood(Control on)
        {
            if (on is ListRow row && At(row) is >= 0 and var at && at != _model.Picked)
                Pick(at);
        }

        /// <summary>Writes what a part of the Labyrinth holds now; <paramref name="tree"/> is null while there is nothing.</summary>
        public void Fill(LabyrinthTabInfo part, UiTree tree)
        {
            _model.Read(tree);
            Keep();
            bool table = _model.Entries.Count > 0;
            _title.Visible = _about.Visible = _rightNotes.Visible = !table;
            _leftNotes.Visible = table && _model.Notes.Count > 0;
            (_title.Text, _about.Text) = (part.Title, part.About);

            List<ShardUiNode> notes = _model.Notes.SelectMany(All).ToList();
            if (_written == null || !_written.SequenceEqual(notes) || _inTable != table)
            {
                (_written, _inTable) = (notes, table);
                Parts.Clear(_leftNotes);
                Parts.Clear(_rightNotes);
                _clocks.Clear();
                _buttons.Clear();
                foreach (ShardUiNode note in _model.Notes)
                    Note(table ? _leftNotes : _rightNotes, note);
                Tick();
            }

            _turns.Visible = _model.Pager != null;
            if (_model.Pager is { Held: var turns })
                (_back.Text, _at.Text, _on.Text) = (turns[0].Text, turns[1].Text, turns[2].Text);
            Lines();
        }

        public void ToTop() => _leftScroll.ScrollVertical = _rightScroll.ScrollVertical = 0;

        /// <summary>Counts down.</summary>
        public void Tick()
        {
            ulong now = Godot.Time.GetTicksMsec();
            foreach ((Label label, ulong ends) in _clocks)
                label.Text = UiClock.Read(ends > now ? (long) (ends - now) : 0);
        }

        private int At(ListRow row) => _rows.IndexOf(row);

        private void Pick(int at)
        {
            _model.Pick(at);
            _rightScroll.ScrollVertical = 0;
            Lines();
        }

        private void Lines()
        {
            int at = 0;
            Parts.Fill(_list, _rows, _model.Entries, () =>
            {
                ListRow row = null;
                return row = new ListRow(() => Pick(At(row)));
            }, (row, entry) => row.Fill(LabyrinthLeafModel.Line(entry), at++ == _model.Picked));
            Entry(_model.Entry);
        }

        /// <summary>The right page: the name of the picked line, and a line for each thing said of it.</summary>
        private void Entry(LeafEntry entry)
        {
            string key = entry == null ? "" : $"{entry.Name}|{string.Join('|', entry.Facts)}";
            if (key == _entryKey)
                return;
            _entryKey = key;
            Parts.Clear(_entry);
            if (entry == null)
                return;
            // A tale has no name but what it tells.
            Label name = entry.Name.Length > LongName ? GameFont.Heading(entry.Name) : GameFont.Name(entry.Name);
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.CustomMinimumSize = new Vector2(1, 0);
            _entry.AddChild(name);
            foreach ((string head, LeafCell cell) in entry.Facts)
            {
                _entry.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
                _entry.AddChild(Said(head, cell, UoTheme.Muted));
            }
        }

        /// <summary>What something is of, and beside it what it is.</summary>
        private static HBoxContainer Said(string head, LeafCell cell, Color ink)
        {
            HBoxContainer line = Parts.Row(8);
            Label of = Parts.Text(head, ink);
            of.CustomMinimumSize = new Vector2(NameWidth, 0);
            line.AddChild(of);
            if (cell.Far is float far)
            {
                var meter = new Meter(Fills);
                meter.Fill(far, cell.Says);
                line.AddChild(meter);
            }
            else
            {
                line.AddChild(Parts.Prose(cell.Says));
            }
            return line;
        }

        private void Note(Container holder, ShardUiNode node)
        {
            if (LabyrinthLeafModel.Gauge(node) is { } gauge)
            {
                holder.AddChild(Said(gauge.Name, gauge.Cell, UoTheme.Ink));
                return;
            }
            switch (node.Kind)
            {
                case UiKind.Text:
                    holder.AddChild(Parts.Prose(node.Text ?? ""));
                    break;
                case UiKind.Button:
                    Button button = Parts.Press(node.Text ?? "", () => _press(node.Id));
                    button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                    _buttons.Add(button);
                    holder.AddChild(button);
                    break;
                case UiKind.Countdown:
                    Label clock = GameFont.Heading("");
                    clock.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
                    clock.HorizontalAlignment = HorizontalAlignment.Right;
                    _clocks.Add((clock, _ends[node]));
                    holder.AddChild(clock);
                    break;
                case UiKind.Bar:
                    var meter = new Meter(Fills);
                    meter.Fill(node.Value, node.Max);
                    holder.AddChild(meter);
                    break;
                default:
                    BoxContainer box = node.Kind == UiKind.Row ? Parts.Row(8) : Parts.Column(4);
                    holder.AddChild(box);
                    foreach (ShardUiNode held in node.Held)
                        Note(box, held);
                    break;
            }
        }

        /// <summary>Notes when the countdowns end that were not there before, and forgets those that are gone.</summary>
        private void Keep()
        {
            var ends = new Dictionary<ShardUiNode, ulong>();
            foreach (ShardUiNode clock in _model.Notes.SelectMany(All).Where(node => node.Kind == UiKind.Countdown))
                ends[clock] = _ends.TryGetValue(clock, out ulong end) ? end : Godot.Time.GetTicksMsec() + clock.Value * 1000ul;
            _ends = ends;
        }

        /// <summary>A widget and all it holds.</summary>
        private static IEnumerable<ShardUiNode> All(ShardUiNode node) =>
            (node.Held ?? Enumerable.Empty<ShardUiNode>()).SelectMany(All).Prepend(node);
    }
}
