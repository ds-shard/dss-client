// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Focus;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.UI.Gumps;
using GUO.Input;
using GUO.Input.Touch;
using GUO.Network;
using GUO.Utility;

namespace GUO.Dss.Ui
{
    /// <summary>A trade between two players: what each offers, who marked it ready, and the player's backpack to offer from.</summary>
    internal static class TradeWindow
    {
        /// <summary>
        /// Opens over a <see cref="TradingGump"/> of the client's. That one stays, out of sight, and so
        /// this says false: the packet handlers and the agent's commands find it, and throwing it away
        /// would cancel the trade (<see cref="TradingGump.Dispose"/>).
        /// </summary>
        public static bool Instead(Gump classic)
        {
            if (classic is not TradingGump trade || Client.Game?.UO?.World is not { InGame: true })
                return false;
            trade.IsVisible = false;
            // The other one may have opened it while the player walks or fights, so the keyboard stays there.
            new TradePane(trade) { Name = "DssTrade" }.Build();
            return false;
        }

        /// <summary>Opens with things made up, for <c>tools/dss_ui</c>.</summary>
        public static ShardPane Sample()
        {
            var pane = new TradePane(null) { Name = "DssTrade" };
            pane.Build();
            return pane;
        }
    }

    internal sealed partial class TradePane : ShardPane
    {
        // As high as a screen of 1080 lines lets it be at a scale of 2, and two whole rows of the backpack.
        private const int Wide = 900, High = 524, Margin = 16, OffersHigh = 214;
        private const double ReadEvery = 0.25;
        private const ulong OpenRetryMs = 2000, OnceMs = 500;
        private const int MaxDepth = 16;

        /// <summary>A side of the trade: its heading, whether it is ready, its gold and its things.</summary>
        private sealed class Side
        {
            public Label Heading, Count, Ready, Money;
            public TextureRect Sign;
            public PanelContainer Sheet;
            public ScrollContainer Scroll;
            public HFlowContainer Grid;
            public VBoxContainer Empty;
            public Label EmptyWhy;
            public readonly List<ItemCell> Cells = new();
        }

        private readonly TradingGump _trade;
        private readonly TradeModel _model = new();
        private readonly Dictionary<uint, ulong> _askedOpen = new();
        private readonly Side _mine = new(), _theirs = new();
        private readonly List<ItemCell> _packCells = new();

        private Label _partner, _packCount, _detail, _waits, _notice, _packEmptyHead;
        private LineEdit _search, _gold, _platinum;
        private Button _cancel, _offerCoins, _up, _act, _split, _look, _answer;
        private HBoxContainer _coins;
        private PanelContainer _packSheet;
        private ScrollContainer _packScroll;
        private HFlowContainer _packGrid, _hints;
        private VBoxContainer _packEmpty;

        private IReadOnlyList<BagItem> _pack = Array.Empty<BagItem>();
        private uint _picked, _lastSerial;
        private ulong _lastAt;
        private double _read;
        private string _hinted;

        public TradePane(TradingGump trade) => _trade = trade;

        // --- what a pane is ---------------------------------------------------------------------------

        protected override IEnumerable<Control> Controls
        {
            get
            {
                if (_answer == null)
                    yield break;
                yield return _cancel;
                yield return _gold;
                yield return _platinum;
                yield return _offerCoins;
                foreach (Side side in new[] { _mine, _theirs })
                {
                    foreach (ItemCell cell in side.Cells)
                        yield return cell;
                    yield return side.Scroll.GetVScrollBar();
                }
                yield return _up;
                yield return _search;
                foreach (ItemCell cell in _packCells)
                    yield return cell;
                yield return _packScroll.GetVScrollBar();
                yield return _look;
                yield return _split;
                yield return _act;
                yield return _answer;
            }
        }

        public override LineEdit Finder => _search;

        public override Control Start => First(_packCells) ?? First(_mine.Cells) ?? (Control) _search;

        public override Control Toward(Control from, int dx, int dy)
        {
            bool foot = from == _look || from == _split || from == _act || from == _answer;
            if (foot && dy > 0 || from == _cancel && dy < 0)
                return from;
            if (foot && dy < 0)
                return AllCells().FirstOrDefault(cell => cell.Visible && cell.Serial == _picked) ?? Start;
            if (from is ItemCell pack && _packCells.Contains(pack) && dy > 0
                && !_packCells.Exists(cell => cell.Visible && cell.GlobalPosition.Y > pack.GlobalPosition.Y + 1))
                return new[] { _act, _look, _answer }.FirstOrDefault(button => button.IsVisibleInTree() && !button.Disabled) ?? from;
            return null;
        }

