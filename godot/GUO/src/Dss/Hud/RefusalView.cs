// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Game;
using GUO.Input.Gamepad;
using GUO.Input.Touch;

namespace GUO.Dss.Hud
{
    /// <summary>
    /// Displays brief, deduplicated refusal feedback directly above the player character while keeping
    /// the original message in the journal. Driven by <c>0x27</c> lift/drop denials and ready for
    /// server-marked refusal messages once the shard tags them.
    /// </summary>
    internal sealed partial class RefusalView : Node
    {
        /// <summary>Above <c>FocusView</c> (61) and below panes (65).</summary>
        private const int LayerIndex = 62;

        private const int FontSize = 14, HeadGap = 14;

        private static RefusalView _current;

        private readonly RefusalFeed _feed = new();
        private CanvasLayer _layer;
        private VBoxContainer _stack;
        private bool _built;

        /// <summary>Surfaces a <c>0x27</c> lift/drop refusal near the character.</summary>
        public static void Tell(byte denyMoveCode, string localized = null) =>
            Tell(string.IsNullOrWhiteSpace(localized) ? RefusalModel.DenyMoveText(denyMoveCode) : localized);

        /// <summary>Surfaces a refusal message near the character (deduplicated within a short window).</summary>
        public static void Tell(string text) => _current?._feed.Push(text, Godot.Time.GetTicksMsec());

        public override void _Ready() => _current = this;

        public override void _ExitTree()
        {
            if (_current == this)
                _current = null;
        }

        public override void _Process(double delta)
        {
            World world = Client.Game?.UO?.World;
            if (world is not { InGame: true } || world.Player == null || Client.Game?.Scene?.Camera == null)
            {
                _feed.Clear();
                if (_layer != null)
                    _layer.Visible = false;
                return;
            }

            ulong now = Godot.Time.GetTicksMsec();
            _feed.Prune(now);
            if (_feed.Entries.Count == 0)
            {
                if (_layer != null)
                    _layer.Visible = false;
                return;
            }

            if (!_built)
                Build();

            SyncLines(now);
            Place(world.Player);
            _layer.Visible = true;
        }

        private void Build()
        {
            _built = true;
            _layer = new CanvasLayer { Layer = LayerIndex, Visible = false };
            AddChild(_layer);
            _stack = new VBoxContainer
            {
                Name = "RefusalStack",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Alignment = BoxContainer.AlignmentMode.End,
            };
            _stack.AddThemeConstantOverride("separation", 3);
            _layer.AddChild(_stack);
        }

        private void SyncLines(ulong now)
        {
            var entries = _feed.Entries;
            while (_stack.GetChildCount() > entries.Count)
            {
                Node extra = _stack.GetChild(_stack.GetChildCount() - 1);
                _stack.RemoveChild(extra);
                extra.QueueFree();
            }
            while (_stack.GetChildCount() < entries.Count)
                _stack.AddChild(MakePill());

            for (int i = 0; i < entries.Count; i++)
            {
                var pill = (PanelContainer) _stack.GetChild(i);
                var label = (Label) pill.GetChild(0);
                if (label.Text != entries[i].Text)
                    label.Text = entries[i].Text;
                float alpha = RefusalModel.Alpha(entries[i], now);
                pill.Modulate = new Color(1f, 1f, 1f, alpha);
            }
        }

        private static PanelContainer MakePill()
        {
            var pill = new PanelContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            };
            pill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.11f, 0.05f, 0.04f, 0.88f),
                BorderColor = new Color("a04132"),
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 3,
                CornerRadiusTopRight = 3,
                CornerRadiusBottomLeft = 3,
                CornerRadiusBottomRight = 3,
                ContentMarginLeft = 8,
                ContentMarginRight = 8,
                ContentMarginTop = 2,
                ContentMarginBottom = 2,
            });
            var label = new Label
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            if (UoTheme.Font is Font font)
                label.AddThemeFontOverride("font", font);
            label.AddThemeFontSizeOverride("font_size", FontSize);
            label.AddThemeColorOverride("font_color", new Color("f7d8cc"));
            label.AddThemeColorOverride("font_shadow_color", Colors.Black);
            label.AddThemeConstantOverride("shadow_offset_x", 1);
            label.AddThemeConstantOverride("shadow_offset_y", 1);
            pill.AddChild(label);
            return pill;
        }

        private void Place(GUO.Game.GameObjects.Entity player)
        {
            float scale = Math.Max(0.5f, Client.Game?.DpiScale ?? 1f);
            _stack.Scale = new Vector2(scale, scale);
            _stack.Size = Vector2.Zero;
            Vector2 size = _stack.GetCombinedMinimumSize() * scale;
            Vector2 screen = _stack.GetViewportRect().Size;
            Vector2 head = RadarView.Head(player);

            float top = 28f * scale;
            float x = Math.Clamp(head.X - size.X / 2f, 4f, Math.Max(4f, screen.X - size.X - 4f));
            float y = Math.Clamp(head.Y - size.Y - HeadGap * scale, top, Math.Max(top, screen.Y - size.Y - 4f));
            _stack.Position = new Vector2(x, y).Round();
        }
    }
}
