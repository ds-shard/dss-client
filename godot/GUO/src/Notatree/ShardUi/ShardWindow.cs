// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Input.Touch;
using GUO.Notatree.Text;

namespace GUO.Notatree.ShardUi
{
    /// <summary>
    /// A window the shard draws (#40, notatree-uo RFC-0010 §2), as a card of GUO's own UI
    /// (docs/ui/uo_godot_style.md): the client's stone frame, buttons and font. A change touches the
    /// controls of the widgets it names and no other.
    /// </summary>
    internal sealed partial class ShardWindow : ShardPane
    {
        /// <summary>The width a long text is broken at, in art pixels, and a long caption is cut at.</summary>
        private const int TextWidth = 320;

        private const int BarWidth = 120, BarHeight = 12;

        /// <summary>What a card keeps free of the client's window, across and down, in client pixels.</summary>
        private const int Margin = 40;

        /// <summary>How far from the last window the next one opens, in client pixels.</summary>
        private const int Step = 24;

        /// <summary>Where the player left the last window of each number.</summary>
        private static readonly Dictionary<uint, Compat.Point> Places = new();

        private readonly Dictionary<ushort, Control> _controls = new();

        /// <summary>The countdowns, and when each ends on the engine's clock, in milliseconds.</summary>
        private readonly Dictionary<ushort, ulong> _ends = new();

        private readonly PanelContainer _card = new();
        private readonly ScrollContainer _scroll = new() { MouseFilter = Control.MouseFilterEnum.Pass };
        private readonly VBoxContainer _body = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        private readonly UiTree _tree;
        private readonly Action<byte[]> _send;
        private bool _drawnInArt;
        private int _step;

        /// <summary>Its number on the wire.</summary>
        public uint Number { get; }

        private ShardWindow(uint number, UiTree tree, Action<byte[]> send)
        {
            (Number, _tree, _send) = (number, tree, send);
        }

        /// <summary>Opens a window, in the place of the open one with its number.</summary>
        public static void Open(uint number, string title, UiTree tree, Action<byte[]> send)
        {
            Find(number)?.Remove();
            var window = new ShardWindow(number, tree, send) { Name = "NotatreeShardWindow" };
            window.Build(title);
        }

        /// <summary>The open window with a number, or null.</summary>
        public static ShardWindow Find(uint number) => Front<ShardWindow>(w => w.Number == number);

        /// <summary>Applies changes in order. False once one does not fit the window.</summary>
        public bool Apply(List<UiChange> changes)
        {
            foreach (UiChange change in changes)
            {
                if (!_tree.Apply(change))
                    return false;

                switch (change.Kind)
                {
                    case UiChangeKind.Replace:
                        Control old = _controls[change.Id];
                        Node holder = old.GetParent();
                        int at = old.GetIndex();
                        Drop(old);
                        Put(holder, change.Node, at);
                        break;
                    case UiChangeKind.Insert:
                        Put(_controls[change.Id], change.Node, change.At);
                        break;
                    case UiChangeKind.Remove:
                        Drop(_controls[change.Id]);
                        break;
                }
            }
            return true;
        }

        /// <summary>Closes it and tells the shard, which then forgets it.</summary>
        public void Close()
        {
            if (Gone)
                return;
            Remove();
            _send(UiWire.CloseEvent(Number));
        }

        protected override IEnumerable<Control> Controls
        {
            get
            {
                foreach (Control control in _controls.Values)
                    if (control is BaseButton)
                        yield return control;
                yield return _scroll.GetVScrollBar();
                yield return _scroll.GetHScrollBar();
            }
        }

        protected override void CloseByPlayer() => Close();

        protected override void Moved(Compat.Point at) => Places[Number] = at;

        public override void _Process(double delta)
        {
            base._Process(delta);
            if (Gone)
                return;

            // The client's art can come a moment after the first window; until then the theme is flat.
            if (!_drawnInArt && UoTheme.Ready)
            {
                _drawnInArt = true;
                _card.Theme = UoTheme.Theme;
            }

            foreach (ushort id in _ends.Keys)
                ((Label) _controls[id]).Text = Clock(id);
            Fit();
        }

        private void Build(string title)
        {
            _card.Theme = UoTheme.Theme;
            _card.MouseFilter = Control.MouseFilterEnum.Ignore;
            var card = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            card.AddThemeConstantOverride("separation", 6);
            card.AddChild(Wrapped(GameFont.Name(title)));
            card.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
            card.AddChild(_scroll);
            _scroll.AddChild(_body);
            _card.AddChild(card);
            Put(_body, _tree.Root, -1);

            // Its size is known only once it is on the screen, under its theme.
            _step = Count<ShardWindow>() * Step;
            Show(_card, Vector2I.One, Places.GetValueOrDefault(Number));
            Fit();
        }

        /// <summary>The middle of the client's window, a little off for each window already open.</summary>
        private Compat.Point Middle()
        {
            Compat.Rectangle screen = Client.Game.ClientBounds;
            Vector2 free = new Vector2(screen.Width, screen.Height) - (Vector2) Size / ClientToArt;
            return new Compat.Point((int) free.X / 2 + _step, (int) Math.Min(free.Y / 2, screen.Height / 6) + _step);
        }