        public override void Stood(Control on)
        {
            if (on is ItemCell { Serial: not 0 } cell && cell.Serial != _picked)
            {
                _picked = cell.Serial;
                Fill();
            }
        }

        protected override bool RightClicked(Control on)
        {
            if (on is not ItemCell { Serial: not 0 } cell)
                return false;
            _picked = cell.Serial;
            Fill();
            WorldFocus.ActionsOf(cell.Serial, byKey: false);
            return true;
        }

        protected override bool Dropped(Control on)
        {
            if (Hand.Item == 0 || _trade is not { IsDisposed: false })
                return false;
            Vector2 at = Pointer - Bounds.Position;
            if (_packSheet.GetGlobalRect().HasPoint(at))
                return on is ItemCell { Serial: not 0 } cell && _packCells.Contains(cell)
                    ? Hand.Onto(cell.Serial, _model.Pack.CurrentBag)
                    : Hand.Into(_model.Pack.CurrentBag);
            // What is theirs is not to be put into: anywhere else on the window means "I offer this".
            return !_theirs.Sheet.GetGlobalRect().HasPoint(at) && Hand.Into(_trade.ID1);
        }

        protected override void CloseByPlayer()
        {
            if (_model.Pack.Searching)
            {
                _model.Pack.Search = "";
                Fill();
            }
            else
            {
                Remove();
            }
        }

        protected override void Moved(Compat.Point at) { }

        /// <summary>The client's window goes with ours, and tells the shard that the trade is off, as it always does.</summary>
        protected override void Removed()
        {
            if (_trade is { IsDisposed: false })
                _trade.Dispose();
        }

        public override void _Process(double delta)
        {
            base._Process(delta);
            if (Gone)
                return;
            if (_trade is { IsDisposed: true })
            {
                Remove();
                return;
            }
            _read += delta;
            if (_read >= ReadEvery)
                Refresh();
        }

        // --- how it is made ------------------------------------------------------------------------------

        public void Build()
        {
            var card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            VBoxContainer all = Parts.Column(5);

            HBoxContainer head = Parts.Row(8);
            Label title = GameFont.Name("Troca");
            title.AddThemeColorOverride("font_color", UoTheme.Ink);
            title.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            head.AddChild(Padded(title, 0, 8, 0, 0));
            head.AddChild(_partner = Clipped(UoTheme.Ink));
            head.AddChild(_cancel = Parts.Press("Cancelar troca", Remove, 130, danger: true));
            all.AddChild(head);

            HBoxContainer offers = Parts.Row(8);
            offers.CustomMinimumSize = new Vector2(0, OffersHigh);
            offers.AddChild(BuildSide(_mine, "Você oferece", "Clique num item da mochila ou arraste-o para cá."));
            offers.AddChild(BuildSide(_theirs, "", "O que a outra pessoa oferecer aparece aqui."));
            all.AddChild(offers);
            all.AddChild(_packSheet = BuildPack());

            HBoxContainer foot = Parts.Row(8);
            VBoxContainer said = Parts.Column(0);
            said.AddChild(_detail = Clipped(UoTheme.Ink));
            // A line each, so that who is waited for is read whatever else there is to say.
            said.AddChild(_waits = Clipped(UoTheme.Ink));
            said.AddChild(_notice = Clipped(UoTheme.Ink));
            _notice.AddThemeFontOverride("font", GameFont.Bold.Open());
            foot.AddChild(said);
            foot.AddChild(_look = Parts.Press("Olhar dentro", LookInside, 104));
            foot.AddChild(_split = Parts.Press("Dividir", SplitPicked, 72));
            foot.AddChild(_act = Parts.Press("Oferecer", MovePicked, 90));
            foot.AddChild(_answer = Parts.Press("", Answer, 130));
            foreach (Button button in new[] { _look, _split, _act, _answer })
                button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            all.AddChild(foot);

            all.AddChild(_hints = Parts.Grid(12));
            card.AddChild(all);

            Vector2 room = Screen * ClientToArt;
            var size = new Vector2I(Math.Min(Wide, (int) room.X - Margin), Math.Min(High, (int) room.Y - Margin));
            card.Size = size;
            Show(card, size, Centred(size));
            Refresh();
        }

