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

namespace GUO.Dss.Ui
{
    /// <summary>
    /// A chest, a corpse, a bank box, or an external bag at the left, and the player's own backpack at the
    /// right, in one window. Clicking an item transfers it straight to the opposite side; dragging, splitting,
    /// searching, sorting and nested bags work on both sides.
    /// </summary>
    internal static class ContainerWindow
    {
        /// <summary>
        /// Opens in the place of a classic container gump (<see cref="ClassicWindows"/>). The player's backpack
        /// and bags inside it are already taken by <see cref="BagPage"/>. False leaves board games and
        /// invalid containers to the client.
        /// </summary>
        public static bool Instead(Gump classic)
        {
            if (classic is not (ContainerGump or GridContainerGump))
                return false;
            if (classic is ContainerGump { IsChessboard: true } or ContainerGump { IsBackgammonBoard: true })
                return false;

            World world = Client.Game?.UO?.World;
            if (world is not { InGame: true } || world.Items.Get(classic.LocalSerial) is not { IsDestroyed: false } item)
                return false;

            ContainerKind kind = KindOf(world, item, classic);

            // Already open as a pane's root: bring it forward and refresh it.
            if (ContainerPane.FindByRoot(item.Serial) is { } same)
            {
                same.BringForward();
                return true;
            }

            // A nested bag inside an already-open container window: drill into it there.
            if (ContainerPane.FindOwning(world, item.Serial) is { } owner)
            {
                owner.NavigateSource(item.Serial);
                owner.BringForward();
                return true;
            }

            ContainerPane.Open(item.Serial, kind);
            return true;
        }

        private static uint _quietSerial;
        private static ulong _quietUntil;

        /// <summary>
        /// Suppresses <see cref="GamePanel"/> from popping open on top of a container window when that window
        /// silently asks the shard for the player's backpack contents.
        /// </summary>
        public static bool Suppress(Gump gump)
        {
            if (_quietSerial == 0 || gump.LocalSerial != _quietSerial)
                return false;
            bool active = Godot.Time.GetTicksMsec() < _quietUntil;
            _quietSerial = 0;
            return active;
        }

        internal static void ExpectQuiet(uint serial)
        {
            _quietSerial = serial;
            _quietUntil = Godot.Time.GetTicksMsec() + 2500;
        }

        internal static void ClearQuiet() => _quietSerial = 0;

        /// <summary>Opens with things made up, for <c>tools/dss_ui</c>.</summary>
        public static ShardPane Sample()
        {
            var pane = new ContainerPane(500, ContainerKind.Container, staged: true) { Name = "DssContainer" };
            pane.BuildPane();
            return pane;
        }

        private static ContainerKind KindOf(World world, Item item, Gump classic)
        {
            if (item.IsCorpse || classic is ContainerGump { Graphic: ContainerGump.CORPSES_GUMP })
                return ContainerKind.Corpse;
            if (world.Player?.FindItemByLayer(Layer.Bank)?.Serial == item.Serial)
                return ContainerKind.Bank;
            return ContainerKind.Container;
        }
    }

    internal sealed partial class ContainerPane : ShardPane
    {
        private const string OrderKept = "recipiente.ordem";
        private const int Wide = 900, High = 520, Margin = 16;
        private const int MaxDepth = 16;
        private const double ReadEvery = 0.25;
        private const ulong OpenRetryMs = 2000;
        private const ulong TransferGuardMs = 500;

        private static readonly Color WeightBar = new("8a621c");
        private static readonly List<ContainerPane> OpenPanes = new();

        private readonly uint _rootSerial;
        private readonly ContainerKind _kind;
        private readonly bool _staged;
        private readonly ContainerModel _model = new();
        private readonly Dictionary<uint, ulong> _askedOpen = new();

        private readonly List<ItemCell> _sourceCells = new();
        private readonly List<ItemCell> _packCells = new();
        private readonly List<Button> _sourceCrumbs = new();
        private readonly List<Button> _packCrumbs = new();
        private readonly Dictionary<Button, uint> _sourceCrumbSerials = new();
        private readonly Dictionary<Button, uint> _packCrumbSerials = new();

        private Label _title;
        private LineEdit _search;
        private Button _orderBtn, _closeBtn;

        private HBoxContainer _handBar;
        private Label _heldLabel;
        private Button _dropSourceBtn, _dropPackBtn, _putBackBtn;

        private PanelContainer _sourceSheet, _packSheet;
        private HBoxContainer _sourceCrumbsRow, _packCrumbsRow;
        private Button _sourceUpBtn, _packUpBtn;
        private Label _sourceCount, _packCount;
        private Meter _weightMeter;
        private ScrollContainer _sourceScroll, _packScroll;
        private HFlowContainer _sourceGrid, _packGrid;
        private VBoxContainer _sourceEmpty, _packEmpty;
        private Label _sourceEmptyHead, _sourceEmptyWhy, _packEmptyHead, _packEmptyWhy;

        private ItemCell _preview;
        private Label _detailName, _detailSub;
        private Button _openBtn, _transferBtn, _splitBtn, _actionsBtn, _takeBtn;
        private HFlowContainer _hints;

