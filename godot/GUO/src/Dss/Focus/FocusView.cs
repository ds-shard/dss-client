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
using GUO.Dss.Ui.Kit;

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

        private CanvasLayer _layer;
        private TileMark _mark;
        private FocusCard _card;
        private ulong _filledAt;
        private uint _filledOf;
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

            _mark.Show(thing, Colour(thing), WorldFocus.Chosen);
            _mark.Visible = !WindowKeys.Covers(TileMark.Bounds(thing));

            // The list of what can be done with it has its name too, and needs the room.
            if (VerbMenu.IsOf(thing.Serial))
            {
                _card.Visible = false;
                return;
            }
            ulong now = Godot.Time.GetTicksMsec();
            if (_filledOf != thing.Serial || now - _filledAt >= 100)
            {
                (_filledOf, _filledAt) = (thing.Serial, now);
                _card.Fill(Read(world, thing));
            }
            Place(thing);
        }

        /// <summary>What there is to say of the thing in focus.</summary>
        private static FocusText Read(World world, Entity thing)
        {
            world.OPL.TryGetNameAndData(thing.Serial, out string name, out string said);
            var mobile = thing as Mobile;
            return new FocusText(
                TipModel.Plain(name) is { Length: > 0 } told ? told : NameOf(thing),
                mobile == null ? Standing.Unknown : (Standing) mobile.NotorietyFlag,
                WorldFocus.Chosen ? TipModel.Plain(said) : "",
                mobile == null ? null : FocusModel.Life(thing.Hits, thing.HitsMax),
                GameKeys.On ? FocusModel.Hints(WorldFocus.DeedsOf(thing), thing.Distance, world.TargetManager.IsTargeting, Keys) : new List<KeyHint>());
        }

        /// <summary>The names of the keys the card and the list speak of, as the player has them now.</summary>
        public static FocusKeys Keys => new(GameKeys.Map.Cap(KeyAction.Interact), GameKeys.Map.Cap(KeyAction.Actions),
            GameKeys.Map.Cap(KeyAction.Examine), GameKeys.Map.Cap(KeyAction.Windows), GameKeys.Map.Cap(KeyAction.Close));

        /// <summary>What a thing is called where the shard has no list of its properties.</summary>
        public static string NameOf(Entity thing)
        {
            string name = thing is Item item ? ItemArt.NameOf(item) : thing?.Name;
            return string.IsNullOrWhiteSpace(name) ? "..." : name.Trim();
        }

        /// <summary>The colour of the mark on the ground: red for who may attack the player, gold for a thing. The card says it in words.</summary>
        private static Color Colour(Entity thing) => thing is not Mobile mobile ? UoTheme.Gold : mobile.NotorietyFlag switch
        {
            NotorietyFlag.Murderer or NotorietyFlag.Enemy => new Color("ff6a55"),
            NotorietyFlag.Criminal or NotorietyFlag.Gray => new Color("d9d2c3"),
            NotorietyFlag.Ally => new Color("8ee07a"),
            _ => new Color("7fc4ff"),
        };

        /// <summary>A key and what it does: a size under the text of a window, and part of the ground seen through.</summary>
        public const int HintSize = UoTheme.FontSize - 2;
        public const float HintSeen = 0.75f;

        private void Build()
        {
            _layer?.QueueFree();
            _drawnInArt = UoTheme.Ready;
            _layer = new CanvasLayer { Layer = LayerIndex };
            AddChild(_layer);
            _layer.AddChild(_mark = new TileMark());
            _layer.AddChild(_card = new FocusCard { TextureFilter = CanvasItem.TextureFilterEnum.Nearest });
            _filledOf = 0;
        }

        /// <summary>A key as a small plate with its letter, fainter than what it stands beside: it is there for who looks for it.</summary>
        /// <param name="ground">The colour of letters where it stands: ink on paper, cream on black.</param>
        public static Control Cap(string key, Color ground)
        {
            var cap = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            cap.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(UoTheme.Cream, ground.Luminance > 0.5f ? 0.08f : 0.30f), BorderColor = new Color(ground, 0.30f), AntiAliasing = false,
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = -1, ContentMarginBottom = -1,
            });
            Label letter = UoTheme.Label(key, new Color(ground, HintSeen));
            letter.AddThemeFontSizeOverride("font_size", HintSize);
            letter.HorizontalAlignment = HorizontalAlignment.Center;
            letter.CustomMinimumSize = new Vector2(7, 0);
            cap.AddChild(letter);
            return cap;
        }

        /// <summary>Over the thing's head, or beside it at the top of the screen, and always whole.</summary>
        private void Place(Entity thing)
        {
            float scale = Math.Max(0.5f, GUO.Client.Game.DpiScale);
            _card.Scale = new Vector2(scale, scale);
            _card.Size = Vector2.Zero;
            Vector2 size = _card.GetCombinedMinimumSize() * scale, screen = _card.GetViewportRect().Size;
            Rect2 tile = TileMark.Bounds(thing);
            float free = 6 * scale, top = 28 * GUO.Client.Game.DpiScale; // under the client's top bar
            (float x, float y) = TipModel.Over((tile.Position.X - free, RadarView.Head(thing).Y - free, tile.End.X + free, tile.End.Y + free), (size.X, size.Y), (screen.X, screen.Y), top);
            Vector2 to = new Vector2(x, y).Round();
            to -= new Vector2(0, HotbarView.Over(new Rect2(to, size))); // the bar of keys is drawn over this layer
            _card.Position = to;
            // The client draws its windows with the world, under this layer: what they cover stays covered.
            _card.Visible = !WindowKeys.Covers(new Rect2(to, size));
        }
    }

    /// <summary>What the card of the thing in focus says.</summary>
    /// <param name="Name">What it is called.</param>
    /// <param name="Standing">What somebody is before the law; <see cref="Standing.Unknown"/> for a thing.</param>
    /// <param name="Lines">What the shard says of it, line by line.</param>
    /// <param name="Life">How much life is left to who is hurt, in parts of a hundred.</param>
    /// <param name="Hints">What the keys do with it.</param>
    internal readonly record struct FocusText(string Name, Standing Standing, string Lines, int? Life, IReadOnlyList<KeyHint> Hints);

    /// <summary>The card of the thing in focus: on the same parchment as the tips in the windows.</summary>
    internal sealed partial class FocusCard : PanelContainer
    {
        /// <summary>The width a line is broken at, in art pixels.</summary>
        private const int Widest = 260;

        private static readonly Color Blood = new("8c1c12"), Friend = new("2c5a1c"), Blue = new("1d4777");

        private readonly Label _name, _standing, _lines;
        private readonly Meter _life = new(new Color("a02a20"), 130) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        private readonly HBoxContainer _hints = Parts.Row(10);
        private string _hinted = "";

        public FocusCard()
        {
            Theme = Guise.Theme;
            MouseFilter = MouseFilterEnum.Ignore;
            AddThemeStyleboxOverride("panel", TipCard.Paper());
            VBoxContainer body = Parts.Column(2);
            body.AddChild(_name = Centred(TipCard.Head()));
            body.AddChild(_standing = Centred(Parts.Text("")));
            body.AddChild(_life);
            body.AddChild(_lines = Centred(Parts.Text("")));
            _hints.Alignment = BoxContainer.AlignmentMode.Center;
            _hints.Visible = false;
            body.AddChild(_hints);
            AddChild(body);
        }

        private static Label Centred(Label label)
        {
            label.HorizontalAlignment = HorizontalAlignment.Center;
            return label;
        }

        public void Fill(FocusText text)
        {
            if (_name.Text != text.Name)
                TipCard.Write(_name, text.Name, Widest);
            _standing.Text = FocusModel.Said(text.Standing);
            _standing.Visible = _standing.Text.Length > 0;
            _standing.AddThemeColorOverride("font_color", text.Standing switch
            {
                Standing.Murderer or Standing.Enemy => Blood,
                Standing.Ally => Friend,
                Standing.Innocent => Blue,
                _ => UoTheme.Muted,
            });
            _life.Visible = text.Life != null;
            if (text.Life is int left)
                _life.Fill(left / 100f, $"Vida {left}%");
            if (_lines.Text != text.Lines || _lines.Visible != text.Lines.Length > 0)
                TipCard.Write(_lines, text.Lines, Widest);

            string hinted = string.Join('\n', text.Hints);
            if (hinted == _hinted)
                return;
            _hinted = hinted;
            Parts.Clear(_hints);
            _hints.Visible = text.Hints.Count > 0;
            foreach (KeyHint hint in text.Hints)
                _hints.AddChild(Parts.Hint(hint.Key, hint.Does));
        }

        public override void _Draw() => TipCard.Edge(this);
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
