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
    /// The character's backpack and the bags inside it: a grid with search, order, weight, item tips,
    /// splitting a pile and drag and drop. Takes the place of the classic backpack and nested bag gumps.
    /// </summary>
    internal sealed class BagPage : PanelPage
    {
        private const string OrderKept = "bolsa.ordem";
        private const int MaxDepth = 16;
        private const ulong OpenRetryMs = 2000;

        private static readonly Color WeightBar = new("8a621c");

        private readonly BagModel _model = new();
        private readonly List<ItemCell> _cells = new();
        private readonly List<Button> _crumbs = new();
        private readonly List<Label> _crumbSeps = new();
        private readonly Dictionary<Button, uint> _crumbSerials = new();
        private readonly Dictionary<uint, ulong> _askedOpen = new();

        private LineEdit _search;
        private Button _orderBtn;
        private HBoxContainer _crumbsRow;
        private Label _goldLabel, _countLabel, _heldLabel;
        private Meter _weightMeter;
        private HBoxContainer _handBar;
        private Button _dropHereBtn, _putBackBtn;
        private ScrollContainer _gridScroll, _detailScroll;
        private HFlowContainer _grid;
        private VBoxContainer _emptyBox, _detailBody;
        private Label _emptyHead, _emptyWhy;
        private Label _detailEmpty, _detailName, _detailSub, _detailLines;
        private ItemCell _preview;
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

        public override IEnumerable<Control> Controls
        {
            get
            {
                if (_search != null) yield return _search;
                if (_orderBtn != null) yield return _orderBtn;
                foreach (Button crumb in _crumbs)
                    yield return crumb;
                if (_dropHereBtn != null) yield return _dropHereBtn;
                if (_putBackBtn != null) yield return _putBackBtn;
                foreach (ItemCell cell in _cells)
                    yield return cell;
                if (_gridScroll != null) yield return _gridScroll.GetVScrollBar();
                if (_detailScroll != null) yield return _detailScroll.GetVScrollBar();
                if (_useBtn != null) yield return _useBtn;
                if (_actionsBtn != null) yield return _actionsBtn;
                if (_splitBtn != null) yield return _splitBtn;
                if (_takeBtn != null) yield return _takeBtn;
            }
        }

        public override Control Start =>
            (Control) _cells.FirstOrDefault(cell => cell.Visible && cell.Serial == _model.Selected)
            ?? (Control) _cells.FirstOrDefault(cell => cell.Visible)
            ?? (Control) _crumbs.FirstOrDefault(button => button.Visible && !button.Disabled)
            ?? _search;

        public override Control Toward(Control from, int dx, int dy)
        {
            if (dx < 0 && from is Button && (from == _useBtn || from == _actionsBtn || from == _splitBtn || from == _takeBtn))
            {
                Control cell = _cells.FirstOrDefault(c => c.Visible && c.Serial == _model.Selected)
                    ?? _cells.FirstOrDefault(c => c.Visible);
                if (cell != null)
                    return cell;
            }
            if (dx > 0 && from is ItemCell cellFrom && _visible.Count > 0)
            {
                // From the rightmost cell on its row, step into the selected item's actions.
                Rect2 fromRect = cellFrom.GetGlobalRect();
                bool hasRightCell = _cells.Any(other => other.Visible && other != cellFrom
                    && MathF.Abs(other.GetGlobalRect().GetCenter().Y - fromRect.GetCenter().Y) < ItemCell.Side * 0.6f
                    && other.GetGlobalRect().Position.X > fromRect.Position.X);
                if (!hasRightCell && _useBtn is { Visible: true, Disabled: false })
                    return _useBtn;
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

        public override Control Head()
        {
            HBoxContainer head = Parts.Row(8);
            _search = Parts.Search(_model.Search, OnSearch, "Procurar...");
            _orderBtn = Parts.Press("", CycleOrder, 176);
            Parts.Tip(_orderBtn, "Mudar a ordem dos itens na bolsa");
            head.AddChild(_search);
            head.AddChild(_orderBtn);
            return head;
        }

        public override Control Build()
        {
            _cells.Clear();
            _crumbs.Clear();
            _crumbSeps.Clear();
            _crumbSerials.Clear();
            _trailKey = null;
            _focused = null;

            VBoxContainer page = Parts.Column(6);

            // Breadcrumb trail at the left, gold and carried weight at the right (on stone, so Ink).
            HBoxContainer top = Parts.Row(10);
            _crumbsRow = Parts.Row(4);
            _crumbsRow.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _goldLabel = Parts.Text("", UoTheme.Ink);
            _weightMeter = new Meter(WeightBar, width: 170, height: 18);
            top.AddChild(_crumbsRow);
            top.AddChild(_goldLabel);
            top.AddChild(_weightMeter);
            page.AddChild(top);

            // Shown while holding an item in the hand, so both mouse and keyboard can place or return it.
            _handBar = Parts.Row(8);
            _handBar.Visible = false;
            _heldLabel = Parts.Text("", UoTheme.Ink);
            _heldLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _dropHereBtn = Parts.Press("Soltar aqui", DropHere, 100);
            _putBackBtn = Parts.Press("Devolver", PutHeldBack, 90);
            _handBar.AddChild(_heldLabel);
            _handBar.AddChild(_dropHereBtn);
            _handBar.AddChild(_putBackBtn);
            page.AddChild(_handBar);

            // Main area: item grid on parchment at the left, selected item details on parchment at the right.
            HBoxContainer main = Parts.Row(8);
            main.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            VBoxContainer left = Parts.Column(4);
            left.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _countLabel = Parts.Text("", UoTheme.Muted);
            left.AddChild(_countLabel);

            _grid = Parts.Grid(4);
            _gridScroll = Parts.Scroll(_grid);
            left.AddChild(_gridScroll);

            _emptyBox = Parts.Empty("Bolsa vazia.", "Arraste itens para cá para guardar.");
            _emptyBox.Visible = false;
            _emptyHead = (Label) _emptyBox.GetChild(0);
            _emptyWhy = (Label) _emptyBox.GetChild(1);
            left.AddChild(_emptyBox);

            main.AddChild(Parts.Sheet(left));
            main.AddChild(Parts.Sheet(BuildDetail(), width: 224));
            page.AddChild(main);

            return page;
        }

        private VBoxContainer BuildDetail()
        {
            VBoxContainer column = Parts.Column(6);
            column.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            _detailEmpty = Parts.Prose("Escolha um item para ver seus detalhes.", UoTheme.Muted);
            column.AddChild(_detailEmpty);

            _detailBody = Parts.Column(6);
            _detailBody.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _detailBody.Visible = false;

            HBoxContainer titleRow = Parts.Row(8);
            _preview = new ItemCell(42) { MouseFilter = Control.MouseFilterEnum.Ignore };
            _detailName = GameFont.Heading("");
            _detailName.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _detailName.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _detailName.CustomMinimumSize = new Vector2(1, 0);
            titleRow.AddChild(_preview);
            titleRow.AddChild(_detailName);
            _detailBody.AddChild(titleRow);

            _detailSub = Parts.Prose("", UoTheme.Muted);
            _detailBody.AddChild(_detailSub);

            _detailLines = Parts.Prose("", UoTheme.Ink);
            _detailScroll = Parts.Scroll(_detailLines);
            _detailBody.AddChild(_detailScroll);

            _detailBody.AddChild(new HSeparator());

            HBoxContainer row1 = Parts.Row(6);
            _useBtn = Parts.Press("Usar", UseSelected);
            _useBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _actionsBtn = Parts.Press("Ações", ActionsSelected);
            _actionsBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row1.AddChild(_useBtn);
            row1.AddChild(_actionsBtn);
            _detailBody.AddChild(row1);

            HBoxContainer row2 = Parts.Row(6);
            _splitBtn = Parts.Press("Dividir", SplitSelected);
            _splitBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _takeBtn = Parts.Press("Segurar", TakeSelected);
            _takeBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row2.AddChild(_splitBtn);
            row2.AddChild(_takeBtn);
            _detailBody.AddChild(row2);

            column.AddChild(_detailBody);
            return column;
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
                        containerName));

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

            string gold = _model.GoldText();
            if (_goldLabel.Text != gold)
                _goldLabel.Text = gold;

            string weightText = _model.WeightText();
            _weightMeter.Fill(_model.Weight, Math.Max(1, _model.WeightMax), weightText);
            Parts.Tip(_weightMeter, _model.Overweight
                ? $"Peso carregado: {weightText} (acima do limite)"
                : $"Peso carregado: {weightText}");

            bool holding = _model.Held != 0;
            _handBar.Visible = holding;
            if (holding)
            {
                string holdingText = string.IsNullOrWhiteSpace(_model.HeldName)
                    ? "Segurando um item"
                    : $"Segurando: {_model.HeldName}";
                if (_heldLabel.Text != holdingText)
                    _heldLabel.Text = holdingText;
            }

            string summary = _model.SummaryText(_visible.Count, total);
            if (_countLabel.Text != summary)
                _countLabel.Text = summary;

            bool empty = _visible.Count == 0;
            _gridScroll.Visible = !empty;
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
            string key = string.Join('|', trail.Select(c => $"{c.Serial}:{c.Name}"));
            if (key == _trailKey)
                return;
            _trailKey = key;

            Parts.Clear(_crumbsRow);
            _crumbs.Clear();
            _crumbSeps.Clear();
            _crumbSerials.Clear();

            for (int i = 0; i < trail.Count; i++)
            {
                if (i > 0)
                {
                    Label sep = Parts.Text("›", UoTheme.Ink);
                    _crumbSeps.Add(sep);
                    _crumbsRow.AddChild(sep);
                }

                BagCrumb crumb = trail[i];
                bool current = i == trail.Count - 1;
                uint serial = crumb.Serial;
                Button button = Parts.Press(crumb.Name, () => GoToBag(serial));
                button.Disabled = current;
                if (current)
                    button.AddThemeColorOverride("font_disabled_color", UoTheme.Gold);
                else
                    Parts.Tip(button, $"Abrir {crumb.Name} (ou solte um item aqui)");
                _crumbs.Add(button);
                _crumbSerials[button] = serial;
                _crumbsRow.AddChild(button);
            }
        }

        private void FillCells()
        {
            Parts.Fill(_grid, _cells, _visible, MakeCell, (cell, item) =>
            {
                bool picked = item.Look.Serial == _model.Selected;
                bool faint = _model.Held != 0 && item.Look.Serial == _model.Held;
                cell.Fill(item.Look, picked, faint);
            });
        }

        private ItemCell MakeCell()
        {
            var cell = new ItemCell();
            cell.Clicked = OnCellClicked;
            cell.Used = OnCellUsed;
            cell.Dragged = OnCellDragged;
            return cell;
        }

        private void FillDetail()
        {
            BagItem? picked = _model.Picked(_visible);
            _detailEmpty.Visible = picked == null;
            _detailBody.Visible = picked != null;
            if (picked is not { } item)
                return;

            _preview.Fill(item.Look);
            string name = string.IsNullOrWhiteSpace(item.Look.Name) ? "Item" : item.Look.Name;
            if (_detailName.Text != name)
                _detailName.Text = name;

            var subtitle = new List<string>();
            if (item.IsContainer)
                subtitle.Add(item.Opened ? $"Bolsa — {Words.Count(item.ChildCount, "item", "itens")}" : "Bolsa — abra para ver");
            else if (item.Look.Amount > 1)
                subtitle.Add($"Quantidade: {Words.Number(item.Look.Amount)}");
            if (_model.Searching && item.Container != _model.CurrentBag && !string.IsNullOrWhiteSpace(item.BagName))
                subtitle.Add($"Em: {item.BagName}");

            string sub = string.Join(" · ", subtitle);
            _detailSub.Visible = sub.Length > 0;
            if (_detailSub.Text != sub)
                _detailSub.Text = sub;

            string lines = string.IsNullOrWhiteSpace(item.Details) ? "Sem outras informações." : item.Details;
            if (_detailLines.Text != lines)
                _detailLines.Text = lines;

            string primary = item.IsContainer ? "Abrir" : "Usar";
            if (_useBtn.Text != primary)
                _useBtn.Text = primary;
            _splitBtn.Disabled = !BagModel.CanSplit(item);
            _takeBtn.Disabled = Hand.Full;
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
            _cells.Clear();
            _crumbs.Clear();
            _crumbSeps.Clear();
            _crumbSerials.Clear();
            _trailKey = null;
            _focused = null;
            _search = null;
            _orderBtn = null;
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