        private PanelContainer BuildSide(Side side, string heading, string why)
        {
            VBoxContainer body = Parts.Column(3);
            HBoxContainer top = Parts.Row(6);
            side.Heading = Parts.Heading(heading);
            side.Heading.ClipText = true;
            side.Heading.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            side.Heading.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(side.Heading);
            // The client's own tick box as a picture: whether they are ready is told by it and by the word.
            side.Sign = new TextureRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore, StretchMode = TextureRect.StretchModeEnum.KeepCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            top.AddChild(side.Sign);
            top.AddChild(side.Ready = Parts.Text(""));
            body.AddChild(top);

            HBoxContainer second = Parts.Row(8);
            second.AddChild(side.Count = Parts.Text("", UoTheme.Muted));
            second.AddChild(side.Money = Clipped(UoTheme.Ink));
            side.Money.HorizontalAlignment = HorizontalAlignment.Right;
            body.AddChild(second);

            if (side == _mine)
            {
                _coins = Parts.Row(4);
                _coins.AddChild(Parts.Text("Ouro"));
                _coins.AddChild(_gold = NumberField());
                _coins.AddChild(Parts.Text("Platina"));
                _coins.AddChild(_platinum = NumberField());
                _coins.AddChild(_offerCoins = Parts.Press("Oferecer", OfferCoins, 80));
                Parts.Tip(_offerCoins, "Oferecer este ouro e esta platina do banco");
                body.AddChild(_coins);
            }

            side.Grid = Parts.Grid(4);
            body.AddChild(side.Scroll = Parts.Scroll(side.Grid));
            side.Empty = Parts.Empty("Nada ainda.", why);
            side.EmptyWhy = (Label) side.Empty.GetChild(1);
            body.AddChild(side.Empty);
            return side.Sheet = Parts.Sheet(Padded(body, 6, 6, 2, 4));
        }

        private PanelContainer BuildPack()
        {
            VBoxContainer body = Parts.Column(3);
            HBoxContainer top = Parts.Row(8);
            top.AddChild(_up = Parts.Press("↑", GoUp, 26));
            Parts.Tip(_up, "Voltar para a bolsa anterior");
            top.AddChild(Padded(Parts.Heading("Mochila"), 0, 4, 0, 0));
            _packCount = Clipped(UoTheme.Muted);
            top.AddChild(_packCount);
            _search = new LineEdit { PlaceholderText = "Procurar...", MaxLength = 40, CustomMinimumSize = new Vector2(230, 0) };
            _search.TextChanged += looked =>
            {
                _model.Pack.Search = looked;
                Fill();
            };
            _search.TextSubmitted += _ =>
            {
                _search.ReleaseFocus();
                WindowKeys.GoSoon(this);
            };
            top.AddChild(_search);
            body.AddChild(top);
            _packGrid = Parts.Grid(4);
            body.AddChild(_packScroll = Parts.Scroll(_packGrid));
            _packEmpty = Parts.Empty("Bolsa vazia.");
            _packEmptyHead = (Label) _packEmpty.GetChild(0);
            body.AddChild(_packEmpty);
            return Parts.Sheet(Padded(body, 6, 6, 2, 4));
        }

        private LineEdit NumberField()
        {
            var field = new LineEdit
            {
                Text = "0", MaxLength = 13, Alignment = HorizontalAlignment.Right,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(70, 0),
            };
            field.TextSubmitted += _ =>
            {
                field.ReleaseFocus();
                OfferCoins();
            };
            return field;
        }

        private static Label Clipped(Color ink)
        {
            Label label = Parts.Text("", ink);
            label.ClipText = true;
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            label.CustomMinimumSize = new Vector2(40, 0);
            return label;
        }

        private static MarginContainer Padded(Control held, int left, int right, int top, int bottom)
        {
            var pad = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = held.SizeFlagsHorizontal, SizeFlagsVertical = held.SizeFlagsVertical,
            };
            pad.AddThemeConstantOverride("margin_left", left);
            pad.AddThemeConstantOverride("margin_right", right);
            pad.AddThemeConstantOverride("margin_top", top);
            pad.AddThemeConstantOverride("margin_bottom", bottom);
            pad.AddChild(held);
            return pad;
        }

        // --- what is on it ------------------------------------------------------------------------------------

        private static ulong Ticks => Godot.Time.GetTicksMsec();

        private void Refresh()
        {
            _read = 0;
            if (_trade == null)
                _model.Sample();
            else if (!_trade.IsDisposed)
                ReadTrade();
            Fill();
        }

