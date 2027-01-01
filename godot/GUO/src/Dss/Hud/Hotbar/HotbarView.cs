// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Skills;
using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Input;
using GUO.Input.Touch;
using GUO.Network;
using GUO.Utility;

namespace GUO.Dss.Hud
{
    /// <summary>
    /// The bar of keys at the foot of the screen: ten places, 1 to 0, for an item, a skill or a macro. A key
    /// or a click does one thing, once; nothing plays by itself, and nothing on the bar speaks.
    /// </summary>
    /// <remarks>
    /// It is a part of the screen (<see cref="ShardPane.Stays"/>): it lies under the windows, and comes over
    /// them only while the player holds something that could go there, while the keyboard is in it, and for a
    /// moment after a key filled a place. It is there with the panel, and not without (<see cref="GamePanel.On"/>).
    /// </remarks>
    internal sealed partial class HotbarView : ShardPane
    {
        /// <summary>What a place of the bar is while the player drags it.</summary>
        private const string Moving = "place";

        private const string Kept = "barra";

        /// <summary>How often it looks at the world, and how long it stays over a window after a key filled a place, in milliseconds.</summary>
        private const ulong ReadEvery = 250, ShownFor = 2500;

        /// <summary>The line the player types on, in client pixels (<see cref="OrbLayout"/>), and the air over it when it grows.</summary>
        private const int ChatLine = 22, OverChat = 6;

        private const int MaxDepth = 16;

        private static HotbarView _bar;

        private readonly HotbarModel _model = new();
        private readonly List<PlaceCell> _cells = new();
        private readonly bool[] _taken = new bool[HotbarModel.Count];

        // What the last look at the character's things found for each place.
        private readonly int[] _fits = new int[HotbarModel.Count], _sums = new int[HotbarModel.Count];
        private readonly uint[] _found = new uint[HotbarModel.Count];
        private bool _whole;

        private Control _root;
        private HotbarLayout _layout;
        private string _keptAs;
        private uint _player;
        private float _dpi;
        private int _focused;
        private PlaceCell _under;
        private bool _over;
        private ulong _read, _shownUntil;

        // --- called from outside ----------------------------------------------------------------------------

        /// <summary>Once a frame: puts the bar on the screen when a character comes into the world, and keeps it true.</summary>
        public static void Update()
        {
            // By touch the client has a bar of its own there.
            if (!GamePanel.On || TouchInput.Enabled)
                return;
            PlayerMobile player = Client.Game.UO.World.Player;
            if (_bar is { Gone: false } bar)
            {
                if (player != null && player.Serial == bar._player && Client.Game.DpiScale == bar._dpi)
                {
                    bar.Tend();
                    return;
                }
                bar.Remove();
            }
            // What is on the bar is kept under the character's name, which comes a moment after the character.
            if (player == null || string.IsNullOrWhiteSpace(player.Name) || !UoTheme.Ready || !NetClient.Socket.IsConnected)
                return;
            _bar = new HotbarView { Name = "DssHotbar", _player = player.Serial, _dpi = Client.Game.DpiScale, _keptAs = Remembered.Mine(Kept) };
            _bar._model.Read(Remembered.Get(_bar._keptAs));
            _bar.Build();
            _bar.Tend();
        }

        /// <summary>
        /// Takes a key (<see cref="KeyMap"/>). False when no place of the bar has it: it is empty, or the
        /// player gave the key to something else.
        /// </summary>
        public static bool Take(string key, bool shift, bool echo)
        {
            if (_bar is not { Gone: false } bar)
                return false;
            if (WindowKeys.IsIn(bar) && WindowKeys.Seen && bar.TakeInside(key, echo))
                return true;
            if (HotbarModel.At(key) is not int at || GameKeys.Map.ActionOf(key, shift) != KeyAction.None)
                return false;
            // Shift is what the player runs with, so it fills a place only from a window.
            if (shift && IsInAWindow())
            {
                if (!echo)
                    bar.PutPointedAt(at);
                return true;
            }
            if (bar._model[at].Kind == PlaceKind.Empty)
                return false;
            // A key held down is still the bar's, and does nothing more.
            if (!echo)
                bar.Use(at);
            return true;
        }