        private IReadOnlyList<BagItem> _sourceVisible = Array.Empty<BagItem>();
        private IReadOnlyList<BagItem> _packVisible = Array.Empty<BagItem>();
        private string _sourceTrailKey, _packTrailKey, _hinted;
        private double _since;
        private uint _lastTransferSerial;
        private ulong _lastTransferAt;

        public ContainerPane(uint rootSerial, ContainerKind kind, bool staged = false)
        {
            _rootSerial = rootSerial;
            _kind = kind;
            _staged = staged;
            _model.Order = BagModel.ParseOrder(Remembered.Get(OrderKept));
        }

        public static ContainerPane Open(uint rootSerial, ContainerKind kind)
        {
            var pane = new ContainerPane(rootSerial, kind) { Name = "DssContainer" };
            pane.BuildPane();
            WindowKeys.GoSoon(pane);
            return pane;
        }

        public static ContainerPane FindByRoot(uint serial)
        {
            for (int i = OpenPanes.Count - 1; i >= 0; i--)
                if (!OpenPanes[i].Gone && OpenPanes[i]._rootSerial == serial)
                    return OpenPanes[i];
            return null;
        }

        public static ContainerPane FindOwning(World world, uint serial)
        {
            for (int i = OpenPanes.Count - 1; i >= 0; i--)
            {
                ContainerPane pane = OpenPanes[i];
                if (!pane.Gone && InContainer(world, serial, pane._rootSerial))
                    return pane;
            }
            return null;
        }

        public void BringForward()
        {
            Raise();
            Refresh();
        }

        public void NavigateSource(uint serial)
        {
            ReadWorld();
            if (_model.Source.Open(serial))
            {
                _model.ClearSearch();
                Fill();
            }
        }

        protected override IEnumerable<Control> Controls
        {
            get
            {
                if (_search != null) yield return _search;
                if (_orderBtn != null) yield return _orderBtn;
                if (_closeBtn != null) yield return _closeBtn;

                if (_dropSourceBtn != null) yield return _dropSourceBtn;
                if (_dropPackBtn != null) yield return _dropPackBtn;
                if (_putBackBtn != null) yield return _putBackBtn;

                if (_sourceUpBtn != null) yield return _sourceUpBtn;
                foreach (Button crumb in _sourceCrumbs)
                    yield return crumb;
                foreach (ItemCell cell in _sourceCells)
                    yield return cell;
                if (_sourceScroll != null) yield return _sourceScroll.GetVScrollBar();

                if (_packUpBtn != null) yield return _packUpBtn;
                foreach (Button crumb in _packCrumbs)
                    yield return crumb;
                foreach (ItemCell cell in _packCells)
                    yield return cell;
                if (_packScroll != null) yield return _packScroll.GetVScrollBar();

                if (_openBtn != null) yield return _openBtn;
                if (_transferBtn != null) yield return _transferBtn;
                if (_splitBtn != null) yield return _splitBtn;
                if (_actionsBtn != null) yield return _actionsBtn;
                if (_takeBtn != null) yield return _takeBtn;
            }
        }

        public override LineEdit Finder => _search;

        public override Control Start =>
            (Control) _sourceCells.FirstOrDefault(c => c.Visible && c.Serial == _model.Source.Selected)
            ?? (Control) _sourceCells.FirstOrDefault(c => c.Visible)
            ?? (Control) _packCells.FirstOrDefault(c => c.Visible)
            ?? _search;

        public override Control Toward(Control from, int dx, int dy)
        {
            if (from is ItemCell cellFrom)
            {
                bool onSource = _sourceCells.Contains(cellFrom);
                if (onSource && dx > 0 && IsEdgeCell(cellFrom, _sourceCells, right: true))
                    return SameRowCell(cellFrom, _packCells) ?? FirstVisible(_packCells);
                if (!onSource && dx < 0 && IsEdgeCell(cellFrom, _packCells, right: false))
                    return SameRowCell(cellFrom, _sourceCells) ?? FirstVisible(_sourceCells);
                if (dy > 0 && IsBottomCell(cellFrom, onSource ? _sourceCells : _packCells))
                    return PrimaryAction();
            }
            if (dy < 0 && IsActionButton(from))
            {
                List<ItemCell> active = _model.ActiveSide == ContainerSide.Source ? _sourceCells : _packCells;
                return active.FirstOrDefault(c => c.Visible && c.Serial == _model.Side(_model.ActiveSide).Selected)
                    ?? FirstVisible(active)
                    ?? FirstVisible(_sourceCells)
                    ?? FirstVisible(_packCells);
            }
            return null;
        }

        public override void Stood(Control on)
        {
            if (on is not ItemCell { Serial: not 0 } cell)
                return;
            ContainerSide side = _sourceCells.Contains(cell) ? ContainerSide.Source : ContainerSide.Backpack;
            if (_model.ActiveSide != side || _model.Side(side).Selected != cell.Serial)
            {
                _model.Select(side, cell.Serial);
                FillCells(ContainerSide.Source);
                FillCells(ContainerSide.Backpack);
                FillDetail();
                FillHints();
            }
        }