        private void ReadTrade()
        {
            World world = _trade.World;
            _model.Partner = _trade.Name?.Trim() ?? "";
            _model.CoinsPossible = Client.Game.UO.Version >= ClientVersion.CV_704565; // as TradingGump has it
            _model.Read(new TradeState(ReadBox(world, _trade.ID1), ReadBox(world, _trade.ID2), _trade.ImAccepting, _trade.HeIsAccepting,
                new BankCoins(_trade.Gold, _trade.Platinum), new BankCoins(_trade.HisGold, _trade.HisPlatinum)), Ticks);
            ReadPack(world);
        }

        private static List<TradeItem> ReadBox(World world, uint box)
        {
            var items = new List<TradeItem>();
            foreach (Item item in Held(world.Items.Get(box)))
            {
                // Asks the shard for its words, so that a look at the offer tells more than its picture.
                world.OPL.Contains(item.Serial);
                world.OPL.TryGetNameAndData(item.Serial, out _, out string data);
                items.Add(new TradeItem(ItemArt.LookOf(item), item.ItemData.IsContainer, item.ItemData.IsStackable, data?.Trim() ?? ""));
            }
            return items;
        }

        private void ReadPack(World world)
        {
            Item pack = world.Player?.FindItemByLayer(Layer.Backpack);
            if (pack is not { IsDestroyed: false })
            {
                _model.Pack.Reset(0, "Mochila", false, 0, 0, 0, 0, "");
                return;
            }
            if (!pack.Opened)
            {
                ContainerWindow.ExpectQuiet(pack.Serial); // the panel's bag page stays shut
                AskOpen(world, pack.Serial);
            }
            _model.Pack.Reset(pack.Serial, "Mochila", pack.Opened, world.Player.Weight, world.Player.WeightMax, world.Player.Gold, Hand.Item, "");
            var queue = new Queue<(Item Bag, int Depth)>();
            queue.Enqueue((pack, 0));
            while (queue.TryDequeue(out (Item Bag, int Depth) at))
                foreach (Item item in Held(at.Bag))
                {
                    if (at.Bag.Serial == _model.Pack.OpenBag || at.Bag == pack)
                        world.OPL.Contains(item.Serial);
                    world.OPL.TryGetNameAndData(item.Serial, out _, out string data);
                    bool bag = item.ItemData.IsContainer;
                    _model.Pack.All.Add(new BagItem(ItemArt.LookOf(item), at.Bag.Serial, bag, item.ItemData.IsStackable,
                        bag ? Held(item).Count() : 0, item.Opened, data?.Trim() ?? ""));
                    if (bag && at.Depth + 1 < MaxDepth)
                        queue.Enqueue((item, at.Depth + 1));
                }
            uint open = _model.Pack.CurrentBag;
            if (open != pack.Serial && world.Items.Get(open) is { IsDestroyed: false, Opened: false })
                AskOpen(world, open);
        }

        private static IEnumerable<Item> Held(Item box)
        {
            for (LinkedObject node = box?.Items; node != null; node = node.Next)
                if (node is Item { IsDestroyed: false, Amount: > 0 } item)
                    yield return item;
        }

        /// <summary>Asks the shard for what is in a bag. It is asked again when no answer comes, and not each time we look.</summary>
        private void AskOpen(World world, uint bag)
        {
            if (_askedOpen.TryGetValue(bag, out ulong asked) && Ticks - asked < OpenRetryMs)
                return;
            _askedOpen[bag] = Ticks;
            GameActions.DoubleClick(world, bag);
        }

        private void Fill()
        {
            if (_answer == null)
                return;
            TradeState now = _model.Now;
            Say(_partner, _model.Partner.Length == 0 ? "" : $"com {_model.Partner}");
            Say(_theirs.Heading, _model.TheirHeading);
            FillSide(_mine, now.Mine, now.MineReady);
            FillSide(_theirs, now.Theirs, now.TheirsReady);

            _coins.Visible = _model.ShowsCoins;
            Say(_mine.Money, !_model.ShowsCoins ? "" : _model.Asked.None ? $"No banco: {now.Balance}" : $"Pedido: {_model.Asked}");
            Say(_theirs.Money, !_model.ShowsCoins ? "" : $"Do banco: {now.TheirCoins}");
            Parts.Tip(_mine.Money, _model.ShowsCoins ? $"No banco: {now.Balance}" : "");

            _pack = _model.Pack.Visible();
            _up.Visible = _model.Pack.CanGoUp;
            Say(_packCount, _model.Pack.SummaryText(_pack.Count, _model.Pack.ScopeCount()));
            if (_search.Text != _model.Pack.Search)
                _search.Text = _model.Pack.Search;
            _packScroll.Visible = _pack.Count > 0;
            _packEmpty.Visible = _pack.Count == 0;
            Say(_packEmptyHead, _model.Pack.Searching ? "Nenhum item encontrado." : _model.Pack.CurrentOpened ? "Bolsa vazia." : "Abrindo...");
            Parts.Fill(_packGrid, _packCells, _pack, () => Cell(PackPressed), (cell, item) => cell.Fill(item.Look, item.Look.Serial == _picked));

            FillFoot();
            FillHints();
        }

