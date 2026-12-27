// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Input.Gamepad;
using GUO.Input.Touch;
using GUO.Dss.Hud;
using GUO.Dss.Keys;

namespace GUO.Dss.Focus
{
    /// <summary>
    /// The thing in focus, drawn: its tile marked on the ground, and over it a card with its name, what
    /// the shard says of it, and the keys that do something with it. A thing the player merely stands
    /// beside has a short card and a faint mark.
    /// </summary>
    internal sealed partial class FocusView : Node
    {
        /// <summary>Over the orbs, under the shard's windows.</summary>
        private const int LayerIndex = 61;

        /// <summary>The width a line of the card is broken at, in art pixels.</summary>
        private const int TextWidth = 240;

        private CanvasLayer _layer;
        private TileMark _mark;
        private PanelContainer _card;
        private Label _name, _lines;
        private ProgressBar _hits;
        private HBoxContainer _hints;
        private string _hinted;
        private ulong _hintedAt;
        private uint _hintedOf;
        private bool _drawnInArt;

        public void Hide()
        {
            if (_layer != null)
                _layer.Visible = false;
        }

        public void Show(World world, Entity thing)
        {
            if (thing == null)
            {
                Hide();
                return;
            }
            // The client's art and font can come a moment after the world.
            if (_layer == null || !_drawnInArt && UoTheme.Ready)
                Build();
            _layer.Visible = true;

            bool chosen = WorldFocus.Chosen, targets = world.TargetManager.IsTargeting;
            Color colour = Colour(thing);
            _mark.Show(thing, colour, chosen);
            _mark.Visible = !WindowKeys.Covers(TileMark.Bounds(thing));

            world.OPL.TryGetNameAndData(thing.Serial, out string name, out string said);
            _name.Text = string.IsNullOrWhiteSpace(name) ? NameOf(thing) : name;
            _name.AddThemeColorOverride("font_color", colour);
            _lines.Visible = chosen && !string.IsNullOrWhiteSpace(said);
            if (_lines.Visible && _lines.Text != said)
            {
                _lines.Text = said;
                bool longer = UoTheme.Font.GetMultilineStringSize(said, fontSize: UoTheme.FontSize).X > TextWidth;
                _lines.AutowrapMode = longer ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
                _lines.CustomMinimumSize = new Vector2(longer ? TextWidth : 0, 0);
            }
            _hits.Visible = thing.HitsMax > 0 && thing.Hits < thing.HitsMax && thing is Mobile;
            _hits.MaxValue = Math.Max((ushort) 1, thing.HitsMax);
            _hits.Value = thing.Hits;
            Hint(thing, targets);
            Place(thing);
        }

        private static string NameOf(Entity thing)
        {
            string name = string.IsNullOrWhiteSpace(thing.Name) && thing is Item item ? item.ItemData.Name : thing.Name;
            return string.IsNullOrWhiteSpace(name) ? "..." : name.Trim();
        }

        /// <summary>Red for who may attack the player, gold for a thing, and the rest as the world has them.</summary>
        private static Color Colour(Entity thing) => thing is not Mobile mobile ? UoTheme.Gold : mobile.NotorietyFlag switch
        {
            NotorietyFlag.Murderer or NotorietyFlag.Enemy => new Color("ff6a55"),
            NotorietyFlag.Criminal or NotorietyFlag.Gray => new Color("d9d2c3"),
            NotorietyFlag.Ally => new Color("8ee07a"),
            _ => new Color("7fc4ff"),
        };

