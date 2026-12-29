// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Dss.Focus;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// The words that come up beside what the pointer rests on in a pane: what the shard says of an item
    /// (<see cref="ItemCell"/>, <see cref="ListRow"/>), or what a page gave the control
    /// (<see cref="Parts.Tip{T}"/>). The keyboard takes the pointer along, so it works from there too.
    /// </summary>
    internal sealed partial class TipView : Control
    {
        private const ulong After = 250;

        private TipCard _card, _wornCard;
        private Control _on;
        private ulong _since;
        private bool _inArt;

        public TipView() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Process(double delta)
        {
            Control on = Hand.Full || VerbMenu.IsBesidePointer ? null : Told(ShardPane.Hovered);
            if (on != _on)
                (_on, _since) = (on, Godot.Time.GetTicksMsec());
            if (on == null || Godot.Time.GetTicksMsec() - _since < After || !Say(on))
            {
                if (_card != null)
                    _card.Visible = false;
                if (_wornCard != null)
                    _wornCard.Visible = false;
                return;
            }
            Place();
        }

        /// <summary>The control with something to say: the one under the pointer, or what it is a part of.</summary>
        private static Control Told(Control control)
        {
            for (Node at = control; at is Control c; at = at.GetParent())
                if (c is ItemCell { Serial: not 0 } or ListRow { Serial: not 0 } || Parts.TipOf(c).Length > 0)
                    return c;
            return null;
        }

        private bool Say(Control on)
        {
            string name = "", lines = Parts.TipOf(on);
            Item hovered = null;
            World world = Client.Game?.UO?.World;
            if (lines.Length == 0)
            {
                uint serial = on is ItemCell cell ? cell.Serial : ((ListRow) on).Serial;
                if (world?.Items.Get(serial) is not { } item)
                    return false;
                hovered = item;
                // Asks the shard for its words when they are not here yet.
                world.OPL.Contains(serial);
                world.OPL.TryGetNameAndData(serial, out _, out lines);
                name = ItemArt.NameOf(item);
                if (name.Length == 0)
                    return false;
            }
            if (_card == null || !_inArt && UoTheme.Ready)
            {
                _card?.QueueFree();
                _wornCard?.QueueFree();
                _inArt = UoTheme.Ready;
                AddChild(_card = new TipCard());
                AddChild(_wornCard = new TipCard());
            }
            float room = GetViewportRect().Size.Y / UiScale;
            _card.Fill(name, lines, room);

            Item worn = FindWornToCompare(world, hovered);
            if (worn != null)
            {
                world.OPL.Contains(worn.Serial);
                world.OPL.TryGetNameAndData(worn.Serial, out _, out string wornLines);
                string wornName = ItemArt.NameOf(worn);
                if (wornName.Length > 0)
                {
                    _wornCard.Fill(wornName, wornLines ?? "", room, TipModel.WornTag);
                    _wornCard.Visible = true;
                }
                else
                {
                    _wornCard.Visible = false;
                }
            }
            else if (_wornCard != null)
            {
                _wornCard.Visible = false;
            }

            return _card.Visible = true;
        }

        private static Item FindWornToCompare(World world, Item item)
        {
            if (world?.Player is not { } player || item == null)
                return null;
            bool isEquipped = item.Container == player.Serial;
            foreach (byte layer in TipModel.CompareLayers((byte) item.ItemData.Layer, isEquipped))
            {
                if (player.FindItemByLayer((Layer) layer) is { IsDestroyed: false } worn && worn.Serial != item.Serial)
                    return worn;
            }
            return null;
        }

        /// <summary>Art pixels to device pixels.</summary>
        private static float UiScale => Math.Max(0.5f, Client.Game.DpiScale);

        /// <summary>Beside the pointer, always whole on the screen and never under the pointer.</summary>
        private void Place()
        {
            float scale = UiScale;
            _card.Scale = new Vector2(scale, scale);
            _card.Size = Vector2.Zero;
            Vector2 size = _card.GetCombinedMinimumSize() * scale, screen = GetViewportRect().Size, at = ShardPane.Pointer;
            var it = (at.X - 8 * scale, at.Y - 8 * scale, at.X + 18 * scale, at.Y + 14 * scale);
            if (_wornCard is { Visible: true })
            {
                _wornCard.Scale = new Vector2(scale, scale);
                _wornCard.Size = Vector2.Zero;
                Vector2 wornSize = _wornCard.GetCombinedMinimumSize() * scale;
                ((float fx, float fy), (float sx, float sy)) = TipModel.BesidePair(it, (size.X, size.Y), (wornSize.X, wornSize.Y), (screen.X, screen.Y), 4f * scale);
                _card.Position = new Vector2(fx, fy).Round();
                _wornCard.Position = new Vector2(sx, sy).Round();
                return;
            }
            (float x, float y) = TipModel.Beside(it, (size.X, size.Y), (screen.X, screen.Y));
            _card.Position = new Vector2(x, y).Round();
        }
    }

    /// <summary>
    /// A small sheet of parchment with the name of a thing and what the shard says of it, line by line. It is
    /// what the tips in the windows and the card of the thing in focus (<c>FocusCard</c>) are written on.
    /// </summary>
    internal sealed partial class TipCard : PanelContainer
    {
        private const int Widest = 260;

        private readonly Label _badge, _name, _lines;
        private (string, string, string, float) _filled;

        public TipCard()
        {
            Theme = Guise.Theme;
            MouseFilter = MouseFilterEnum.Ignore;
            AddThemeStyleboxOverride("panel", Paper());
            VBoxContainer body = Parts.Column(1);
            body.AddChild(_badge = Parts.Text("", UoTheme.Muted));
            _badge.Visible = false;
            body.AddChild(_name = Head());
            body.AddChild(_lines = Parts.Text(""));
            AddChild(body);
        }

        /// <summary>The parchment of such a card, with room around what is written.</summary>
        public static StyleBox Paper()
        {
            var paper = (StyleBox) Guise.Theme.GetStylebox("normal", "LineEdit").Duplicate();
            paper.ContentMarginLeft = paper.ContentMarginRight = 11;
            paper.ContentMarginTop = 6;
            paper.ContentMarginBottom = 8;
            return paper;
        }

        /// <summary>A line of ink around a card, which else is lost on another sheet or on sand.</summary>
        public static void Edge(Control card) =>
            card.DrawRect(new Rect2(0.5f, 0.5f, card.Size.X - 1, card.Size.Y - 1), UoTheme.Ink, filled: false, width: 1);

        /// <summary>
        /// The name at the top of such a card. In bold, and not in the letters of a heading: their capitals
        /// are those of a manuscript, and a name one has never read must be read right.
        /// </summary>
        public static Label Head()
        {
            Label head = Parts.Text("", UoTheme.Heading);
            if (!PlayerFont.Classic)
                head.AddThemeFontOverride("font", GameFont.Bold.Open());
            return head;
        }

        /// <summary>Writes a text that goes on in the next line where the card ends; nothing takes no room.</summary>
        public static void Write(Label label, string text, float widest)
        {
            label.Visible = text.Length > 0;
            if (text.Length == 0)
                return;
            label.Text = text;
            label.AddThemeConstantOverride("line_spacing", 0);
            Font font = label.GetThemeFont("font");
            int letters = label.GetThemeFontSize("font_size");
            bool longer = font.GetMultilineStringSize(text, fontSize: letters).X > widest;
            label.AutowrapMode = longer ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
            // A label learns how high it is only after it was laid out once, and the card is placed before that.
            label.CustomMinimumSize = !longer ? Vector2.Zero : new Vector2(widest, MathF.Ceiling(font.GetMultilineStringSize(text, width: widest, fontSize: letters,
                brkFlags: TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive).Y));
        }

        /// <summary>Says a name and the shard's lines under it; either may be empty. It grows wider before it is higher than <paramref name="room"/>.</summary>
        public void Fill(string name, string lines, float room, string badge = "")
        {
            if (_filled == (badge, name, lines, room))
                return;
            _filled = (badge, name, lines, room);
            string plain = TipModel.Plain(lines);
            for (int widest = Widest; ; widest += Widest / 2)
            {
                Write(_badge, badge, widest);
                Write(_name, name, widest);
                Write(_lines, plain, widest);
                if (widest >= 2 * Widest || GetCombinedMinimumSize().Y <= room)
                    break;
            }
        }

        public override void _Draw() => Edge(this);
    }
}