        private void FillSide(Side side, IReadOnlyList<TradeItem> items, bool ready)
        {
            Say(side.Ready, TradeModel.ReadyText(ready));
            Texture2D sign = UoTheme.Theme.GetIcon(ready ? "checked" : "unchecked", "CheckBox");
            if (side.Sign.Texture != sign)
                side.Sign.Texture = sign;
            // An empty side says so in its middle already.
            Say(side.Count, items.Count == 0 ? "" : TradeModel.CountText(items));
            side.Scroll.Visible = items.Count > 0;
            side.Empty.Visible = items.Count == 0;
            Parts.Fill(side.Grid, side.Cells, items, () => Cell(side == _mine ? MinePressed : TheirsPressed, side == _theirs),
                (cell, item) => cell.Fill(item.Look, item.Look.Serial == _picked));
        }

        /// <summary>What the player stands on, and what can be done with it.</summary>
        private void FillFoot()
        {
            BagItem? pack = PickedInPack();
            TradeItem? mine = PickedOf(_model.Now.Mine), theirs = PickedOf(_model.Now.Theirs);
            string where = pack != null ? "Na mochila" : mine != null ? "Você oferece" : theirs != null ? "Oferecem a você" : "";
            ItemLook look = pack?.Look ?? mine?.Look ?? theirs?.Look ?? default;
            string details = (pack?.Details ?? mine?.Details ?? theirs?.Details ?? "").Replace("\n", " · ");
            string name = string.IsNullOrWhiteSpace(look.Name) ? "Item" : look.Name;
            string many = look.Amount > 1 ? $" ({Words.Number(look.Amount)})" : "";
            Say(_detail, where.Length == 0 ? "" : $"{where}: {name}{many}{(details.Length > 0 ? $" · {details}" : "")}");
            Say(_waits, _model.Waits());
            Say(_notice, _model.Notice);

            bool container = pack?.IsContainer ?? mine?.IsContainer ?? theirs?.IsContainer ?? false;
            _look.Visible = container;
            _split.Visible = pack is { } pile && BagModel.CanSplit(pile);
            _act.Visible = pack != null || mine != null;
            Say(_act, mine != null ? "Retirar" : "Oferecer");
            Say(_answer, _model.AnswerText);
            _answer.Disabled = !_model.CanAnswer(Ticks);
        }

        private void FillHints()
        {
            var hints = new[]
            {
                ("Clique/Enter", "Oferecer ou retirar"), ("Shift+Clique", "Oferecer só uma parte"),
                ("Esc", _model.Pack.Searching ? "Limpar busca" : "Cancelar a troca"),
            };
            string all = string.Join('\n', hints);
            if (all == _hinted)
                return;
            _hinted = all;
            Parts.Clear(_hints);
            foreach ((string key, string does) in hints)
                _hints.AddChild(Parts.Hint(key, does));
        }

        private static void Say(Label label, string text)
        {
            if (label.Text != text)
                label.Text = text;
        }

        private static void Say(Button button, string text)
        {
            if (button.Text != text)
                button.Text = text;
        }

        private static ItemCell First(List<ItemCell> cells) => cells.Find(cell => cell.IsVisibleInTree());

        private IEnumerable<ItemCell> AllCells() => _packCells.Concat(_mine.Cells).Concat(_theirs.Cells);

        private BagItem? PickedInPack()
        {
            foreach (BagItem item in _pack)
                if (item.Look.Serial == _picked && _picked != 0)
                    return item;
            return null;
        }

        private TradeItem? PickedOf(IReadOnlyList<TradeItem> items)
        {
            foreach (TradeItem item in items)
                if (item.Look.Serial == _picked && _picked != 0)
                    return item;
            return null;
        }

