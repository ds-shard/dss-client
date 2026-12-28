// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Focus;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Skills;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Finds a page, an action, an item or a skill by its name (Ctrl+K). It is a short cut: all it does is
    /// done somewhere else too.
    /// </summary>
    internal static class PaletteWindow
    {
        /// <summary>The key that opened it, closed it or picked from it, until the player lets go of it.</summary>
        private static Key _held;

        /// <summary>Opens it, or closes it. False when there is none, and the key is the game's.</summary>
        public static bool Toggle()
        {
            if (PalettePane.Current is { } open)
                open.Remove();
            else if (GamePanel.On && Client.Game?.UO?.World is { InGame: true, Player: not null })
                PalettePane.Begin();
            else
                return false;
            Hold(Key.K);
            return true;
        }

        internal static void Hold(Key key) => _held = key;

        /// <summary>
        /// A key that is held down goes on being pressed, and the search is gone by then: Enter would send the
        /// words that wait on the chat line, and Escape would throw them away. So the rest of that press is ours.
        /// </summary>
        public static bool Swallows(InputEvent e)
        {
            if (_held == Key.None || e is not InputEventKey key || key.Keycode != _held)
                return false;
            if (key.Echo)
                return true;
            _held = Key.None;
            return !key.Pressed;
        }

        /// <summary>Opens with things made up, for <c>tools/dss_ui</c>.</summary>
        public static ShardPane Sample() => PalettePane.Begin();
    }

    /// <summary>
    /// The quick search itself: a field that keeps the keyboard, and under it what it finds. It goes away once
    /// something is picked, with Escape, and with a click anywhere else.
    /// </summary>
    internal sealed partial class PalettePane : ShardPane
    {
        private const int Wide = 620, High = 440, Margin = 16, MaxDepth = 16, Leap = 8;
        private const double ReadEvery = 0.25;

        public static PalettePane Current => Front<PalettePane>(_ => true);

        private readonly PaletteModel _model = new();
        private readonly List<PaletteRow> _rows = new();
        private PanelContainer _card;
        private LineEdit _field;

        /// <summary>The field of another window of ours that the player was writing in: only one can have the keyboard.</summary>
        private LineEdit _before;
        private Button _close;
        private ScrollContainer _scroll;
        private VBoxContainer _list, _nothing;
        private Label _foot, _does;
        private Control _enter;
        private PageId? _page;
        private string _missing = "", _said = "";
        private double _since;

        public static PalettePane Begin()
        {
            var pane = new PalettePane { Name = "DssPalette" };
            pane.Build();
            return pane;
        }

        private static World World => Client.Game?.UO?.World;

        /// <summary>The card is one of them, so that a press beside the others does not take the keyboard from the field.</summary>
        protected override IEnumerable<Control> Controls =>
            _rows.Prepend<Control>(_card).Append(_scroll.GetVScrollBar()).Append(_field).Append(_close);

        public override Control Start => _field;

        protected override void CloseByPlayer() => Remove();

        protected override void Moved(Compat.Point at) { }

        // --- what it is made of ---------------------------------------------------------------------------

        private void Build()
        {
            _card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Stop };
            VBoxContainer all = Parts.Column(6);

            HBoxContainer head = Parts.Row(8);
            Label title = GameFont.Name("Busca");
            title.AddThemeColorOverride("font_color", UoTheme.Ink);
            head.AddChild(Padded(title, 0, 8, 0, 0, grows: false)); // its last letter runs past the width it tells
            _field = new LineEdit
            {
                PlaceholderText = "Página, ação, item ou habilidade...", MaxLength = 40,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            head.AddChild(_field);
            head.AddChild(_close = Parts.Press("Fechar", Remove, 70));
            _close.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            all.AddChild(head);

            VBoxContainer body = Parts.Column(0);
            body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _list = Parts.Column(0);
            body.AddChild(_scroll = Parts.Scroll(_list));
            body.AddChild(_nothing = Parts.Empty("Nada com esse nome.", "Tente só uma parte dele. Acentos e maiúsculas não importam."));
            all.AddChild(Parts.Sheet(Padded(body, 6, 6, 2, 4, grows: true)));

            all.AddChild(_foot = Parts.Text(""));
            _foot.ClipText = true;
            HFlowContainer hints = Parts.Grid(12);
            HBoxContainer enter = Parts.Hint("Enter", "");
            _does = (Label) enter.GetChild(1);
            hints.AddChild(_enter = enter);
            hints.AddChild(Parts.Hint("↑ ↓", "Escolher"));
            hints.AddChild(Parts.Hint("Esc", "Fechar"));
            all.AddChild(hints);
            _card.AddChild(all);

            if (Staged != null)
            {
                _model.Sample();
                _field.Text = _model.Text;
                _missing = PaletteModel.Missing(true, 2);
            }
            else
            {
                Read(World);
            }

            Vector2 room = Screen * ClientToArt;
            var size = new Vector2I(Math.Min(Wide, (int) room.X - Margin), Math.Min(High, (int) room.Y - Margin));
            _card.Size = size;
            _page = GamePanel.Shown;
            Show(_card, size, Centred(size));
            Fill();

            _field.TextChanged += Look;
            _field.GuiInput += Typed;
            _before = Open.Where(pane => pane != this).SelectMany(pane => pane.Spots).OfType<LineEdit>().FirstOrDefault(field => field.HasFocus());
            _field.GrabFocus();
            _field.CaretColumn = _field.Text.Length;
            // Only Escape, or a press outside, takes the keyboard from the field.
            _field.FocusExited += Left;
            if (Staged == null && GameKeys.On)
                WindowKeys.GoSoon(this); // it remembers where the keyboard was, and brings it back there
        }

        private static MarginContainer Padded(Control held, int left, int right, int top, int bottom, bool grows)
        {
            Control.SizeFlags size = grows ? Control.SizeFlags.ExpandFill : Control.SizeFlags.ShrinkBegin;
            var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = size, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            pad.AddThemeConstantOverride("margin_left", left);
            pad.AddThemeConstantOverride("margin_right", right);
            pad.AddThemeConstantOverride("margin_top", top);
            pad.AddThemeConstantOverride("margin_bottom", bottom);
            pad.AddChild(held);
            return pad;
        }

        private void Left()
        {
            if (Gone)
                return;
            if (Godot.Input.IsKeyPressed(Key.Escape))
                PaletteWindow.Hold(Key.Escape);
            else
                _before = null; // a press somewhere else, and the keyboard goes there
            Remove();
        }

        protected override void Removed()
        {
            if (_before != null && IsInstanceValid(_before) && _before.IsVisibleInTree())
                _before.GrabFocus();
        }

        public override void _Process(double delta)
        {
            base._Process(delta);
            if (Gone || Staged != null)
                return;
            // Ctrl+Tab and the like: the player is somewhere else already.
            if (GamePanel.Shown != _page)
            {
                Remove();
                return;
            }
            if (Open.FirstOrDefault(pane => !pane.Stays) != this)
                Raise();
            _since += delta;
            if (_since < ReadEvery)
                return;
            _since = 0;
            Read(World);
            Fill();
        }

        // --- what there is to find ---------------------------------------------------------------------------

        private void Read(World world)
        {
            if (world is not { InGame: true, Player: not null })
                return;
            var things = new List<PaletteThing>(PaletteModel.Pages(GameKeys.Map));
            // Without the keys of the game there is nobody to do them.
            if (GameKeys.On)
                things.AddRange(PaletteModel.Actions(GameKeys.Map, action => WorldFocus.On || !PaletteModel.IsAtTheWorld(action)));
            ReadPack(world, things);
            if (!SkillSheet.On)
                things.AddRange(world.Player.Skills.Where(skill => skill != null && !string.IsNullOrWhiteSpace(skill.Name)).Select(skill => new PaletteThing(
                    PaletteKind.Skill, (uint) skill.Index, skill.Name,
                    About: PaletteModel.SkillText(skill.ValueFixed, skill.IsClickable), Usable: skill.IsClickable)));
            else if (SkillSheet.Ready)
                things.AddRange(PaletteModel.Skills(SkillSheet.Book));
            _model.Take(things);
        }

        /// <summary>The items the shard already told of. A bag nobody opened stays shut, and is said to be so.</summary>
        private void ReadPack(World world, List<PaletteThing> things)
        {
            _missing = "";
            if (world.Player.FindItemByLayer(Layer.Backpack) is not { IsDestroyed: false } pack)
                return;
            int shut = 0;
            var seen = new HashSet<uint> { pack.Serial };
            var bags = new Queue<(Item Bag, string Name)>();
            bags.Enqueue((pack, "Mochila"));
            while (bags.TryDequeue(out (Item Bag, string Name) one))
            {
                for (LinkedObject node = one.Bag.Items; node != null; node = node.Next)
                {
                    if (node is not Item { IsDestroyed: false, Amount: > 0 } item || !seen.Add(item.Serial))
                        continue;
                    // Asks for the shard's own name of it when that is not here yet, as the page of the bag does.
                    if (_model.Looking)
                        world.OPL.Contains(item.Serial);
                    bool isBag = item.ItemData.IsContainer;
                    PaletteThing thing = PaletteModel.Of(ItemArt.LookOf(item), one.Name, isBag, item.Opened);
                    things.Add(thing);
                    if (!isBag)
                        continue;
                    if (!item.Opened)
                        shut++;
                    bags.Enqueue((item, thing.Name));
                }
            }
            _missing = PaletteModel.Missing(pack.Opened, shut);
        }

        // --- what it shows ---------------------------------------------------------------------------------------

        private void Fill()
        {
            IReadOnlyList<PaletteThing> found = _model.Found;
            _scroll.Visible = found.Count > 0;
            _nothing.Visible = found.Count == 0;
            int at = 0;
            Parts.Fill(_list, _rows, found, () => new PaletteRow(thing => Do(thing, byKey: false)),
                (row, thing) => row.Fill(thing, _model.Below(thing), picked: at++ == _model.At));

            string foot = _said.Length > 0 ? _said : _model.Summary(_missing);
            if (_foot.Text != foot)
                _foot.Text = foot;
            string does = _model.Picked is { } picked ? PaletteModel.Does(picked, World?.TargetManager.IsTargeting ?? false) : "";
            _enter.Visible = does.Length > 0;
            if (_does.Text != does)
                _does.Text = does;
        }

        private void Say(string words)
        {
            _said = words;
            Fill();
        }

        private void Look(string text)
        {
            _said = "";
            _model.Look(text);
            _scroll.ScrollVertical = 0;
            Fill();
        }

        /// <summary>The keys of the list, while the field keeps the keyboard.</summary>
        private void Typed(InputEvent e)
        {
            if (e is not InputEventKey { Pressed: true } key)
                return;
            switch (key.Keycode)
            {
                case Key.Up: Move(-1); break;
                case Key.Down: Move(1); break;
                case Key.Tab: Move(key.ShiftPressed ? -1 : 1); break;
                case Key.Pageup: Move(-Leap); break;
                case Key.Pagedown: Move(Leap); break;
                case Key.Enter or Key.KpEnter:
                    if (!key.Echo && _model.Picked is { } picked && Do(picked, byKey: true))
                        PaletteWindow.Hold(key.Keycode);
                    break;
                default: return;
            }
            _field.AcceptEvent();
        }

        private void Move(int by)
        {
            _said = "";
            _model.Move(by);
            Fill();
            Callable.From(Follow).CallDeferred(); // once the lines have found their places
        }

        /// <summary>Scrolls just as far as it takes to see the picked line, however often it is asked in a frame.</summary>
        private void Follow()
        {
            if (Gone || _model.At >= _rows.Count)
                return;
            Control row = _rows[_model.At];
            float top = row.Position.Y, bottom = top + row.Size.Y, seen = _scroll.Size.Y;
            if (top < _scroll.ScrollVertical)
                _scroll.ScrollVertical = (int) top;
            else if (bottom > _scroll.ScrollVertical + seen)
                _scroll.ScrollVertical = (int) MathF.Ceiling(bottom - seen);
        }

        // --- what the player does -----------------------------------------------------------------------------------

        /// <summary>Does the one thing the player picked, and closes. False when it cannot be done: then it says so, and stays.</summary>
        private bool Do(PaletteThing thing, bool byKey)
        {
            if (Gone || Staged != null || World is not { InGame: true, Player: not null } world)
                return false;
            _model.Pick(thing);
            if (Refusal(world, thing) is { } why)
            {
                Say(why);
                return false;
            }
            Remove();
            // The keyboard goes back to where it was first, so that what opens now returns there too.
            if (GameKeys.On)
                WindowKeys.Update();

            switch (thing.Kind)
            {
                case PaletteKind.Page:
                    Go(PanelMap.Key((PageId) thing.Id), byKey);
                    break;
                case PaletteKind.Action:
                    Act((KeyAction) thing.Id, byKey);
                    break;
                case PaletteKind.Item when world.TargetManager.IsTargeting:
                    world.TargetManager.Target(thing.Id);
                    break;
                case PaletteKind.Item:
                    if (thing.Opens && byKey)
                        WindowKeys.Expect();
                    GameActions.DoubleClick(world, thing.Id);
                    break;
                case PaletteKind.Skill when !SkillSheet.On:
                    GameActions.UseSkill((int) thing.Id);
                    break;
                case PaletteKind.Skill when thing.Usable:
                    SkillSheet.Use((ushort) thing.Id);
                    break;
                case PaletteKind.Skill:
                    SkillsPage.OpenAt((ushort) thing.Id);
                    if (byKey)
                        GamePanel.ToThePage();
                    break;
            }
            return true;
        }

        /// <summary>Why a thing cannot be done now, or null. The world went on since the line was written.</summary>
        private static string Refusal(World world, PaletteThing thing)
        {
            if (thing.Kind == PaletteKind.Item && !InPack(world, thing.Id))
                return $"{thing.Name}: não está mais na sua mochila.";
            if (thing.Kind != PaletteKind.Skill)
                return null;
            if (!SkillSheet.On)
                return thing.Usable ? null : $"{thing.Name}: não se usa diretamente, conta sozinha.";
            if (SkillSheet.Book.Skill((ushort) thing.Id) is not { } skill || thing.Usable && !SkillSheet.Book.CanUse(skill))
                return $"{thing.Name}: não dá para usar agora.";
            return null;
        }

        private static bool InPack(World world, uint serial)
        {
            uint pack = world.Player.FindItemByLayer(Layer.Backpack)?.Serial ?? 0;
            for (int depth = 0; depth < MaxDepth && world.Items.Get(serial) is { IsDestroyed: false } item && SerialHelper.IsItem(item.Container); depth++)
            {
                serial = item.Container;
                if (serial == pack)
                    return true;
            }
            return false;
        }

        /// <summary>Goes to a page as its key does, but for closing it when it is open already.</summary>
        private static void Go(KeyAction action, bool byKey)
        {
            if (PanelMap.Of(action) is not PageId id)
                return;
            PanelPage page = PanelBook.Of(id);
            if (GamePanel.Shown != id || !page.Shows(action))
                page.Turn(action);
            if (byKey && GamePanel.Shown == null)
                WindowKeys.Expect();
            GamePanel.Open(id);
            // Who was writing in the search of that page goes on writing there.
            if (byKey && !(page.Search?.HasFocus() ?? false))
                GamePanel.ToThePage();
        }

        private static void Act(KeyAction action, bool byKey)
        {
            if (PaletteModel.IsPart(action))
            {
                Go(action, byKey);
                return;
            }
            // Its key would close it.
            if (action == KeyAction.Help)
                KeysWindow.Shut();
            if (!PaletteModel.IsAtTheWorld(action))
            {
                GameKeys.Perform(action);
                return;
            }
            // The pointer is still where the list was, over who knows what: it does not say what is meant, and
            // the world needs a frame to look again.
            WorldFocus.PointerWasPut();
            Client.Game.GetTree().CreateTimer(0.05).Timeout += () => GameKeys.Perform(action);
        }
    }

    /// <summary>A line of the quick search: the key or the picture, the name, and at the end what kind of thing it is.</summary>
    internal sealed partial class PaletteRow : Button, IReadOut
    {
        private const int Low = 27, Tall = 40, Pad = 6, Lead = 44, Small = 14, CapHeight = 18;

        private static readonly Color Under = new("e0b050", 0.55f), Over = new("e0b050", 0.25f), Rule = new("5c554a", 0.35f),
            Mark = new("5a3a0c"), Plate = new("1c1812", 0.12f), PlateEdge = new("5a3a0c", 0.45f);

        private PaletteThing _thing, _pressed;
        private string _below = "";
        private Texture2D _picture;
        private bool _picked;

        public PaletteRow(Action<PaletteThing> does)
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            FocusMode = FocusModeEnum.None;
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            // The list may change between the press and the release: only what was pressed is meant.
            ButtonDown += () => _pressed = _thing;
            Pressed += () =>
            {
                if (_pressed.Is(_thing))
                    does(_thing);
            };
        }

        public string ReadOut => string.Join(" | ", new[] { _thing.Name, PaletteModel.KindName(_thing.Kind), _thing.Key, _below, _picked ? "escolhido" : "" }
            .Where(said => !string.IsNullOrEmpty(said)));

        public void Fill(PaletteThing thing, string below, bool picked)
        {
            if (thing == _thing && below == _below && picked == _picked)
                return;
            if (thing.Look.Graphic != _thing.Look.Graphic || thing.Look.Hue != _thing.Look.Hue)
                _picture = null;
            (_thing, _below, _picked) = (thing, below, picked);
            CustomMinimumSize = new Vector2(0, below.Length > 0 || thing.Look.Graphic != 0 ? Tall : Low);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (_picture == null && _thing.Look.Graphic != 0 && IsVisibleInTree() && (_picture = ItemArt.Of(_thing.Look)) != null)
                QueueRedraw();
        }

        public override void _Draw()
        {
            if (_picked || GetDrawMode() != DrawMode.Normal)
                DrawRect(new Rect2(Vector2.Zero, Size), _picked ? Under : Over);
            DrawRect(new Rect2(Pad, Size.Y - 1, Size.X - 2 * Pad, 1), Rule);
            float half = MathF.Round(Size.Y / 2f);
            if (_picked)
                DrawColoredPolygon(new[] { new Vector2(2, half - 5), new Vector2(8, half), new Vector2(2, half + 5) }, Mark);

            Font font = UoTheme.Font;
            float left = Pad + 6;
            if (_thing.Key.Length > 0)
            {
                float wide = MathF.Max(20, Wide(font, _thing.Key) + 8);
                var cap = new Rect2(left, half - CapHeight / 2f, wide, CapHeight);
                DrawRect(cap, Plate);
                DrawRect(new Rect2(cap.Position + new Vector2(0.5f, 0.5f), cap.Size - Vector2.One), PlateEdge, filled: false, width: 1);
                this.Write(font, new Vector2(left, Line(font, half, Small)), _thing.Key, HorizontalAlignment.Center, wide, Small, UoTheme.Ink);
                left += MathF.Max(0, wide + 6 - Lead);
            }
            else if (_picture != null)
            {
                var room = new Vector2(Lead - 6, Size.Y - 4);
                Vector2 size = _picture.GetSize();
                float shrink = 1f;
                while (size.X * shrink > room.X || size.Y * shrink > room.Y)
                    shrink /= 2f;
                size = (size * shrink).Round();
                DrawTextureRect(_picture, new Rect2((new Vector2(left, 2) + (room - size) / 2f).Round(), size), false, new Color(1, 1, 1, _thing.Gone ? 0.4f : 1f));
            }
            left += Lead;

            string kind = PaletteModel.KindName(_thing.Kind);
            float right = Size.X - Pad - Wide(font, kind);
            this.Write(font, new Vector2(right, Line(font, half, Small)), kind, HorizontalAlignment.Left, -1, Small, UoTheme.Muted);
            right -= 2 * Pad;

            bool two = _below.Length > 0;
            Color ink = _thing.Gone ? UoTheme.Muted : UoTheme.Ink;
            this.Write(font, new Vector2(left, Line(font, two ? Size.Y * 0.32f : half, UoTheme.FontSize)),
                ListRow.Cut(font, _thing.Name, right - left, UoTheme.FontSize), HorizontalAlignment.Left, -1, UoTheme.FontSize, ink);
            if (two)
                this.Write(font, new Vector2(left, Line(font, Size.Y * 0.72f, Small)), ListRow.Cut(font, _below, right - left, Small),
                    HorizontalAlignment.Left, -1, Small, UoTheme.Muted);
        }

        private static float Wide(Font font, string text) => font.GetStringSize(text, HorizontalAlignment.Left, -1, Small).X;

        private static float Line(Font font, float middle, int size) => MathF.Round(middle - font.GetHeight(size) / 2f + font.GetAscent(size));
    }
}
