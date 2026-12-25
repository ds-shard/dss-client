// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Game.Managers;
using GUO.Input.Touch;
using GUO.Notatree.ShardUi;
using GUO.Notatree.Text;
using GUO.UI.Authoring;

namespace GUO.Notatree.Gumps
{
    /// <summary>One shard gump on the screen, in the frame the shard gave it.</summary>
    internal sealed partial class ShardGumpWindow : ShardPane
    {
        private readonly ShardGump _gump;
        private readonly Action<GumpReply> _reply;
        private readonly AuthoredGumpView _view = new();

        public uint Sender { get; }
        public uint GumpId { get; }

        private ShardGumpWindow(uint sender, uint gumpId, ShardGump gump, Action<GumpReply> reply)
        {
            (Sender, GumpId, _gump, _reply) = (sender, gumpId, gump, reply);
        }

        /// <summary>Opens a gump at a place on the screen. The one it replaces goes without an answer.</summary>
        public static void Open(uint sender, uint gumpId, int x, int y, ShardGump gump, Func<int, Texture2D> art, Action<GumpReply> reply)
        {
            Dismiss(sender, gumpId);
            var window = new ShardGumpWindow(sender, gumpId, gump, reply) { Name = "NotatreeShardGump" };
            var root = new Control { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            window.Show(root, new Vector2I(gump.Document.Width, gump.Document.Height), new Compat.Point(x, y));
            root.AddChild(window._view);
            window._view.Build(gump.Document, art);
            window.Style(art);
            window._view.Reply += window.Answer;
        }

        /// <summary>The front window of a gump id, or null.</summary>
        public static ShardGumpWindow Find(uint gumpId) => Front<ShardGumpWindow>(w => w.GumpId == gumpId);

        /// <summary>Takes a gump off the screen without an answer.</summary>
        public static void Dismiss(uint sender, uint gumpId) =>
            Front<ShardGumpWindow>(w => w.Sender == sender && w.GumpId == gumpId)?.Remove();

        /// <summary>Answers the shard and closes.</summary>
        public void Answer(GumpReply reply)
        {
            if (Gone)
                return;
            Remove();
            _reply(reply);
        }

        protected override IEnumerable<Control> Controls => _view.Elements.Values;

        protected override bool CanMove => _gump.CanMove;

        protected override void Moved(Compat.Point at) => UIManager.SavePosition(GumpId, at);

        protected override void CloseByPlayer()
        {
            if (_gump.CanClose)
                Answer(new GumpReply(ShardGump.CloseReply, Array.Empty<uint>(), Array.Empty<Tuple<ushort, string>>()));
        }

        /// <summary>What the view does not know of a classic gump: its own switches, bare text, see-through panes.</summary>
        private void Style(Func<int, Texture2D> art)
        {
            int size = PlayerFont.GumpSize(ShardGump.FontSize);
            foreach (GumpElement e in _gump.Document.Elements)
            {
                if (!_view.Elements.TryGetValue(e.Id, out Control control))
                    continue;

                if (_gump.Faded.Contains(e.Id))
                    control.Modulate = new Color(1, 1, 1, 0.5f);
                switch (control)
                {
                    case Panel pane when _gump.Shades.Contains(e.Id):
                        pane.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.5f) });
                        break;
                    case CheckBox box:
                        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                            box.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
                        foreach (string icon in new[] { "unchecked", "radio_unchecked" })
                            box.AddThemeIconOverride(icon, art(e.Graphic));
                        foreach (string icon in new[] { "checked", "radio_checked" })
                            box.AddThemeIconOverride(icon, art(e.GraphicDown));
                        box.Size = new Vector2(e.Width, e.Height);
                        break;
                    case BaseButton button:
                        // Keys belong to the game, not to a button that was once clicked.
                        button.FocusMode = Control.FocusModeEnum.None;
                        break;
                    case Label label:
                        label.VerticalAlignment = VerticalAlignment.Top;
                        label.ClipText = ShardGump.IsCropped(e);
                        label.AddThemeFontSizeOverride("font_size", size);
                        break;
                    case RichTextLabel html:
                        html.AddThemeColorOverride("default_color", Color.FromString(e.Color, Colors.White));
                        html.AddThemeFontSizeOverride("normal_font_size", size);
                        html.ScrollActive = _gump.Scrolled.Contains(e.Id);
                        html.HorizontalAlignment = _gump.Centred.Contains(e.Id) ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                        if (!html.ScrollActive)
                            html.MouseFilter = Control.MouseFilterEnum.Ignore;
                        break;
                    case LineEdit entry:
                        // It lies on the shard's own frame (usually resizepic 0x0BB8): no second box.
                        entry.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
                        entry.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                        entry.AddThemeFontSizeOverride("font_size", size);
                        break;
                }
            }
        }
    }
}