        protected override bool RightClicked(Control on)
        {
            if (on is ItemCell { Serial: not 0 } cell)
            {
                ContainerSide side = _sourceCells.Contains(cell) ? ContainerSide.Source : ContainerSide.Backpack;
                _model.Select(side, cell.Serial);
                FillCells(ContainerSide.Source);
                FillCells(ContainerSide.Backpack);
                FillDetail();
                WorldFocus.ActionsOf(cell.Serial, byKey: false);
                return true;
            }
            return false;
        }

        protected override bool Dropped(Control on)
        {
            if (Hand.Item == 0)
                return false;
            if (on == _putBackBtn)
                return false;

            if (on == _dropSourceBtn)
                return DropInto(_model.Source.CurrentBag);
            if (on == _dropPackBtn)
                return DropInto(_model.Backpack.CurrentBag);

            if (on is Button crumb)
            {
                if (_sourceCrumbSerials.TryGetValue(crumb, out uint sourceAncestor))
                    return DropInto(sourceAncestor);
                if (_packCrumbSerials.TryGetValue(crumb, out uint packAncestor))
                    return DropInto(packAncestor);
            }

            if (on is ItemCell { Serial: not 0 } cell)
            {
                uint bag = _sourceCells.Contains(cell) ? _model.Source.CurrentBag : _model.Backpack.CurrentBag;
                return DropOnto(cell.Serial, bag);
            }

            // Empty parchment or scroll area inside either sheet drops directly into that side's open container.
            Vector2 local = Pointer - Bounds.Position;
            if (_sourceSheet != null && _sourceSheet.GetGlobalRect().HasPoint(local))
                return DropInto(_model.Source.CurrentBag);
            if (_packSheet != null && _packSheet.GetGlobalRect().HasPoint(local))
                return DropInto(_model.Backpack.CurrentBag);

            return false;
        }

        protected override void CloseByPlayer()
        {
            if (Hand.Full)
            {
                PutHeldBack();
                return;
            }
            if (_model.ClearSearch())
            {
                if (_search != null)
                    _search.Text = "";
                Fill();
                return;
            }
            Remove();
        }

        protected override void Moved(Compat.Point at) { }

        protected override void Removed()
        {
            OpenPanes.Remove(this);
            if (OpenPanes.Count == 0)
                ContainerWindow.ClearQuiet();
            _sourceCells.Clear();
            _packCells.Clear();
            _sourceCrumbs.Clear();
            _packCrumbs.Clear();
            _sourceCrumbSerials.Clear();
            _packCrumbSerials.Clear();
        }

        public override void _Process(double delta)
        {
            base._Process(delta);
            if (Gone)
                return;

            if (!_staged && Staged == null)
            {
                World world = Client.Game?.UO?.World;
                if (world is not { InGame: true } || world.Items.Get(_rootSerial) is not { IsDestroyed: false })
                {
                    Remove();
                    return;
                }
            }

            _since += delta;
            if (_since < ReadEvery)
                return;
            Refresh();
        }

        public void BuildPane()
        {
            var card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            VBoxContainer all = Parts.Column(6);

            // Header: title on stone (Ink), shared search, sort order, close.
            HBoxContainer head = Parts.Row(8);
            _title = GameFont.Name(ContainerModel.ShortLabel(_kind));
            _title.AddThemeColorOverride("font_color", UoTheme.Ink);
            _title.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            var titlePad = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            };
            // Display blackletter glyphs (e.g. 'x') overhang past Label's reported advance width.
            titlePad.AddThemeConstantOverride("margin_right", 8);
            titlePad.AddChild(_title);
            head.AddChild(titlePad);

            _search = new LineEdit
            {
                Text = _model.Search,
                PlaceholderText = "Procurar...",
                MaxLength = 40,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(160, 0),
            };
            _search.TextChanged += OnSearch;
            _search.TextSubmitted += _ =>
            {
                _search.ReleaseFocus();
                WindowKeys.GoSoon(this);
            };
            head.AddChild(_search);

            _orderBtn = Parts.Press("", CycleOrder, 166);
            Parts.Tip(_orderBtn, "Mudar a ordem dos itens nos dois lados");
            head.AddChild(_orderBtn);

            _closeBtn = Parts.Press("Fechar", Remove, 70);
            head.AddChild(_closeBtn);
            all.AddChild(head);

            // Hand bar shown while holding an item in the cursor.
            _handBar = Parts.Row(6);
            _handBar.Visible = false;
            _heldLabel = Parts.Text("", UoTheme.Ink);
            _heldLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _dropSourceBtn = Parts.Press(ContainerModel.DropLabel(_kind), () => DropInto(_model.Source.CurrentBag), 96);
            _dropPackBtn = Parts.Press("Na Mochila", () => DropInto(_model.Backpack.CurrentBag), 96);
            _putBackBtn = Parts.Press("Devolver", PutHeldBack, 86);
            _handBar.AddChild(_heldLabel);
            _handBar.AddChild(_dropSourceBtn);
            _handBar.AddChild(_dropPackBtn);
            _handBar.AddChild(_putBackBtn);
            all.AddChild(_handBar);

            // Dual panes: opened container on the left, player backpack on the right.
            HBoxContainer panes = Parts.Row(8);
            panes.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            _sourceSheet = BuildSide(ContainerSide.Source);
            _packSheet = BuildSide(ContainerSide.Backpack);
            panes.AddChild(_sourceSheet);
            panes.AddChild(_packSheet);
            all.AddChild(panes);