        private void Build()
        {
            _layer?.QueueFree();
            _drawnInArt = UoTheme.Ready;
            _layer = new CanvasLayer { Layer = LayerIndex };
            AddChild(_layer);
            _layer.AddChild(_mark = new TileMark());
            _card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            _card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color("14100bE0"), BorderColor = new Color("8a6a2c"), AntiAliasing = false,
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 5,
            });
            var body = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            body.AddThemeConstantOverride("separation", 2);
            body.AddChild(_name = Centred(UoTheme.Gold));
            body.AddChild(_hits = new ProgressBar
            {
                ShowPercentage = false, CustomMinimumSize = new Vector2(96, 5), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            _hits.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color("3a1210") });
            _hits.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color("c0302a") });
            body.AddChild(_lines = Centred(UoTheme.Cream));
            _hints = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            _hints.AddThemeConstantOverride("separation", 5);
            body.AddChild(_hints);
            _card.AddChild(body);
            _layer.AddChild(_card);
            _hinted = null;
            _hintedOf = 0;
        }

        private static Label Centred(Color colour)
        {
            Label label = UoTheme.Label("", colour);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.MouseFilter = Control.MouseFilterEnum.Ignore;
            return label;
        }

        /// <summary>The keys of the card: what the first deed is, and that there are others.</summary>
        private void Hint(Entity thing, bool targets)
        {
            ulong now = Godot.Time.GetTicksMsec();
            if (_hintedOf == thing.Serial && now - _hintedAt < 100)
                return;
            (_hintedOf, _hintedAt) = (thing.Serial, now);
            var hints = new List<(string Key, string Does)>();
            KeyMap map = GameKeys.Map;
            if (GameKeys.On && targets)
            {
                hints.Add((map.Cap(KeyAction.Interact), "Escolher"));
                hints.Add((map.Cap(KeyAction.Windows), "Você"));
                hints.Add((map.Cap(KeyAction.Close), "Cancelar"));
            }
            else if (GameKeys.On && WorldFocus.DeedsOf(thing) is { Count: > 0 } deeds)
            {
                if (WorldFocus.First(deeds) is not { } first)
                    hints.Add((map.Cap(KeyAction.Interact), deeds.Count == 1 ? "1 ação" : $"{deeds.Count} ações"));
                else
                {
                    hints.Add((map.Cap(KeyAction.Interact), first.Name));
                    if (deeds.Count > 1)
                        hints.Add((map.Cap(KeyAction.Actions), $"mais {deeds.Count - 1}"));
                }
            }

            string all = string.Join('\n', hints);
            if (all == _hinted)
                return;
            _hinted = all;
            foreach (Node old in _hints.GetChildren())
            {
                _hints.RemoveChild(old);
                old.QueueFree();
            }
            _hints.Visible = hints.Count > 0;
            foreach ((string key, string does) in hints)
            {
                _hints.AddChild(Cap(key));
                _hints.AddChild(UoTheme.Label(does, UoTheme.Cream));
            }
        }

        /// <summary>A key as a small light plate with its letter.</summary>
        public static Control Cap(string key)
        {
            var cap = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            cap.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color("e6dcc2"), BorderColor = new Color("6d5a35"), AntiAliasing = false,
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 2,
                ContentMarginLeft = 5, ContentMarginRight = 5, ContentMarginTop = -2, ContentMarginBottom = -2,
            });
            Label letter = UoTheme.Label(key, UoTheme.Ink);
            letter.HorizontalAlignment = HorizontalAlignment.Center;
            letter.CustomMinimumSize = new Vector2(7, 0);
            cap.AddChild(letter);
            return cap;
        }

        /// <summary>Over the thing's head, and always whole on the screen.</summary>
        private void Place(Entity thing)
        {
            int scale = Math.Max(1, (int) MathF.Round(GUO.Client.Game.DpiScale));
            _card.Scale = new Vector2(scale, scale);
            _card.Size = Vector2.Zero;
            Vector2 size = _card.GetCombinedMinimumSize() * scale;
            Vector2 screen = _card.GetViewportRect().Size;
            Vector2 at = RadarView.Head(thing) - new Vector2(size.X / 2f, size.Y + 6 * scale);
            // Under the client's top bar, and off the sides.
            float top = 28 * GUO.Client.Game.DpiScale;
            _card.Position = new Vector2(Math.Clamp(at.X, 0, Math.Max(0, screen.X - size.X)),
                Math.Clamp(at.Y, top, Math.Max(top, screen.Y - size.Y))).Round();
            _card.Position -= new Vector2(0, HotbarView.Over(new Rect2(_card.Position, size))); // the bar of keys is drawn over this layer
            // The client draws its windows with the world, under this layer: what they cover stays covered.
            _card.Visible = !WindowKeys.Covers(new Rect2(_card.Position, size));
        }
    }

    /// <summary>The mark on the ground under the thing in focus: its tile, as the client draws one.</summary>
    internal sealed partial class TileMark : Control
    {
        private Entity _thing;
        private Color _colour;
        private bool _chosen;

        public TileMark() => MouseFilter = MouseFilterEnum.Ignore;

        public void Show(Entity thing, Color colour, bool chosen)
        {
            (_thing, _colour, _chosen) = (thing, colour, chosen);
            QueueRedraw();
        }

        /// <summary>The tile under a thing, on the screen.</summary>
        public static Rect2 Bounds(Entity thing)
        {
            if (GUO.Client.Game?.Scene?.Camera == null)
                return default;
            Vector2[] tile = Tile(thing);
            return new Rect2(tile[0], Vector2.Zero).Expand(tile[1]).Expand(tile[2]).Expand(tile[3]);
        }

        /// <summary>The corners of the tile: top, right, bottom, left.</summary>
        private static Vector2[] Tile(Entity thing)
        {
            Compat.Point at = thing.RealScreenPosition;
            int x = at.X + (int) thing.Offset.X + 22, y = at.Y + (int) (thing.Offset.Y - thing.Offset.Z) + 22;
            return new[]
            {
                RadarView.ToWindow(new Compat.Point(x, y - 22)),
                RadarView.ToWindow(new Compat.Point(x + 22, y)),
                RadarView.ToWindow(new Compat.Point(x, y + 22)),
                RadarView.ToWindow(new Compat.Point(x - 22, y)),
            };
        }

        public override void _Draw()
        {
            if (_thing is not { IsDestroyed: false } || GUO.Client.Game?.Scene?.Camera == null)
                return;
            Vector2[] tile = Tile(_thing);
            float line = Math.Max(1f, MathF.Round(GUO.Client.Game.DpiScale));
            if (_chosen)
                DrawColoredPolygon(tile, new Color(_colour, 0.18f));
            // Only the corners of the tile: a closed diamond hides what lies on it.
            for (int i = 0; i < 4; i++)
                foreach (int beside in new[] { (i + 1) % 4, (i + 3) % 4 })
                    DrawLine(tile[i], tile[i].Lerp(tile[beside], 0.3f), new Color(_colour, _chosen ? 1f : 0.55f), _chosen ? 2 * line : line);
        }
    }
}
