// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Focus;
using GUO.Dss.Keys;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.UI.Gumps;
using GUO.Input;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// The character's backpack and the bags inside it: the classic backpack opened wide, with like things
    /// together in it, and a scroll beside it with what there is to know of the one that was picked. It takes
    /// the place of the classic backpack and nested bag gumps.
    /// </summary>
    internal sealed class BagPage : PanelPage
    {
        private const string OrderKept = "bolsa.arrumacao";
        private const int MaxDepth = 16;
        private const ulong OpenRetryMs = 2000;

        private readonly BagModel _model = new();
        private readonly List<Button> _crumbs = new();
        private readonly Dictionary<Button, uint> _crumbSerials = new();
        private readonly Dictionary<uint, ulong> _askedOpen = new();

        private Vessel _bag;
        private Label _bagName;
        private ItemShelf _shelf;
        private VBoxContainer _emptyBox;
        private Label _emptyHead, _emptyWhy;

        private LineEdit _search;
        private Button _orderBtn;
        private HFlowContainer _crumbsRow;
        private Label _countLabel, _heldLabel;
        private HBoxContainer _handBar;
        private Button _dropHereBtn, _putBackBtn;
        private ScrollContainer _detailScroll;
        private ItemCard _card, _wornCard;
        private Control _worn;
        private GridContainer _itemBar;
        private Button _useBtn, _actionsBtn, _splitBtn, _takeBtn;

        private IReadOnlyList<BagItem> _visible = Array.Empty<BagItem>();
        private string _trailKey;
        private Control _focused;

        public BagPage() : base(PageId.Bag)
        {
            _model.Order = BagModel.ParseOrder(Remembered.Get(OrderKept));
        }

        public override bool Takes(Gump classic)
        {
            if (classic is not (ContainerGump or GridContainerGump))
                return false;
            World world = Client.Game?.UO?.World;
            if (world?.Player?.FindItemByLayer(Layer.Backpack) is not { } pack)
                return false;
            if (!InPack(world, classic.LocalSerial, pack.Serial))
                return false;
            if (classic.LocalSerial != pack.Serial)
                _model.OpenBag = classic.LocalSerial;
            return true;
        }

        public override void OpenClassic(World world) => GameActions.OpenBackpack(world);

        public override LineEdit Search => _search;

        public override int SheetWidth => 290;

        public override IEnumerable<Control> Controls => new Control[] { _search, _orderBtn }.Concat(_crumbs).Concat(_shelf?.Cells ?? Enumerable.Empty<ItemCell>())
            .Concat(new Control[] { _shelf?.GetVScrollBar(), _detailScroll?.GetVScrollBar(), _useBtn, _actionsBtn, _splitBtn, _takeBtn, _dropHereBtn, _putBackBtn })
            .Where(control => control != null);

        public override Control Start => _shelf.Of(_model.Selected) ?? _shelf.Cells.FirstOrDefault()
            ?? (Control) _crumbs.FirstOrDefault(button => !button.Disabled) ?? _search;

        public override Control Toward(Control from, int dx, int dy)
        {
            // From the scroll back to the thing it tells of.
            if (dx < 0 && (from == _useBtn || from == _splitBtn))
                return _shelf.Of(_model.Selected);
            // From the last cell of a line to what can be done with it.
            if (dx > 0 && from is ItemCell cell && _useBtn.IsVisibleInTree() && !_useBtn.Disabled)
            {
                Rect2 at = cell.GetGlobalRect();
                bool last = !_shelf.Cells.Any(other => other.GetGlobalRect() is var place && place.Position.X > at.Position.X && place.Position.Y < at.End.Y && place.End.Y > at.Position.Y);
                return last ? _useBtn : null;
            }
            return null;
        }

        public override void Stood(Control on)
        {
            _focused = on;
            if (on is ItemCell { Serial: not 0 } cell && _model.Selected != cell.Serial)
            {
                _model.Selected = cell.Serial;
                FillCells();
                FillDetail();
            }
        }

        public override IEnumerable<(string Key, string Does)> Hints
        {
            get
            {
                if (Hand.Item != 0)
                {
                    yield return ("Enter", "Soltar");
                    yield return ("Esc", "Devolver");
                    yield break;
                }
                BagItem? picked = _model.Picked(_visible);
                yield return ("Enter", picked is { IsContainer: true } ? "Abrir" : "Usar");
                yield return ("F", "Ações");
                if (picked is { } item && BagModel.CanSplit(item))
                    yield return ("Shift+Enter", "Dividir");
                if (_model.CanGoUp)
                    yield return (KeyMap.Shown("Backspace"), "Subir");
            }
        }

        public override Control Beside(Vector2 room, int scale)
        {
            _bag = new Vessel(VesselKind.Pack, (Vector2I) room);
            _bag.Lid.AddChild(_bagName = Vessel.Written("", GameFont.Title, 20, UoTheme.Cream));
            _bagName.HorizontalAlignment = HorizontalAlignment.Center;
            _bag.Inside.AddChild(_shelf = new ItemShelf(UoTheme.Gold, MakeCell));
            _bag.Inside.AddChild(_emptyBox = Parts.Empty("Bolsa vazia.", "Arraste itens para cá para guardar."));
            _emptyHead = (Label) _emptyBox.GetChild(0);
            _emptyWhy = (Label) _emptyBox.GetChild(1);
            _emptyHead.AddThemeColorOverride("font_color", UoTheme.Gold);
            _emptyWhy.AddThemeColorOverride("font_color", UoTheme.Cream);
            return _bag;
        }

        public override Control Build()
        {
            _crumbs.Clear();
            _crumbSerials.Clear();
            _trailKey = null;
            _focused = null;

            VBoxContainer page = Parts.Column(8);
            page.AddChild(_search = Parts.Search(_model.Search, OnSearch));

            HBoxContainer order = Parts.Row(6);
            _countLabel = Parts.Text("", UoTheme.Muted);
            _countLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _orderBtn = Parts.Press("", CycleOrder);
            Parts.Tip(_orderBtn, "Mudar a ordem em que a bolsa aparece. Nada sai do lugar.");
            order.AddChild(_countLabel);
            order.AddChild(_orderBtn);
            page.AddChild(order);

            page.AddChild(_crumbsRow = Parts.Grid(4));

            VBoxContainer told = Parts.Column(14);
            told.AddChild(_card = new ItemCard(columns: 1));
            VBoxContainer worn = Parts.Column(4);
            worn.AddChild(Parts.Heading("No corpo agora"));
            worn.AddChild(_wornCard = new ItemCard(small: true, columns: 1));
            told.AddChild(_worn = worn);
            var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            pad.AddThemeConstantOverride("margin_right", 8);
            pad.AddChild(told);
            page.AddChild(_detailScroll = Parts.Scroll(pad));

            // What can be done with what is picked; with something in the hand, what can be done with that.
            page.AddChild(_itemBar = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            _useBtn = Act(_itemBar, "Usar", UseSelected);
            _actionsBtn = Act(_itemBar, "Ações", ActionsSelected);
            _splitBtn = Act(_itemBar, "Dividir", SplitSelected);
            _takeBtn = Act(_itemBar, "Segurar", TakeSelected);
            page.AddChild(_heldLabel = Parts.Prose(""));
            page.AddChild(_handBar = Parts.Row(4));
            _dropHereBtn = Act(_handBar, "Soltar aqui", DropHere);
            _putBackBtn = Act(_handBar, "Devolver", PutHeldBack);
            return page;
        }

        private static Button Act(Container bar, string text, Action does)
        {
            Button button = Parts.Press(text, does);
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            bar.AddChild(button);
            return button;
        }

        public override void Read(World world)
        {
            Item pack = world.Player?.FindItemByLayer(Layer.Backpack);
            if (pack == null || pack.IsDestroyed)
            {
                _model.Reset(0, "Mochila", false, 0, 0, 0, 0, "");
                return;
            }

            if (!pack.Opened)
                AskOpen(world, pack.Serial);

            string heldName = Hand.Item != 0 ? Hand.Look.Name : "";
            _model.Reset(pack.Serial, "Mochila", pack.Opened, world.Player.Weight, world.Player.WeightMax, world.Player.Gold, Hand.Item, heldName);

            uint currentBag = _model.OpenBag != 0 ? _model.OpenBag : pack.Serial;
            var visited = new HashSet<uint> { pack.Serial };
            var queue = new Queue<(Item Container, string Name, int Depth)>();
            queue.Enqueue((pack, "Mochila", 0));

            while (queue.Count > 0)
            {
                (Item container, string containerName, int depth) = queue.Dequeue();
                bool requestOpl = container.Serial == currentBag || _model.Searching;

                for (LinkedObject node = container.Items; node != null; node = node.Next)
                {
                    if (node is not Item item || item.IsDestroyed || !Shows(item))
                        continue;
                    if (requestOpl)
                        world.OPL.Contains(item.Serial);

                    world.OPL.TryGetNameAndData(item.Serial, out _, out string data);
                    ItemLook look = ItemArt.LookOf(item);
                    bool isContainer = item.ItemData.IsContainer;
                    int children = isContainer ? CountChildren(item) : 0;

                    _model.All.Add(new BagItem(
                        look,
                        container.Serial,
                        isContainer,
                        item.ItemData.IsStackable,
                        children,
                        item.Opened,
                        data?.Trim() ?? "",
                        containerName,
                        ItemArt.KindOf(item)));

                    if (isContainer && depth + 1 < MaxDepth && visited.Add(item.Serial))
                        queue.Enqueue((item, string.IsNullOrWhiteSpace(look.Name) ? "Bolsa" : look.Name, depth + 1));
                }
            }

            uint viewed = _model.CurrentBag;
            if (viewed != pack.Serial && world.Items.Get(viewed) is { IsDestroyed: false, Opened: false } nested)
                AskOpen(world, nested.Serial);
        }

        public override void Sample()
        {
            _model.Sample();
        }

        public override void Fill()
        {
            if (_orderBtn == null)
                return;

            string orderLabel = $"Ordem: {BagModel.OrderName(_model.Order)}";
            if (_orderBtn.Text != orderLabel)
                _orderBtn.Text = orderLabel;

            if (_search.Text != _model.Search)
                _search.Text = _model.Search;

            _visible = _model.Visible();
            int total = _model.ScopeCount();

            FillCrumbs();

            _bagName.Text = _model.Trail() is { Count: > 0 } trail ? trail[^1].Name : "";
            _bag.Say(_model.GoldText(), _model.WeightText(), _model.Overweight);

            bool holding = _model.Held != 0;
            _handBar.Visible = _heldLabel.Visible = holding;
            _itemBar.Visible = !holding;
            if (holding)
                _heldLabel.Text = string.IsNullOrWhiteSpace(_model.HeldName) ? "Na mão: um item." : $"Na mão: {_model.HeldName}.";

            string summary = _model.SummaryText(_visible.Count, total);
            if (_countLabel.Text != summary)
                _countLabel.Text = summary;

            bool empty = _visible.Count == 0;
            _shelf.Visible = !empty;
            _emptyBox.Visible = empty;
            if (empty)
            {
                if (_model.Searching)
                {
                    _emptyHead.Text = "Nenhum item encontrado.";
                    _emptyWhy.Text = "Limpe a busca para ver toda a bolsa.";
                }
                else if (_model.Root != 0 && !_model.CurrentOpened)
                {
                    _emptyHead.Text = "Abrindo a bolsa...";
                    _emptyWhy.Text = "Aguardando o conteúdo chegar.";
                }
                else
                {
                    _emptyHead.Text = "Bolsa vazia.";
                    _emptyWhy.Text = "Arraste itens para cá para guardar.";
                }
            }

            FillCells();
            FillDetail();
        }

        private void FillCrumbs()
        {
            IReadOnlyList<BagCrumb> trail = _model.Trail();
            _crumbsRow.Visible = trail.Count > 1;
            string key = string.Join('|', trail.Select(c => $"{c.Serial}:{c.Name}"));
            if (key == _trailKey)
                return;
            _trailKey = key;

            Parts.Clear(_crumbsRow);
            _crumbs.Clear();
            _crumbSerials.Clear();

            for (int i = 0; i < trail.Count; i++)
            {
                BagCrumb crumb = trail[i];
                bool current = i == trail.Count - 1;
                uint serial = crumb.Serial;
                Button button = Parts.Press(crumb.Name, () => GoToBag(serial));
                button.Disabled = current;
                if (current)
                    Guise.Opened(button);
                else
                    Parts.Tip(button, $"Abrir {crumb.Name} (ou solte um item aqui)");
                _crumbs.Add(button);
                _crumbSerials[button] = serial;
                _crumbsRow.AddChild(button);
            }
        }

        private void FillCells() => _shelf.Fill(_model.Groups(_visible), _model.Selected, _model.Held);

        private ItemCell MakeCell() => new() { Ground = Vessel.Bed, Clicked = OnCellClicked, Used = OnCellUsed, Dragged = OnCellDragged };

        private void FillDetail()
        {
            BagItem? picked = _model.Picked(_visible);
            _useBtn.Disabled = _actionsBtn.Disabled = picked == null;
            _splitBtn.Disabled = picked is not { } pile || !BagModel.CanSplit(pile);
            _takeBtn.Disabled = picked == null || Hand.Full;
            if (Client.Game?.UO?.World is { InGame: true, Player: { } player } world)
                _model.Worn = InPlaceOf(player, world.Items.Get(_model.Selected));
            _worn.Visible = picked != null && _model.Worn.Name.Length > 0;
            if (picked is not { } item)
            {
                _card.Fill("Nada escolhido", "", "", "Escolha um item da bolsa para ver o que ele é.");
                return;
            }
            _card.Fill(string.IsNullOrWhiteSpace(item.Look.Name) ? "Item" : item.Look.Name, _model.KindText(item), item.Details, "Sem outras informações.");
            if (_worn.Visible)
                _wornCard.Fill(_model.Worn.Name, "", _model.Worn.Details, "Sem outras informações.");

            string primary = item.IsContainer ? "Abrir" : "Usar";
            if (_useBtn.Text != primary)
                _useBtn.Text = primary;
        }

        /// <summary>What the person has on where an item would go, to be read beside it.</summary>
        private static (string Name, string Details) InPlaceOf(PlayerMobile player, Item item)
        {
            if (item is not { IsDestroyed: false } || !item.ItemData.IsWearable && !item.ItemData.IsWeapon
                || (Layer) item.ItemData.Layer is Layer.Invalid or Layer.Backpack
                || player.FindItemByLayer((Layer) item.ItemData.Layer) is not { IsDestroyed: false } worn)
                return ("", "");
            World world = Client.Game.UO.World;
            world.OPL.Contains(worn.Serial);
            world.OPL.TryGetNameAndData(worn.Serial, out _, out string data);
            return (ItemArt.NameOf(worn), data ?? "");
        }

        // --- player actions --------------------------------------------------------------------------

        private void OnSearch(string text)
        {
            _model.Search = text ?? "";
            Fill();
        }

        private void CycleOrder()
        {
            _model.Order = BagModel.NextOrder(_model.Order);
            Remembered.Set(OrderKept, _model.Order.ToString());
            Fill();
        }

        private void GoToBag(uint serial)
        {
            if (!_model.Open(serial))
                return;
            _model.Search = "";
            if (_search != null)
                _search.Text = "";
            Fill();
        }

        private void OnCellClicked(ItemCell cell)
        {
            if (cell.Serial == 0)
                return;
            World world = Client.Game?.UO?.World;
            if (world is { InGame: true } && world.TargetManager.IsTargeting)
            {
                world.TargetManager.Target(cell.Serial);
                return;
            }
            _model.Selected = cell.Serial;
            FillCells();
            FillDetail();
        }

        private void OnCellUsed(ItemCell cell)
        {
            if (cell.Serial == 0)
                return;
            _model.Selected = cell.Serial;
            if (_model.Picked(_visible) is { } item)
                Activate(item);
        }

        private void OnCellDragged(ItemCell cell)
        {
            if (cell.Serial == 0)
                return;
            _model.Selected = cell.Serial;
            if (Keyboard.Shift && _model.Picked(_visible) is { } item && BagModel.CanSplit(item))
            {
                AskSplit(item, byKey: false);
                return;
            }
            if (Hand.Take(cell.Serial))
            {
                _model.Held = Hand.Item;
                _model.HeldName = Hand.Look.Name;
                Fill();
            }
        }

        private void UseSelected()
        {
            if (_model.Picked(_visible) is { } item)
                Activate(item);
        }

        private void Activate(BagItem item)
        {
            if (item.IsContainer)
            {
                if (_model.Open(item.Look.Serial))
                {
                    _model.Search = "";
                    if (_search != null)
                        _search.Text = "";
                    if (Client.Game?.UO?.World is { InGame: true } world && !item.Opened)
                        AskOpen(world, item.Look.Serial);
                    Fill();
                    GamePanel.ToThePage();
                }
                return;
            }

            World current = Client.Game?.UO?.World;
            if (current is not { InGame: true })
                return;
            if (current.TargetManager.IsTargeting)
                current.TargetManager.Target(item.Look.Serial);
            else
                GameActions.DoubleClick(current, item.Look.Serial);
        }

        private void ActionsSelected()
        {
            if (_model.Picked(_visible) is { } item)
                WorldFocus.ActionsOf(item.Look.Serial, byKey: WindowKeys.Pressing);
        }

        private void SplitSelected()
        {
            if (_model.Picked(_visible) is { } item && BagModel.CanSplit(item))
                AskSplit(item, byKey: WindowKeys.Pressing);
        }

        private void TakeSelected()
        {
            if (_model.Picked(_visible) is not { } item || Hand.Full)
                return;
            if (Hand.Take(item.Look.Serial))
            {
                _model.Held = Hand.Item;
                _model.HeldName = Hand.Look.Name;
                Fill();
            }
        }

        private void AskSplit(BagItem item, bool byKey)
        {
            string title = string.IsNullOrWhiteSpace(item.Look.Name) ? "Dividir pilha" : $"Dividir {item.Look.Name}";
            uint serial = item.Look.Serial;
            AmountPane pane = AmountPane.Ask(title, item.Look.Amount, taken =>
            {
                if (Hand.Take(serial, taken))
                {
                    _model.Held = Hand.Item;
                    _model.HeldName = Hand.Look.Name;
                    Fill();
                }
            });
            if (byKey)
                WindowKeys.GoSoon(pane);
        }

        private void DropHere()
        {
            if (Hand.Item == 0 || _model.CurrentBag == 0)
                return;
            if (Hand.Into(_model.CurrentBag))
            {
                _model.Held = 0;
                _model.HeldName = "";
                Fill();
            }
        }

        private void PutHeldBack()
        {
            if (!Hand.Full)
                return;
            Hand.PutBack();
            Hand.Empty();
            _model.Held = 0;
            _model.HeldName = "";
            Fill();
        }

        public override bool Back()
        {
            if (Hand.Full)
            {
                PutHeldBack();
                return true;
            }
            if (_model.Searching)
            {
                _model.Search = "";
                if (_search != null)
                    _search.Text = "";
                Fill();
                return true;
            }
            if (_model.GoUp())
            {
                Fill();
                GamePanel.ToThePage();
                return true;
            }
            return false;
        }

        public override bool RightClicked(Control on)
        {
            if (on is ItemCell { Serial: not 0 } cell)
            {
                _model.Selected = cell.Serial;
                FillCells();
                FillDetail();
                WorldFocus.ActionsOf(cell.Serial, byKey: false);
                return true;
            }
            return false;
        }

        public override bool Dropped(Control on)
        {
            if (Hand.Item == 0 || _model.CurrentBag == 0)
                return false;
            if (on == _putBackBtn)
                return false;

            bool placed;
            if (on == _dropHereBtn)
                placed = Hand.Into(_model.CurrentBag);
            else if (on is Button crumb && _crumbSerials.TryGetValue(crumb, out uint ancestor))
                placed = Hand.Into(ancestor);
            else if (on is ItemCell { Serial: not 0 } cell)
                placed = Hand.Onto(cell.Serial, _model.CurrentBag);
            else
                placed = Hand.Into(_model.CurrentBag);

            if (placed)
            {
                _model.Held = 0;
                _model.HeldName = "";
                Fill();
            }
            return placed;
        }

        public override bool Key(string key, bool shift, bool echo)
        {
            if (echo)
                return false;
            if (key == "Backspace" && _model.CanGoUp)
            {
                _model.GoUp();
                Fill();
                GamePanel.ToThePage();
                return true;
            }
            if (key is "Enter" or "KpEnter")
            {
                if (Hand.Item != 0)
                {
                    if (!Dropped(_focused))
                        PutHeldBack();
                    return true;
                }
                if (shift && _model.Picked(_visible) is { } item && BagModel.CanSplit(item))
                {
                    AskSplit(item, byKey: true);
                    return true;
                }
            }
            return false;
        }

        public override void Closed()
        {
            _crumbs.Clear();
            _crumbSerials.Clear();
            _trailKey = null;
            _focused = null;
            _search = null;
            _orderBtn = null;
            _shelf = null;
        }

        // --- world helpers --------------------------------------------------------------------------

        private void AskOpen(World world, uint serial)
        {
            ulong now = Godot.Time.GetTicksMsec();
            if (_askedOpen.TryGetValue(serial, out ulong asked) && now - asked < OpenRetryMs)
                return;
            _askedOpen[serial] = now;
            GameActions.DoubleClick(world, serial);
        }

        private static bool InPack(World world, uint serial, uint pack)
        {
            for (int depth = 0; depth < MaxDepth && serial != 0; depth++)
            {
                if (serial == pack)
                    return true;
                if (world.Items.Get(serial) is not { } item || !SerialHelper.IsItem(item.Container))
                    return false;
                serial = item.Container;
            }
            return false;
        }

        private static bool Shows(Item item)
        {
            if (item.Amount <= 0)
                return false;
            Layer layer = (Layer) item.ItemData.Layer;
            return !(item.ItemData.IsWearable && layer is Layer.Face or Layer.Beard or Layer.Hair);
        }

        private static int CountChildren(Item container)
        {
            int count = 0;
            for (LinkedObject node = container.Items; node != null; node = node.Next)
                if (node is Item child && !child.IsDestroyed && Shows(child))
                    count++;
            return count;
        }
    }
}