            // Selected item action strip at the bottom.
            all.AddChild(BuildActionBar());

            // Keyboard hints footer.
            _hints = Parts.Grid(12);
            all.AddChild(_hints);

            card.AddChild(all);

            Vector2 room = Screen * ClientToArt;
            var size = new Vector2I(Math.Min(Wide, (int) room.X - Margin), Math.Min(High, (int) room.Y - Margin));
            card.Size = size;

            int offset = (OpenPanes.Count % 6) * 20;
            Compat.Point middle = Centred(size);
            Compat.Point at = new(middle.X + offset, middle.Y + offset);
            OpenPanes.Add(this);
            Show(card, size, at);
            Refresh();
        }

        private PanelContainer BuildSide(ContainerSide side)
        {
            bool isSource = side == ContainerSide.Source;
            VBoxContainer body = Parts.Column(4);
            body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            // Side header: Up button + breadcrumb trail.
            HBoxContainer top = Parts.Row(4);
            Button upBtn = Parts.Press("↑", () => GoUp(side), 26);
            Parts.Tip(upBtn, "Voltar para o recipiente anterior");
            upBtn.Visible = false;
            HBoxContainer crumbsRow = Parts.Row(3);
            crumbsRow.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(upBtn);
            top.AddChild(crumbsRow);
            body.AddChild(top);

            // Meta row: item count (+ weight meter on the backpack side).
            HBoxContainer meta = Parts.Row(6);
            Label count = Parts.Text("", UoTheme.Muted);
            count.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            meta.AddChild(count);

            if (!isSource)
            {
                _weightMeter = new Meter(WeightBar, width: 146, height: 16);
                meta.AddChild(_weightMeter);
            }
            body.AddChild(meta);

            HFlowContainer grid = Parts.Grid(4);
            ScrollContainer scroll = Parts.Scroll(grid);
            body.AddChild(scroll);

            VBoxContainer empty = Parts.Empty(
                isSource ? "Recipiente vazio." : "Bolsa vazia.",
                isSource ? "Arraste ou clique num item à direita para guardar." : "Clique num item à esquerda para pegar.");
            empty.Visible = false;
            var emptyHead = (Label) empty.GetChild(0);
            var emptyWhy = (Label) empty.GetChild(1);
            body.AddChild(empty);

            if (isSource)
            {
                _sourceUpBtn = upBtn;
                _sourceCrumbsRow = crumbsRow;
                _sourceCount = count;
                _sourceGrid = grid;
                _sourceScroll = scroll;
                _sourceEmpty = empty;
                _sourceEmptyHead = emptyHead;
                _sourceEmptyWhy = emptyWhy;
            }
            else
            {
                _packUpBtn = upBtn;
                _packCrumbsRow = crumbsRow;
                _packCount = count;
                _packGrid = grid;
                _packScroll = scroll;
                _packEmpty = empty;
                _packEmptyHead = emptyHead;
                _packEmptyWhy = emptyWhy;
            }

            var pad = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            pad.AddThemeConstantOverride("margin_left", 6);
            pad.AddThemeConstantOverride("margin_right", 6);
            pad.AddThemeConstantOverride("margin_top", 2);
            pad.AddThemeConstantOverride("margin_bottom", 4);
            pad.AddChild(body);
            return Parts.Sheet(pad);
        }

        private Control BuildActionBar()
        {
            HBoxContainer bar = Parts.Row(8);
            bar.CustomMinimumSize = new Vector2(0, 36);

            _preview = new ItemCell(34) { MouseFilter = Control.MouseFilterEnum.Ignore };
            bar.AddChild(_preview);

            VBoxContainer text = Parts.Column(0);
            text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            text.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _detailName = Parts.Text("Escolha ou clique num item para mover.", UoTheme.Ink);
            _detailName.ClipText = true;
            _detailName.CustomMinimumSize = new Vector2(80, 0);
            _detailSub = Parts.Text("", UoTheme.Ink);
            _detailSub.ClipText = true;
            _detailSub.Visible = false;
            text.AddChild(_detailName);
            text.AddChild(_detailSub);
            bar.AddChild(text);

            _openBtn = Parts.Press("Abrir", OpenSelected, 70);
            _openBtn.Visible = false;
            _transferBtn = Parts.Press("Pegar →", TransferSelected, 94);
            _splitBtn = Parts.Press("Dividir", SplitSelected, 72);
            _actionsBtn = Parts.Press("Ações", ActionsSelected, 68);
            _takeBtn = Parts.Press("Segurar", TakeSelected, 76);

            bar.AddChild(_openBtn);
            bar.AddChild(_transferBtn);
            bar.AddChild(_splitBtn);
            bar.AddChild(_actionsBtn);
            bar.AddChild(_takeBtn);
            return bar;
        }

        private void Refresh()
        {
            _since = 0;
            if (_staged || Staged != null)
                _model.Sample();
            else
                ReadWorld();
            Fill();
        }