        /// <summary>The size of the card around what it holds; what does not fit the client's window scrolls.</summary>
        private Vector2I Needed()
        {
            Compat.Rectangle screen = Client.Game.ClientBounds;
            Vector2 most = new Vector2(screen.Width - Margin, screen.Height - Margin) * ClientToArt;
            Vector2 frame = _card.GetCombinedMinimumSize() - _scroll.CustomMinimumSize;
            Vector2 body = _body.GetCombinedMinimumSize();
            Vector2 room = (most - new Vector2(0, frame.Y)).Max(new Vector2(TextWidth / 2, TextWidth / 4));
            // Each bar takes its room from the other side.
            if (body.Y > room.Y)
                body.X += _scroll.GetVScrollBar().GetCombinedMinimumSize().X;
            if (body.X > room.X)
                body.Y += _scroll.GetHScrollBar().GetCombinedMinimumSize().Y;
            _scroll.CustomMinimumSize = body.Min(room).Ceil();
            return (Vector2I) _card.GetCombinedMinimumSize().Ceil();
        }

        /// <summary>
        /// Makes the card as big as what it holds. It grows no narrower while it is open, or a
        /// countdown would make it twitch.
        /// </summary>
        private void Fit()
        {
            Vector2I size = Needed();
            size.X = Math.Max(size.X, Size.X);
            if (size == Size)
                return;
            _card.Size = size;
            Resize(size);
            if (!Places.ContainsKey(Number))
                MoveTo(Middle());
        }

        // --- widgets -------------------------------------------------------------------------

        /// <summary>Puts a widget and all it holds into a container; at the end when <paramref name="at"/> is -1.</summary>
        private void Put(Node holder, UiNode node, int at)
        {
            Control control = Make(node);
            _controls[node.Id] = control;
            holder.AddChild(control);
            if (at >= 0)
                holder.MoveChild(control, at);
            if (node.Held != null)
                foreach (UiNode held in node.Held)
                    Put(control, held, -1);
        }

        private Control Make(UiNode node)
        {
            switch (node.Kind)
            {
                case UiKind.Column:
                case UiKind.Row:
                    BoxContainer box = node.Kind == UiKind.Row ? new HBoxContainer() : new VBoxContainer();
                    box.MouseFilter = Control.MouseFilterEnum.Ignore;
                    box.AddThemeConstantOverride("separation", node.Kind == UiKind.Row ? 12 : 4);
                    return box;
                case UiKind.Text:
                    return Wrapped(UoTheme.Label(node.Text, UoTheme.Ink));
                case UiKind.Countdown:
                    _ends[node.Id] = Godot.Time.GetTicksMsec() + node.Value * 1000ul;
                    Label clock = UoTheme.Label(Clock(node.Id), UoTheme.Heading);
                    // At the end of its row, so the clocks of a column stand under one another.
                    clock.HorizontalAlignment = HorizontalAlignment.Right;
                    clock.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    clock.CustomMinimumSize = new Vector2(0, LineHeight);
                    return clock;
                case UiKind.Bar:
                    var bar = new ProgressBar
                    {
                        MaxValue = node.Max,
                        Value = node.Value,
                        ShowPercentage = false,
                        CustomMinimumSize = new Vector2(BarWidth, LineHeight),
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                    };
                    bar.AddThemeStyleboxOverride("background", Stripe(UoTheme.Ink));
                    bar.AddThemeStyleboxOverride("fill", Stripe(UoTheme.Gold));
                    return bar;
                case UiKind.Button:
                    Button button = UoTheme.Button(node.Text);
                    button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                    if (Width(node.Text) > TextWidth)
                    {
                        button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                        button.CustomMinimumSize = new Vector2(TextWidth, UoTheme.ButtonHeight);
                    }
                    // Keys belong to the game, not to a button that was once clicked.
                    button.FocusMode = Control.FocusModeEnum.None;
                    ushort id = node.Id;
                    button.Pressed += () => _send(UiWire.PressEvent(Number, id));
                    return button;
                default:
                    throw new ArgumentOutOfRangeException(nameof(node), node.Kind, "no such widget");
            }
        }

        private static float Width(string text) => UoTheme.Font.GetStringSize(text, fontSize: UoTheme.FontSize).X;

        /// <summary>
        /// The height of a line, whatever it holds: the columns of a table then stand in line, with a
        /// bar in one and words in the other.
        /// </summary>
        private static int LineHeight => Math.Max(UoTheme.ButtonHeight, Mathf.CeilToInt(UoTheme.Font.GetHeight(UoTheme.FontSize)));

        /// <summary>A label at least a line tall, broken into more when it is too long for one.</summary>
        private static Label Wrapped(Label label)
        {
            bool longer = Width(label.Text) > TextWidth || label.Text.Contains('\n');
            label.CustomMinimumSize = new Vector2(longer ? TextWidth : 0, LineHeight);
            if (longer)
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            return label;
        }

        /// <summary>A bar's colour, in the middle of its line.</summary>
        private static StyleBoxFlat Stripe(Color color)
        {
            int above = (LineHeight - BarHeight) / 2;
            return new StyleBoxFlat
            {
                BgColor = color,
                BorderColor = Colors.Transparent,
                BorderWidthTop = above,
                BorderWidthBottom = LineHeight - BarHeight - above,
            };
        }

        private string Clock(ushort id)
        {
            ulong now = Godot.Time.GetTicksMsec(), end = _ends[id];
            return UiClock.Read(end > now ? (long) (end - now) : 0);
        }

        /// <summary>Takes a control and all it holds off the card. Its number may be taken at once.</summary>
        private void Drop(Control control)
        {
            var gone = new List<ushort>();
            foreach ((ushort id, Control it) in _controls)
                if (it == control || control.IsAncestorOf(it))
                    gone.Add(id);
            foreach (ushort id in gone)
            {
                _controls.Remove(id);
                _ends.Remove(id);
            }
            control.GetParent().RemoveChild(control);
            control.QueueFree();
        }
    }
}