        /// <summary>Puts something that is no item in the place of a key, as a page does with what the player picked in it. False when the key has none.</summary>
        public static bool Put(string key, Hand.Thing thing)
        {
            if (_bar is not { Gone: false } bar || HotbarModel.At(key) is not int at)
                return false;
            bar.Give(at, thing);
            return true;
        }

        /// <summary>How far something on the screen has to go up so that the bar does not lie over it, in device pixels.</summary>
        public static float Over(Rect2 area) =>
            _bar is { Gone: false } bar && bar.Bounds.Intersects(area) ? area.End.Y - bar.Bounds.Position.Y : 0f;

        /// <summary>Opens with things made up, for <c>tools/dss_ui</c>.</summary>
        public static ShardPane Sample()
        {
            var bar = new HotbarView { Name = "DssHotbar" };
            bar._model.Sample();
            bar._taken[6] = true;
            bar.Build();
            bar.Fill();
            return bar;
        }

        // --- the pane ------------------------------------------------------------------------------------------

        public override bool Stays => true;

        protected override bool CanMove => false;

        protected override IEnumerable<Control> Controls => _cells;

        public override Control Start => _cells.FirstOrDefault(cell => _model[cell.At].Kind != PlaceKind.Empty) ?? _cells[0];

        /// <summary>Along the bar, and no further than its ends.</summary>
        public override Control Toward(Control from, int dx, int dy) =>
            from is PlaceCell cell ? _cells[Math.Clamp(cell.At + dx, 0, _cells.Count - 1)] : null;

        public override void Stood(Control on)
        {
            if (on is not PlaceCell cell)
                return;
            _focused = cell.At;
            ComeOver(true); // Enter clicks what is on top
        }

        protected override void CloseByPlayer() { }

        protected override void Moved(Compat.Point at) { }

        protected override void Removed() => PlaceMenu.Shut();

        protected override bool RightClicked(Control on)
        {
            if (on is PlaceCell cell)
                Menu(cell.At);
            return true;
        }

        protected override bool Dropped(Control on)
        {
            if (on is not PlaceCell cell)
                return false;
            if (Hand.Carried is not { } thing)
            {
                // The player only shows which item it is: it goes back to where it was.
                PutItem(cell.At, Hand.Item);
                return false;
            }
            if (thing.Kind == Moving)
                Move((int) thing.Id, cell.At);
            else
                Give(cell.At, thing);
            return true;
        }