        private void ReadWorld()
        {
            World world = Client.Game?.UO?.World;
            if (world is not { InGame: true })
                return;

            Item source = world.Items.Get(_rootSerial);
            if (source == null || source.IsDestroyed)
                return;

            world.OPL.Contains(source.Serial);
            world.OPL.TryGetNameAndData(source.Serial, out _, out string sourceOpl);
            string sourceWeight = ContainerModel.ParseWeight(sourceOpl);
            string sourceName = ItemArt.NameOf(source);

            Item pack = world.Player?.FindItemByLayer(Layer.Backpack);
            bool hasPack = pack != null && !pack.IsDestroyed;
            if (hasPack && !pack.Opened)
            {
                ContainerWindow.ExpectQuiet(pack.Serial);
                AskOpen(world, pack.Serial);
            }

            string heldName = Hand.Item != 0 ? Hand.Look.Name : "";
            _model.Reset(
                source.Serial,
                sourceName,
                _kind,
                source.Opened,
                sourceWeight,
                hasPack ? pack.Serial : 0,
                hasPack && pack.Opened,
                world.Player?.Weight ?? 0,
                world.Player?.WeightMax ?? 0,
                world.Player?.Gold ?? 0,
                Hand.Item,
                heldName);

            PopulateSubtree(world, source, _model.Source, ContainerModel.TitleFor(_kind, sourceName));
            if (hasPack)
                PopulateSubtree(world, pack, _model.Backpack, "Mochila");

            uint viewedSource = _model.Source.CurrentBag;
            if (viewedSource != 0 && viewedSource != source.Serial && world.Items.Get(viewedSource) is { IsDestroyed: false, Opened: false } nestedSource)
                AskOpen(world, nestedSource.Serial);

            uint viewedPack = _model.Backpack.CurrentBag;
            if (hasPack && viewedPack != 0 && viewedPack != pack.Serial && world.Items.Get(viewedPack) is { IsDestroyed: false, Opened: false } nestedPack)
                AskOpen(world, nestedPack.Serial);
        }

