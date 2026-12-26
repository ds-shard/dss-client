// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Game;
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
        private const int Widest = 260;

        private PanelContainer _card;
        private Label _name, _lines;
        private Control _on;
        private ulong _since;
        private bool _inArt;

        public TipView() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Process(double delta)
        {
            Control on = Hand.Full ? null : Told(ShardPane.Hovered);
            if (on != _on)
                (_on, _since) = (on, Godot.Time.GetTicksMsec());
            if (on == null || Godot.Time.GetTicksMsec() - _since < After || !Say(on))
            {
                if (_card != null)
                    _card.Visible = false;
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
            string given = Parts.TipOf(on), name = given, lines = "";
            if (given.Length == 0)
            {
                uint serial = on is ItemCell cell ? cell.Serial : ((ListRow) on).Serial;
                World world = Client.Game?.UO?.World;
                if (world?.Items.Get(serial) is not { } item)
                    return false;
                // Asks the shard for its words when they are not here yet.
                world.OPL.Contains(serial);
                world.OPL.TryGetNameAndData(serial, out _, out lines);
                name = ItemArt.NameOf(item);
            }
            if (string.IsNullOrWhiteSpace(name))
                return false;
            if (_card == null || !_inArt && UoTheme.Ready)
                Build();
            Write(_name, name);
            Write(_lines, lines?.Trim() ?? "");
            return _card.Visible = true;
        }

        private static void Write(Label label, string text)
        {
            label.Visible = text.Length > 0;
            if (label.Text == text)
                return;
            label.Text = text;
            bool longer = UoTheme.Font.GetMultilineStringSize(text, fontSize: UoTheme.FontSize).X > Widest;
            label.AutowrapMode = longer ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
            label.CustomMinimumSize = new Vector2(longer ? Widest : 0, 0);
        }

        private void Build()
        {
            _card?.QueueFree();
            _inArt = UoTheme.Ready;
            _card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = MouseFilterEnum.Ignore };
            _card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color("14100bF0"), BorderColor = new Color("8a6a2c"), AntiAliasing = false,
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 5,
            });
            VBoxContainer body = Parts.Column(0);
            body.AddChild(_name = Parts.Text("", UoTheme.Gold));
            body.AddChild(_lines = Parts.Text("", UoTheme.Cream));
            _card.AddChild(body);
            AddChild(_card);
        }

        /// <summary>Beside the pointer, and always whole on the screen.</summary>
        private void Place()
        {
            int scale = Math.Max(1, (int) MathF.Round(Client.Game.DpiScale));
            _card.Scale = new Vector2(scale, scale);
            _card.Size = Vector2.Zero;
            Vector2 size = _card.GetCombinedMinimumSize() * scale, screen = GetViewportRect().Size, at = ShardPane.Pointer;
            Vector2 to = at + new Vector2(18, 14) * scale;
            if (to.X + size.X > screen.X)
                to.X = at.X - size.X - 8 * scale;
            if (to.Y + size.Y > screen.Y)
                to.Y = at.Y - size.Y - 8 * scale;
            _card.Position = to.Max(Vector2.Zero).Round();
        }
    }
}