        private void Build()
        {
            _root = new Control { Theme = Guise.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            for (int at = 0; at < HotbarModel.Count; at++)
            {
                var cell = new PlaceCell(at) { Clicked = Click, Dragged = Drag, LetGo = LetGoOf };
                _cells.Add(cell);
                _root.AddChild(cell);
            }
            HotbarLayout layout = Stand();
            SetOut(layout);
            Show(_root, new Vector2I(HotbarLayout.Wide(layout.Side), HotbarLayout.High(layout.Side)), Staged == null ? new Compat.Point(layout.X, layout.Y)
                : new Compat.Point()); // the made-up screen can be larger than the real one, and nothing is drawn beside that
        }

        /// <summary>Where it stands now: the chat line is higher while a long message is typed on it.</summary>
        private HotbarLayout Stand()
        {
            Vector2 screen = Screen;
            int foot = ChatLine;
            if (Staged == null && UIManager.SystemChat is { IsActive: true } chat)
                foot = Math.Max(foot, chat.TextBoxControl.Height + OverChat);
            return HotbarLayout.For((int) screen.X, (int) screen.Y, OrbHud.ChatIndent(0), foot, ClientToArt);
        }

        private void SetOut(HotbarLayout layout)
        {
            _layout = layout;
            foreach (PlaceCell cell in _cells)
            {
                cell.Position = new Vector2(HotbarLayout.Around + cell.At * (layout.Side + HotbarLayout.Gap), HotbarLayout.Around);
                cell.SetSide(layout.Side);
            }
        }

        // --- keeping it true ---------------------------------------------------------------------------------------

        /// <summary>Every frame, so nothing is made here unless something changed.</summary>
        private void Tend()
        {
            ulong now = Godot.Time.GetTicksMsec();
            ComeOver(Hand.Full || now < _shownUntil || WindowKeys.IsIn(this));
            // A pane is not told that the pointer went away, so its buttons do not know it.
            var under = Hovered as PlaceCell;
            if (under != _under)
            {
                _under?.Light(false);
                under?.Light(true);
                _under = under;
            }
            if (now - _read < ReadEvery)
                return;
            Read(Client.Game.UO.World);
        }

        private void ComeOver(bool over)
        {
            if (over == _over)
                return;
            _over = over;
            if (over)
                Raise();
            else
                Lower();
        }

        private void Read(World world)
        {
            _read = Godot.Time.GetTicksMsec();
            HotbarLayout layout = Stand();
            if (layout != _layout)
            {
                SetOut(layout);
                Resize(new Vector2I(HotbarLayout.Wide(layout.Side), HotbarLayout.High(layout.Side)));
                MoveTo(new Compat.Point(layout.X, layout.Y));
            }

            LookThrough(world);
            bool moved = false;
            for (int at = 0; at < HotbarModel.Count; at++)
            {
                _taken[at] = IsTaken(world, at);
                switch (_model[at].Kind)
                {
                    case PlaceKind.Item when Hand.Item != 0 && Hand.Item == _model[at].Id:
                        break; // on its way from one bag to another
                    case PlaceKind.Item:
                        _model.Found(at, _fits[at] > 0, _sums[at], _whole);
                        if (_fits[at] == 1)
                        {
                            _model.Follow(at, _found[at]);
                            moved = true;
                        }
                        break;
                    case PlaceKind.Skill:
                        _model.Is(at, StateOfSkill(world, _model[at], out _));
                        break;
                    case PlaceKind.Macro:
                        _model.Is(at, StateOfMacro(world.Macros.FindMacro(_model[at].Name)));
                        break;
                }
            }
            if (moved)
                Save();
            Fill();
        }

        private void Fill()
        {
            bool quiet = PlaceMenu.IsOpen;
            foreach (PlaceCell cell in _cells)
                cell.Fill(_model[cell.At], _model.State(cell.At), _model.Amount(cell.At), _taken[cell.At], quiet);
        }

        private void Save()
        {
            if (_keptAs != null)
                Remembered.Set(_keptAs, _model.Write());
        }

        /// <summary>Whether the key of a place does something else: a macro of the player's, or an action they gave it to.</summary>
        private static bool IsTaken(World world, int at)
        {
            if (!GameKeys.On)
                return true;
            string key = HotbarModel.KeyOf(at);
            foreach (KeyMap.Entry entry in KeyMap.Defaults)
            {
                IReadOnlyList<string> keys = GameKeys.Map.KeysOf(entry.Action);
                for (int i = 0; i < keys.Count; i++)
                    if (keys[i] == key)
                        return true;
            }
            return world.Macros.FindMacro(GodotInput.ToKeycode(at == 9 ? Key.Key0 : Key.Key1 + at), false, false, false) != null;
        }

        // --- the character's things ----------------------------------------------------------------------------------

        /// <summary>Goes once through what the character wears and through the bags that were opened.</summary>
        private void LookThrough(World world)
        {
            Array.Clear(_fits);
            Array.Clear(_sums);
            Array.Clear(_found);
            _whole = true;
            bool pack = false;
            for (LinkedObject node = world.Player.Items; node != null; node = node.Next)
            {
                if (node is not Item { IsDestroyed: false } worn || !IsOwn(worn))
                    continue;
                Match(world, worn);
                if (worn.Layer != Layer.Backpack)
                    continue;
                pack = true;
                LookInto(world, worn, 0);
            }
            _whole &= pack;
        }

        private void LookInto(World world, Item bag, int depth)
        {
            if (!bag.Opened)
                _whole = false;
            if (depth >= MaxDepth)
                return;
            for (LinkedObject node = bag.Items; node != null; node = node.Next)
            {
                if (node is not Item { IsDestroyed: false } item)
                    continue;
                Match(world, item);
                if (item.ItemData.IsContainer)
                    LookInto(world, item, depth + 1);
            }
        }

        /// <summary>The bank and a vendor's goods hang on a character too, and are not with it.</summary>
        private static bool IsOwn(Item worn) =>
            worn.Layer is not (Layer.Bank or Layer.ShopBuy or Layer.ShopBuyRestock or Layer.ShopSell or Layer.Hair or Layer.Beard or Layer.Face);

        private void Match(World world, Item item)
        {
            for (int at = 0; at < HotbarModel.Count; at++)
            {
                Place place = _model[at];
                if (place.Kind != PlaceKind.Item || place.Id != item.Serial && place.Graphic != item.Graphic)
                    continue;
                int fits = HotbarModel.Fits(place, item.Serial, item.Graphic, item.Hue, SaidOf(world, item));
                if (fits == 0)
                    continue;
                _sums[at] += Math.Max((ushort) 1, item.Amount);
                if (fits > _fits[at])
                    (_fits[at], _found[at]) = (fits, item.Serial);
            }
        }

        /// <summary>What the shard calls an item, or nothing while it did not say: the client's own name is the same for all that look alike.</summary>
        private static string SaidOf(World world, Item item) =>
            world.OPL.TryGetNameAndData(item.Serial, out string name, out _) && !string.IsNullOrWhiteSpace(name) ? name : item.Name;

        /// <summary>Whether an item is with the character: worn, or in a bag of theirs, however deep.</summary>
        private static bool IsWithThePlayer(World world, uint holder)
        {
            for (int depth = 0; depth <= MaxDepth; depth++)
            {
                if (holder == world.Player.Serial)
                    return true;
                if (!SerialHelper.IsItem(holder) || world.Items.Get(holder) is not { } bag || !IsOwn(bag))
                    return false;
                holder = bag.Container;
            }
            return false;
        }

        // --- a skill, a macro -----------------------------------------------------------------------------------------

        /// <summary>
        /// How it stands with a skill, and its number here. It is told by its name too: the numbers of the
        /// shard's catalog are not those of the classic skills, and one may be on the bar from the other.
        /// </summary>
        private static PlaceState StateOfSkill(World world, Place place, out ushort number)
        {
            number = 0;
            if (SkillSheet.On)
            {
                if (!SkillSheet.Ready)
                    return PlaceState.Unseen;
                if (SkillSheet.Book.Skill((ushort) place.Id) is not { } skill || skill.Name != place.Name || !SkillSheet.Book.CanUse(skill))
                    return PlaceState.Missing;
                number = skill.Id;
                return PlaceState.Ready;
            }
            foreach (Skill classic in world.Player.Skills)
                if (classic is { IsClickable: true } && classic.Name == place.Name)
                {
                    number = (ushort) classic.Index;
                    return PlaceState.Ready;
                }
            return PlaceState.Missing;
        }

        private static PlaceState StateOfMacro(Macro macro) =>
            macro == null ? PlaceState.Missing : Speaks(macro) ? PlaceState.Speaks : PlaceState.Ready;

        /// <summary>
        /// Whether a macro says something to those around. No button of ours speaks for the player
        /// (docs/dss/ui/README.md), so such a macro stays on its own key.
        /// </summary>
        private static bool Speaks(Macro macro)
        {
            for (var step = macro.Items as MacroObject; step != null; step = step.Next as MacroObject)
                if (step.Code is MacroType.Say or MacroType.Emote or MacroType.Whisper or MacroType.Yell or MacroType.RazorMacro)
                    return true;
            return false;
        }

        // --- what the player does -----------------------------------------------------------------------------------------

        private static void Tell(string words) => GameActions.Print(Client.Game.UO.World, words);

        /// <summary>Does what is in a place, once. What cannot be done is said to the player, and not asked of the shard.</summary>
        private void Use(int at)
        {
            World world = Client.Game.UO.World;
            Read(world);
            Place place = _model[at];
            PlaceState state = _model.State(at);
            // An item that was not seen yet is asked for as it was the last time: the shard knows whether it is there.
            if (state != PlaceState.Ready && !(place.Kind == PlaceKind.Item && state == PlaceState.Unseen))
            {
                if (place.Kind != PlaceKind.Empty)
                    Tell($"{place.Name}: {HotbarModel.Why(place, state, 0)}");
                return;
            }
            switch (place.Kind)
            {
                case PlaceKind.Item:
                    GameActions.DoubleClick(world, place.Id);
                    break;
                case PlaceKind.Skill when StateOfSkill(world, place, out ushort number) == PlaceState.Ready:
                    if (SkillSheet.On)
                        SkillSheet.Use(number);
                    else
                        GameActions.UseSkill(number);
                    break;
                case PlaceKind.Macro when world.Macros.FindMacro(place.Name) is { } macro:
                    // As the client's own button for a macro does (MacroButtonGump).
                    world.Macros.SetMacroToExecute(macro.Items as MacroObject);
                    world.Macros.WaitForTargetTimer = 0;
                    world.Macros.Update();
                    break;
            }
        }

        private void Click(PlaceCell cell)
        {
            World world = Client.Game?.UO?.World;
            if (world is not { InGame: true })
                return;
            Place place = _model[cell.At];
            if (place.Kind == PlaceKind.Empty)
                Menu(cell.At);
            // With a target cursor a click points at the item, as it does in the bag.
            else if (place.Kind == PlaceKind.Item && _model.State(cell.At) == PlaceState.Ready && world.TargetManager.IsTargeting)
                world.TargetManager.Target(place.Id);
            else
                Use(cell.At);
        }

        private void Drag(PlaceCell cell) =>
            Hand.Carry(new Hand.Thing(Moving, (uint) cell.At, _model[cell.At].Name, cell.Picture));

        /// <summary>What was in a place is let go: beside the bar it is thrown away. Escape on the way leaves it where it was.</summary>
        private void LetGoOf(PlaceCell cell)
        {
            if (Hand.Carried is { Kind: Moving } thing && thing.Id == cell.At && !Bounds.HasPoint(Pointer))
                Empty(cell.At);
        }

        private void Menu(int at)
        {
            World world = Client.Game?.UO?.World;
            if (world is not { InGame: true })
                return;
            Place place = _model[at];
            List<PlaceMenu.MacroLine> macros = world.Macros.GetAllMacros().Select(macro => new PlaceMenu.MacroLine(macro.Name, Speaks(macro))).ToList();
            Rect2 cell = Where(_cells[at]);
            PlaceMenu.OpenFor(at, place, HotbarModel.Why(place, _model.State(at), _model.Amount(at)), macros,
                new Vector2(cell.GetCenter().X, Bounds.Position.Y) / Math.Max(0.01f, Client.Game.DpiScale),
                () => Use(at), () => Empty(at), name => Give(at, new Hand.Thing(Hand.Macro, 0, name)));
            Fill();
        }

        /// <summary>The keys that work while the keyboard is in the bar itself.</summary>
        private bool TakeInside(string key, bool echo)
        {
            switch (key)
            {
                case "Delete" or "Backspace":
                    if (!echo)
                        Empty(_focused);
                    return true;
                case "Escape":
                    WindowKeys.Leave();
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Whether the keyboard is in a window of ours, or the pointer over one.</summary>
        private static bool IsInAWindow()
        {
            if (PointerIsOver)
                return true;
            foreach (ShardPane pane in Open)
                if (WindowKeys.IsIn(pane))
                    return true;
            return false;
        }

        /// <summary>Puts what the ring of the keyboard or the pointer is on in a place: an item or a skill in any window of ours, or what another place has.</summary>
        private void PutPointedAt(int at)
        {
            if (WindowKeys.IsIn(this))
                Move(_focused, at);
            else if (Hovered is PlaceCell place)
                Move(place.At, at);
            else if (Hovered is ItemCell { Serial: not 0 } cell)
                PutItem(at, cell.Serial);
            else if (Hovered is IHasThing { Thing: { } thing })
                Give(at, thing);
            else
                Tell($"Para pôr algo no lugar {HotbarModel.Cap(at)}, pare em cima de um item ou de uma skill.");
        }

        /// <summary>Puts a skill or a macro in a place, or says why it does not go there.</summary>
        private void Give(int at, Hand.Thing thing)
        {
            World world = Client.Game.UO.World;
            Place place = thing.Kind switch
            {
                Hand.Skill => new Place(PlaceKind.Skill, thing.Id, thing.Name),
                Hand.Macro => new Place(PlaceKind.Macro, 0, thing.Name),
                _ => null,
            };
            switch (place?.Kind)
            {
                case null:
                    Tell($"{thing.Name}: isso não vai para a barra.");
                    return;
                case PlaceKind.Skill when StateOfSkill(world, place, out _) == PlaceState.Missing:
                    Tell($"{thing.Name}: esta skill não se usa por uma tecla, ela vale por si.");
                    return;
                case PlaceKind.Macro when StateOfMacro(world.Macros.FindMacro(place.Name)) == PlaceState.Speaks:
                    Tell($"{thing.Name}: {HotbarModel.Why(place, PlaceState.Speaks, 0)}");
                    return;
            }
            Set(at, place);
        }

        private void PutItem(int at, uint serial)
        {
            World world = Client.Game.UO.World;
            ItemHold held = Client.Game.UO.GameCursor.ItemHold;
            bool holds = held.Enabled && held.Serial == serial;
            Item item = world.Items.Get(serial);
            if (item == null && !holds)
                return;
            if (!IsWithThePlayer(world, holds ? held.Container : item.Container))
            {
                Tell("Só vai para a barra o que está com você: guarde o item na mochila antes.");
                return;
            }
            string said = item == null ? "" : SaidOf(world, item) ?? "";
            string name = item == null ? StringHelper.GetPluralAdjustedString(held.ItemData.Name, held.Amount > 1) : ItemArt.NameOf(item);
            Set(at, holds
                ? new Place(PlaceKind.Item, serial, name, held.Graphic, held.Hue, held.IsPartialHue, held.IsStackable, said, held.DisplayedGraphic)
                : new Place(PlaceKind.Item, serial, name, item.Graphic, item.Hue, item.ItemData.IsPartialHue, item.ItemData.IsStackable, said, item.DisplayedGraphic));
        }

        private void Set(int at, Place place)
        {
            _model.Put(at, place);
            Changed();
        }

        private void Empty(int at)
        {
            _model.Clear(at);
            Changed();
        }

        private void Move(int from, int to)
        {
            if (from == to)
                return;
            _model.Move(from, to);
            Changed();
        }

        /// <summary>Keeps it, and lets the player see it over whatever window is open.</summary>
        private void Changed()
        {
            Save();
            _shownUntil = Godot.Time.GetTicksMsec() + ShownFor;
            Read(Client.Game.UO.World);
        }
    }
}