        // --- what the player does ------------------------------------------------------------------------------

        private ItemCell Cell(Action<uint> pressed, bool theirs = false)
        {
            var cell = new ItemCell();
            cell.Clicked = c => Press(c.Serial, pressed);
            cell.Used = c => Press(c.Serial, pressed);
            if (theirs)
                cell.Dragged = _ => { }; // what is theirs cannot be taken
            return cell;
        }

        /// <summary>Enter on a cell is two clicks, and a hasty hand makes two as well: it is done once.</summary>
        private void Press(uint serial, Action<uint> pressed)
        {
            if (serial == 0 || serial == _lastSerial && Ticks - _lastAt < OnceMs)
                return;
            (_lastSerial, _lastAt, _picked) = (serial, Ticks, serial);
            if (_trade?.World is { InGame: true } world && world.TargetManager.IsTargeting)
                world.TargetManager.Target(serial);
            else
                pressed(serial);
            Fill();
        }

        private void PackPressed(uint serial)
        {
            if (PickedInPack() is not { } item)
                return;
            if (item.IsContainer)
                LookInside();
            else if (Keyboard.Shift && BagModel.CanSplit(item))
                SplitPicked();
            else
                MovePicked();
        }

        private void MinePressed(uint serial) => MovePicked();

        /// <summary>What is theirs is only looked at: it stands below what it is.</summary>
        private void TheirsPressed(uint serial) { }

        private void MovePicked()
        {
            if (_trade == null)
                return;
            if (PickedInPack() is { } offered)
                Move(offered.Look.Serial, offered.Look.Amount, _trade.ID1);
            else if (PickedOf(_model.Now.Mine) is { } back)
                Move(back.Look.Serial, back.Look.Amount, _model.Pack.Root);
        }

        private void SplitPicked()
        {
            if (_trade == null || PickedInPack() is not { } item || !BagModel.CanSplit(item))
                return;
            bool byKey = WindowKeys.Pressing;
            AmountPane pane = AmountPane.Ask($"Oferecer {item.Look.Name}", item.Look.Amount, amount =>
            {
                if (!Gone)
                    Move(item.Look.Serial, amount, _trade.ID1);
            }, does: "Oferecer");
            if (byKey)
                WindowKeys.GoSoon(pane);
        }

        /// <summary>Asks the shard to put a thing somewhere else. It is shown there when the shard has done it.</summary>
        private void Move(uint serial, int amount, uint into)
        {
            if (_trade.IsDisposed || into == 0 || Hand.Full)
                return;
            if (GameActions.PickUp(_trade.World, serial, 0, 0, amount))
                GameActions.DropItem(serial, 0xFFFF, 0xFFFF, 0, into);
        }

        /// <summary>A bag of the backpack opens in its place here; one that is offered the shard opens for both.</summary>
        private void LookInside()
        {
            if (PickedInPack() is { IsContainer: true } bag)
            {
                _model.Pack.Open(bag.Look.Serial);
                if (_trade != null && !bag.Opened)
                    AskOpen(_trade.World, bag.Look.Serial);
                Fill();
            }
            else if (_trade != null && (PickedOf(_model.Now.Mine) ?? PickedOf(_model.Now.Theirs)) is { IsContainer: true } offered)
            {
                GameActions.DoubleClick(_trade.World, offered.Look.Serial);
            }
        }

        private void GoUp()
        {
            if (_model.Pack.GoUp())
                Fill();
        }

        private void OfferCoins()
        {
            if (_trade is not { IsDisposed: false } || !_model.ShowsCoins)
                return;
            BankCoins offer = _model.Affordable(TradeModel.Typed(_gold.Text), TradeModel.Typed(_platinum.Text));
            _gold.Text = Words.Number(offer.Gold);
            _platinum.Text = Words.Number(offer.Platinum);
            if (offer == _model.Asked)
                return;
            _model.Asked = offer;
            NetClient.Socket.Send_TradeUpdateGold(_trade.ID1, offer.Gold, offer.Platinum);
            Fill();
        }

        /// <summary>Says "ready", or takes it back. What was read last is looked at again first: the offer may have changed since.</summary>
        private void Answer()
        {
            if (_trade is not { IsDisposed: false })
                return;
            ReadTrade();
            if (_model.CanAnswer(Ticks))
                GameActions.AcceptTrade(_trade.ID1, _model.Answer());
            Fill();
        }
    }
}