        private void PopulateSubtree(World world, Item root, BagModel target, string rootName)
        {
            uint current = target.CurrentBag;
            var visited = new HashSet<uint> { root.Serial };
            var queue = new Queue<(Item Container, string Name, int Depth)>();
            queue.Enqueue((root, rootName, 0));

            while (queue.Count > 0)
            {
                (Item container, string containerName, int depth) = queue.Dequeue();
                bool requestOpl = container.Serial == current || target.Searching;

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

                    target.All.Add(new BagItem(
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
        }

        private void Fill()
        {
            if (_title == null)
                return;

            string title = _model.Source.RootName.Length > 30 ? $"{_model.Source.RootName[..29]}…" : _model.Source.RootName;
            if (_title.Text != title)
                _title.Text = title;

            string orderLabel = $"Ordem: {BagModel.OrderName(_model.Order)}";
            if (_orderBtn.Text != orderLabel)
                _orderBtn.Text = orderLabel;

            if (_search.Text != _model.Search)
                _search.Text = _model.Search;

            bool holding = _model.Held != 0;
            _handBar.Visible = holding;
            if (holding)
            {
                string holdingText = string.IsNullOrWhiteSpace(_model.HeldName)
                    ? "Segurando um item"
                    : $"Segurando: {_model.HeldName}";
                if (_heldLabel.Text != holdingText)
                    _heldLabel.Text = holdingText;
                string dropSrc = ContainerModel.DropLabel(_model.Kind);
                if (_dropSourceBtn.Text != dropSrc)
                    _dropSourceBtn.Text = dropSrc;
            }

            _sourceVisible = _model.Source.Visible();
            _packVisible = _model.Backpack.Visible();

            FillSide(ContainerSide.Source, _sourceVisible);
            FillSide(ContainerSide.Backpack, _packVisible);
            FillDetail();
            FillHints();
        }

        private void FillSide(ContainerSide side, IReadOnlyList<BagItem> visible)
        {
            bool isSource = side == ContainerSide.Source;
            BagModel model = _model.Side(side);
            int total = model.ScopeCount();

            Button upBtn = isSource ? _sourceUpBtn : _packUpBtn;
            upBtn.Visible = model.CanGoUp;

            FillCrumbs(side, model);

            Label count = isSource ? _sourceCount : _packCount;
            string summary = ContainerModel.SummaryText(
                model,
                visible.Count,
                total,
                isSource && !model.CanGoUp ? _model.SourceWeightText : "");
            if (count.Text != summary)
                count.Text = summary;

            if (!isSource)
            {
                string weightText = model.WeightText();
                _weightMeter.Fill(model.Weight, Math.Max(1, model.WeightMax), weightText);
                Parts.Tip(_weightMeter, model.Overweight
                    ? $"Peso carregado: {weightText} (acima do limite)"
                    : $"Peso carregado: {weightText}");
            }

            ScrollContainer scroll = isSource ? _sourceScroll : _packScroll;
            VBoxContainer emptyBox = isSource ? _sourceEmpty : _packEmpty;
            Label emptyHead = isSource ? _sourceEmptyHead : _packEmptyHead;
            Label emptyWhy = isSource ? _sourceEmptyWhy : _packEmptyWhy;

            bool empty = visible.Count == 0;
            scroll.Visible = !empty;
            emptyBox.Visible = empty;
            if (empty)
            {
                if (_model.Searching)
                {
                    emptyHead.Text = "Nenhum item encontrado.";
                    emptyWhy.Text = "Limpe a busca para ver tudo.";
                }
                else if (model.Root != 0 && !model.CurrentOpened)
                {
                    emptyHead.Text = "Abrindo...";
                    emptyWhy.Text = "Aguardando o conteúdo chegar.";
                }
                else if (isSource)
                {
                    emptyHead.Text = "Recipiente vazio.";
                    emptyWhy.Text = "Clique ou arraste um item da mochila para guardar.";
                }
                else
                {
                    emptyHead.Text = "Bolsa vazia.";
                    emptyWhy.Text = "Clique ou arraste um item da esquerda para pegar.";
                }
            }

            FillCells(side);
        }

        private void FillCrumbs(ContainerSide side, BagModel model)
        {
            bool isSource = side == ContainerSide.Source;
            IReadOnlyList<BagCrumb> trail = model.Trail();
            string key = string.Join('|', trail.Select(c => $"{c.Serial}:{c.Name}"));
            if (isSource ? key == _sourceTrailKey : key == _packTrailKey)
                return;

            if (isSource)
                _sourceTrailKey = key;
            else
                _packTrailKey = key;

            HBoxContainer row = isSource ? _sourceCrumbsRow : _packCrumbsRow;
            List<Button> buttons = isSource ? _sourceCrumbs : _packCrumbs;
            Dictionary<Button, uint> serials = isSource ? _sourceCrumbSerials : _packCrumbSerials;

            Parts.Clear(row);
            buttons.Clear();
            serials.Clear();

            for (int i = 0; i < trail.Count; i++)
            {
                if (i > 0)
                    row.AddChild(Parts.Text("›", UoTheme.Muted));

                BagCrumb crumb = trail[i];
                bool current = i == trail.Count - 1;
                uint serial = crumb.Serial;
                string label = crumb.Name.Length > 28 ? $"{crumb.Name[..27]}…" : crumb.Name;
                Button button = Parts.Press(label, () => GoToBag(side, serial));
                button.Disabled = current;
                if (current)
                    button.AddThemeColorOverride("font_disabled_color", UoTheme.Gold);
                else
                    Parts.Tip(button, $"Abrir {crumb.Name} (ou solte um item aqui)");
                buttons.Add(button);
                serials[button] = serial;
                row.AddChild(button);
            }
        }

        private void FillCells(ContainerSide side)
        {
            bool isSource = side == ContainerSide.Source;
            BagModel model = _model.Side(side);
            IReadOnlyList<BagItem> visible = isSource ? _sourceVisible : _packVisible;
            HFlowContainer grid = isSource ? _sourceGrid : _packGrid;
            List<ItemCell> cells = isSource ? _sourceCells : _packCells;

            Parts.Fill(grid, cells, visible, () => MakeCell(side), (cell, item) =>
            {
                bool picked = _model.ActiveSide == side && item.Look.Serial == model.Selected;
                bool faint = _model.Held != 0 && item.Look.Serial == _model.Held;
                cell.Fill(item.Look, picked, faint);
            });
        }

        private ItemCell MakeCell(ContainerSide side)
        {
            var cell = new ItemCell();
            cell.Clicked = c => OnCellClicked(side, c);
            cell.Used = c => OnCellUsed(side, c);
            cell.Dragged = c => OnCellDragged(side, c);
            return cell;
        }

        private void FillDetail()
        {
            (ContainerSide Side, BagItem Item)? picked = _model.Picked(_sourceVisible, _packVisible);
            if (picked is not var (side, item))
            {
                _preview.Fill(default);
                if (_detailName.Text != "Escolha ou clique num item para mover.")
                    _detailName.Text = "Escolha ou clique num item para mover.";
                _detailSub.Visible = false;
                _openBtn.Visible = false;
                _transferBtn.Disabled = true;
                _splitBtn.Disabled = true;
                _actionsBtn.Disabled = true;
                _takeBtn.Disabled = true;
                return;
            }

            _preview.Fill(item.Look);
            string name = string.IsNullOrWhiteSpace(item.Look.Name) ? "Item" : item.Look.Name;
            if (_detailName.Text != name)
                _detailName.Text = name;

            var parts = new List<string>();
            if (item.IsContainer)
                parts.Add(item.Opened ? $"Bolsa · {Words.Count(item.ChildCount, "item", "itens")}" : "Bolsa fechada");
            else if (item.Look.Amount > 1)
                parts.Add($"Qtd: {Words.Number(item.Look.Amount)}");
            parts.Add(side == ContainerSide.Source ? $"Em: {_model.Source.RootName}" : "Em: Mochila");
            if (!string.IsNullOrWhiteSpace(item.Details))
            {
                string firstLine = item.Details.Split('\n')[0].Trim();
                if (firstLine.Length > 0)
                    parts.Add(firstLine);
            }
            string sub = string.Join(" · ", parts);
            _detailSub.Visible = sub.Length > 0;
            if (_detailSub.Text != sub)
                _detailSub.Text = sub;

            _openBtn.Visible = item.IsContainer;
            string verb = ContainerModel.TransferVerb(side);
            if (_transferBtn.Text != verb)
                _transferBtn.Text = verb;
            _transferBtn.Disabled = _model.TargetBag(side) == 0;
            _splitBtn.Disabled = !BagModel.CanSplit(item) || _model.TargetBag(side) == 0;
            _actionsBtn.Disabled = false;
            _takeBtn.Disabled = Hand.Full;
        }

        private void FillHints()
        {
            var hints = new List<(string Key, string Does)>();
            if (Hand.Item != 0)
            {
                hints.Add(("Esc", "Devolver"));
            }
            else
            {
                (ContainerSide Side, BagItem Item)? picked = _model.Picked(_sourceVisible, _packVisible);
                hints.Add(("Clique/Enter", picked is { Item.IsContainer: true } ? "Abrir" : "Mover"));
                if (picked is { Item: { } item } && BagModel.CanSplit(item))
                    hints.Add(("Shift+Clique", "Dividir"));
                hints.Add(("F", "Ações"));
                hints.Add(("Tab", "Próximo"));
                hints.Add(("Esc", _model.Searching ? "Limpar busca" : "Fechar"));
            }
            string all = string.Join('\n', hints);
            if (all == _hinted)
                return;
            _hinted = all;
            Parts.Clear(_hints);
            foreach ((string key, string does) in hints)
                _hints.AddChild(Parts.Hint(key, does));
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

        private void GoToBag(ContainerSide side, uint serial)
        {
            if (!_model.Side(side).Open(serial))
                return;
            if (Client.Game?.UO?.World is { InGame: true } world && world.Items.Get(serial) is { IsDestroyed: false, Opened: false })
                AskOpen(world, serial);
            Fill();
        }

        private void GoUp(ContainerSide side)
        {
            if (!_model.Side(side).GoUp())
                return;
            Fill();
            WindowKeys.GoSoon(this);
        }

        private void OnCellClicked(ContainerSide side, ItemCell cell)
        {
            if (cell.Serial == 0)
                return;
            World world = Client.Game?.UO?.World;
            if (world is { InGame: true } && world.TargetManager.IsTargeting)
            {
                world.TargetManager.Target(cell.Serial);
                return;
            }
            _model.Select(side, cell.Serial);
            BagItem? picked = _model.Side(side).Picked(side == ContainerSide.Source ? _sourceVisible : _packVisible);
            if (picked is not { } item)
            {
                FillCells(ContainerSide.Source);
                FillCells(ContainerSide.Backpack);
                FillDetail();
                return;
            }

            if (item.IsContainer)
            {
                OpenNested(side, item);
                return;
            }

            if (Keyboard.Shift && BagModel.CanSplit(item))
            {
                AskSplitTransfer(side, item, byKey: WindowKeys.Pressing);
                return;
            }

            TransferItem(side, item, item.Look.Amount);
        }

        private void OnCellUsed(ContainerSide side, ItemCell cell)
        {
            if (cell.Serial == 0)
                return;
            // WindowKeys.Press sends two quick clicks on ItemCell (Clicked then Used): avoid sending the action twice.
            ulong now = Godot.Time.GetTicksMsec();
            if (_lastTransferSerial == cell.Serial && now - _lastTransferAt < TransferGuardMs)
                return;

            _model.Select(side, cell.Serial);
            BagItem? picked = _model.Side(side).Picked(side == ContainerSide.Source ? _sourceVisible : _packVisible);
            if (picked is { } item)
            {
                if (item.IsContainer)
                    OpenNested(side, item);
                else
                    TransferItem(side, item, item.Look.Amount);
            }
        }

        private void OnCellDragged(ContainerSide side, ItemCell cell)
        {
            if (cell.Serial == 0)
                return;
            _model.Select(side, cell.Serial);
            BagItem? picked = _model.Side(side).Picked(side == ContainerSide.Source ? _sourceVisible : _packVisible);
            if (Keyboard.Shift && picked is { } item && BagModel.CanSplit(item))
            {
                AskSplitDrag(item, byKey: false);
                return;
            }
            if (Hand.Take(cell.Serial))
            {
                _model.Held = Hand.Item;
                _model.HeldName = Hand.Look.Name;
                Fill();
            }
        }

        private void OpenNested(ContainerSide side, BagItem item)
        {
            if (!_model.Side(side).Open(item.Look.Serial))
                return;
            MarkAction(item.Look.Serial);
            if (Client.Game?.UO?.World is { InGame: true } world && !item.Opened)
                AskOpen(world, item.Look.Serial);
            Fill();
            WindowKeys.GoSoon(this);
        }

        private void OpenSelected()
        {
            if (_model.Picked(_sourceVisible, _packVisible) is var (side, item) && item.IsContainer)
                OpenNested(side, item);
        }

        private void TransferSelected()
        {
            if (_model.Picked(_sourceVisible, _packVisible) is var (side, item))
                TransferItem(side, item, item.Look.Amount);
        }

        private void SplitSelected()
        {
            if (_model.Picked(_sourceVisible, _packVisible) is var (side, item) && BagModel.CanSplit(item))
                AskSplitTransfer(side, item, byKey: WindowKeys.Pressing);
        }

        private void ActionsSelected()
        {
            if (_model.Picked(_sourceVisible, _packVisible) is var (_, item))
                WorldFocus.ActionsOf(item.Look.Serial, byKey: WindowKeys.Pressing);
        }

        private void TakeSelected()
        {
            if (_model.Picked(_sourceVisible, _packVisible) is not var (_, item) || Hand.Full)
                return;
            if (Hand.Take(item.Look.Serial))
            {
                _model.Held = Hand.Item;
                _model.HeldName = Hand.Look.Name;
                Fill();
            }
        }

        private void AskSplitTransfer(ContainerSide side, BagItem item, bool byKey)
        {
            string title = string.IsNullOrWhiteSpace(item.Look.Name) ? "Mover quantos?" : $"Mover {item.Look.Name}";
            AmountPane pane = AmountPane.Ask(title, item.Look.Amount, taken =>
            {
                TransferItem(side, item, taken);
            }, does: "Mover");
            if (byKey)
                WindowKeys.GoSoon(pane);
        }

        private void AskSplitDrag(BagItem item, bool byKey)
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

        private void TransferItem(ContainerSide from, BagItem item, int amount)
        {
            uint targetBag = _model.TargetBag(from);
            World world = Client.Game?.UO?.World;
            if (world is not { InGame: true } || targetBag == 0 || Hand.Full)
                return;

            int qty = Math.Clamp(amount, 1, Math.Min(item.Look.Amount, ushort.MaxValue));
            MarkAction(item.Look.Serial);

            // Send pickup + drop and wait for the shard to confirm the move before redrawing it elsewhere.
            if (GameActions.PickUp(world, item.Look.Serial, 0, 0, qty))
                GameActions.DropItem(item.Look.Serial, 0xFFFF, 0xFFFF, 0, targetBag);

            FillCells(ContainerSide.Source);
            FillCells(ContainerSide.Backpack);
            FillDetail();
        }

        private void MarkAction(uint serial)
        {
            _lastTransferSerial = serial;
            _lastTransferAt = Godot.Time.GetTicksMsec();
        }

        private bool DropInto(uint bag)
        {
            if (Hand.Item == 0 || bag == 0)
                return false;
            if (Hand.Into(bag))
            {
                _model.Held = 0;
                _model.HeldName = "";
                Fill();
                return true;
            }
            return false;
        }

        private bool DropOnto(uint there, uint bag)
        {
            if (Hand.Item == 0 || bag == 0)
                return false;
            if (Hand.Onto(there, bag))
            {
                _model.Held = 0;
                _model.HeldName = "";
                Fill();
                return true;
            }
            return false;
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

        // --- helpers -------------------------------------------------------------------------------

        private void AskOpen(World world, uint serial)
        {
            ulong now = Godot.Time.GetTicksMsec();
            if (_askedOpen.TryGetValue(serial, out ulong asked) && now - asked < OpenRetryMs)
                return;
            _askedOpen[serial] = now;
            GameActions.DoubleClick(world, serial);
        }

        private static bool InContainer(World world, uint serial, uint root)
        {
            for (int depth = 0; depth < MaxDepth && serial != 0; depth++)
            {
                if (serial == root)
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

        private static ItemCell FirstVisible(List<ItemCell> cells) => cells.FirstOrDefault(c => c.Visible);

        private bool IsEdgeCell(ItemCell cell, List<ItemCell> cells, bool right)
        {
            Rect2 rect = cell.GetGlobalRect();
            float band = ItemCell.Side * Scale * 0.6f;
            return !cells.Any(other => other.Visible && other != cell
                && MathF.Abs(other.GetGlobalRect().GetCenter().Y - rect.GetCenter().Y) < band
                && (right ? other.GetGlobalRect().Position.X > rect.Position.X : other.GetGlobalRect().Position.X < rect.Position.X));
        }

        private bool IsBottomCell(ItemCell cell, List<ItemCell> cells)
        {
            Rect2 rect = cell.GetGlobalRect();
            float step = ItemCell.Side * Scale * 0.5f;
            return !cells.Any(other => other.Visible && other != cell
                && other.GetGlobalRect().Position.Y > rect.Position.Y + step);
        }

        private static ItemCell SameRowCell(ItemCell from, List<ItemCell> targetCells)
        {
            float y = from.GetGlobalRect().GetCenter().Y;
            ItemCell best = null;
            float least = float.MaxValue;
            foreach (ItemCell cell in targetCells)
            {
                if (!cell.Visible)
                    continue;
                float dy = MathF.Abs(cell.GetGlobalRect().GetCenter().Y - y);
                if (dy < least)
                {
                    least = dy;
                    best = cell;
                }
            }
            return best;
        }

        private Control PrimaryAction()
        {
            if (_openBtn is { Visible: true, Disabled: false })
                return _openBtn;
            if (_transferBtn is { Visible: true, Disabled: false })
                return _transferBtn;
            if (_actionsBtn is { Visible: true, Disabled: false })
                return _actionsBtn;
            return null;
        }

        private bool IsActionButton(Control control) =>
            control == _openBtn || control == _transferBtn || control == _splitBtn || control == _actionsBtn || control == _takeBtn;
    }
}
