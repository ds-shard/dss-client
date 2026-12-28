// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Agent.Capabilities;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Game.UI.Gumps;
using GUO.Input;
using GUO.Input.Touch;
using GUO.Network;

namespace GUO.Dss.Ui
{
    /// <summary>What a merchant sells, or what they would buy: a list to search, how many of each, and what it comes to.</summary>
    internal static class ShopWindow
    {
        /// <summary>
        /// Opens over a <see cref="ShopGump"/> of the client's. That one stays, out of sight, and so this
        /// says false: the packet handlers go on filling and closing it (the wares come after the window,
        /// the shard's names later still, and a shop is shut by whoever finds its gump), and our window
        /// shows what is in it.
        /// </summary>
        public static bool Instead(Gump classic)
        {
            if (classic is not ShopGump shop || Client.Game?.UO?.World is not { InGame: true })
                return false;
            shop.IsVisible = false;
            ShopPane.For(shop);
            return false;
        }

        /// <summary>Opens with things made up, for <c>tools/dss_ui</c>.</summary>
        public static ShardPane Sample()
        {
            var pane = new ShopPane(null) { Name = "DssShop" };
            pane.Build();
            return pane;
        }
    }

    internal sealed partial class ShopPane : ShardPane
    {
        private const int Wide = 900, High = 520, Margin = 16, OrderWide = 306;
        private const double ReadEvery = 0.25;

        /// <summary>
        /// How long an empty shop may stand. The client makes one for the prices, which goes away by
        /// itself, and another for the wares.
        /// </summary>
        private const ulong EmptyMs = 1000;

        private readonly ShopModel _model = new();
        private readonly List<WareRow> _rows = new();
        private readonly List<ListRow> _lines = new();

        private ShopGump _shop;
        private MessageManager _heard;
        private bool _filled, _entered;
        private ulong _since;
        private double _read;
        private string _hinted;
        private WareRow _last;

        private Label _title, _merchant, _count, _orderHeading, _total, _gold, _notice;
        private LineEdit _search;
        private Button _close, _clear, _send;
        private VBoxContainer _list, _order, _none, _nothing;
        private Label _noneHead, _noneWhy;
        private ScrollContainer _listScroll, _orderScroll;
        private HFlowContainer _hints;

        public ShopPane(ShopGump shop) => Take(shop);

        /// <summary>The window of a shop: the open one when it is the same merchant's, else a new one.</summary>
        public static void For(ShopGump shop)
        {
            if (Front<ShopPane>(_ => true) is { } open)
            {
                if (open._shop.LocalSerial == shop.LocalSerial && open._shop.IsBuyGump == shop.IsBuyGump)
                {
                    open.Take(shop);
                    return;
                }
                open.Remove();
            }
            new ShopPane(shop) { Name = "DssShop" }.Build();
        }

        private void Take(ShopGump shop)
        {
            if (shop == null)
                return;
            _shop = shop;
            (_filled, _since) = (false, Godot.Time.GetTicksMsec());
            _read = ReadEvery; // the wares come within this frame
            if (_heard == null)
            {
                _heard = shop.World.MessageManager;
                _heard.MessageReceived += Heard;
            }
        }

        private void Heard(object sender, MessageEventArgs said)
        {
            if (said.Parent != null && said.Parent.Serial == _shop.LocalSerial)
                _model.Heard(said.Text, Godot.Time.GetTicksMsec());
        }

        // --- what a pane is ---------------------------------------------------------------------------

        protected override IEnumerable<Control> Controls
        {
            get
            {
                if (_send == null)
                    yield break;
                yield return _search;
                yield return _close;
                foreach (WareRow row in _rows)
                    foreach (Control part in row.Parts)
                        yield return part;
                yield return _listScroll.GetVScrollBar();
                foreach (ListRow line in _lines)
                    yield return line;
                yield return _orderScroll.GetVScrollBar();
                yield return _clear;
                yield return _send;
            }
        }

        public override LineEdit Finder => _search;

        public override Control Start => _rows.FirstOrDefault(row => row.Visible)?.Line ?? (Control) _search;

        public override Control Toward(Control from, int dx, int dy)
        {
            if (_rows.Find(row => row.Visible && row.Parts.Contains(from)) is { } on)
            {
                int column = Array.IndexOf(on.Parts, from);
                if (dx != 0)
                {
                    // A part that cannot be pressed, such as the minus of a ware nobody wants, is stepped over.
                    for (int next = column + dx; next >= 0 && next < on.Parts.Length; next += dx)
                        if (!on.Parts[next].Disabled)
                            return on.Parts[next];
                    return dx < 0 ? from : _lines.Find(line => line.Visible) ?? (_send.Disabled ? from : _send);
                }
                int at = _rows.IndexOf(on) + dy;
                if (at < 0)
                    return _search;
                if (at >= _rows.Count || !_rows[at].Visible)
                    return Foot() ?? from;
                BaseButton there = _rows[at].Parts[column];
                return there.Disabled ? _rows[at].Line : there;
            }
            if (from is ListRow ordered && _lines.IndexOf(ordered) is >= 0 and int order)
            {
                if (dx < 0)
                    return LastRow();
                if (dx > 0)
                    return from;
                order += dy;
                return order < 0 ? _close : order < _lines.Count && _lines[order].Visible ? _lines[order] : Foot() ?? from;
            }
            if (from == _search || from == _close)
                return dy > 0 ? LastRow() : dy < 0 ? from : null;
            if (from == _clear || from == _send)
                return dy > 0 ? from : dy < 0 ? _lines.FindLast(line => line.Visible) ?? LastRow() : null;
            return null;
        }

        private Control Foot() => !_send.Disabled ? _send : !_clear.Disabled ? _clear : null;

        /// <summary>The ware the keyboard was on last, to come back to it.</summary>
        private Control LastRow() => (_last is { Visible: true } ? _last : _rows.Find(row => row.Visible))?.Line;

        public override void Stood(Control on)
        {
            if (_rows.Find(row => row.Parts.Contains(on)) is { } row)
                _last = row;
        }

        protected override void CloseByPlayer()
        {
            if (_model.ClearSearch())
                Fill();
            else
                Remove();
        }

        protected override void Moved(Compat.Point at) { }

        protected override void Removed()
        {
            if (_heard != null)
                _heard.MessageReceived -= Heard;
            if (_shop is { IsDisposed: false })
                _shop.Dispose();
        }

        public override void _Process(double delta)
        {
            base._Process(delta);
            if (Gone)
                return;
            if (_shop != null)
            {
                bool waits = !_filled && Godot.Time.GetTicksMsec() - _since < EmptyMs;
                if (_shop.IsDisposed && !waits || _shop.World.Mobiles.Get(_shop.LocalSerial) is not { IsDestroyed: false })
                {
                    Remove();
                    return;
                }
            }
            _read += delta;
            if (_read >= ReadEvery)
                Refresh();
        }

        // --- how it is made ------------------------------------------------------------------------------

        public void Build()
        {
            var card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            VBoxContainer all = Kit.Parts.Column(6);

            HBoxContainer head = Kit.Parts.Row(8);
            _title = GameFont.Name("");
            _title.AddThemeColorOverride("font_color", UoTheme.Ink);
            // The letters of a window's name run a little past the width they report.
            head.AddChild(Padded(_title, right: 8));
            _merchant = Kit.Parts.Text("");
            _merchant.ClipText = true;
            _merchant.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _merchant.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _merchant.CustomMinimumSize = new Vector2(80, 0);
            head.AddChild(_merchant);
            _search = new LineEdit { PlaceholderText = "Procurar...", MaxLength = 40, CustomMinimumSize = new Vector2(230, 0) };
            _search.TextChanged += looked =>
            {
                _model.Search = looked;
                Fill();
            };
            _search.TextSubmitted += _ =>
            {
                _search.ReleaseFocus();
                WindowKeys.GoSoon(this);
            };
            head.AddChild(_search);
            head.AddChild(_close = Kit.Parts.Press("Fechar", Remove, 70));
            all.AddChild(head);

            HBoxContainer body = Kit.Parts.Row(8);
            body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            VBoxContainer left = Kit.Parts.Column(4);
            left.AddChild(_count = Kit.Parts.Text("", UoTheme.Muted));
            _list = Kit.Parts.Column(0);
            left.AddChild(_listScroll = Kit.Parts.Scroll(Padded(_list, right: 6)));
            _none = Kit.Parts.Empty("Nada aqui.", " ");
            (_noneHead, _noneWhy) = ((Label) _none.GetChild(0), (Label) _none.GetChild(1));
            left.AddChild(_none);
            body.AddChild(Kit.Parts.Sheet(Padded(left, 6, 6, 2, 4)));

            VBoxContainer right = Kit.Parts.Column(4);
            right.AddChild(_orderHeading = Kit.Parts.Heading(""));
            _order = Kit.Parts.Column(0);
            right.AddChild(_orderScroll = Kit.Parts.Scroll(Padded(_order, right: 6)));
            _nothing = Kit.Parts.Empty("Nada escolhido.", "Use + ou clique numa mercadoria.");
            right.AddChild(_nothing);
            body.AddChild(Kit.Parts.Sheet(Padded(right, 6, 6, 2, 4), OrderWide));
            all.AddChild(body);

            HBoxContainer foot = Kit.Parts.Row(8);
            VBoxContainer sums = Kit.Parts.Column(0);
            HBoxContainer money = Kit.Parts.Row(24);
            _total = Kit.Parts.Text("");
            _total.AddThemeFontOverride("font", GameFont.Bold.Open());
            _gold = Kit.Parts.Text("");
            money.AddChild(_total);
            money.AddChild(_gold);
            sums.AddChild(money);
            // Two lines of room, so that the window does not jump when the merchant has much to say.
            _notice = Kit.Parts.Prose("");
            _notice.CustomMinimumSize = new Vector2(1, 36);
            _notice.MaxLinesVisible = 2;
            _notice.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            sums.AddChild(_notice);
            foot.AddChild(sums);
            foot.AddChild(_clear = Kit.Parts.Press("Limpar", ClearOrder, 84));
            foot.AddChild(_send = Kit.Parts.Press("", Send, 110));
            foreach (Button button in new[] { _clear, _send })
                button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            all.AddChild(foot);

            all.AddChild(_hints = Kit.Parts.Grid(12));
            card.AddChild(all);

            Vector2 room = Screen * ClientToArt;
            var size = new Vector2I(Math.Min(Wide, (int) room.X - Margin), Math.Min(High, (int) room.Y - Margin));
            card.Size = size;
            Show(card, size, Centred(size));
            Refresh();
        }

        private static MarginContainer Padded(Control held, int left = 0, int right = 0, int top = 0, int bottom = 0)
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

        private void Refresh()
        {
            _read = 0;
            if (_shop == null)
                _model.Sample();
            else if (!_shop.IsDisposed)
                ReadShop();
            _model.Pass(Godot.Time.GetTicksMsec());
            if (_model.State == OrderState.Settled)
            {
                Remove();
                return;
            }
            Fill();
            if (_filled && !_entered)
            {
                _entered = true;
                WindowKeys.GoSoon(this);
            }
        }

        private void ReadShop()
        {
            World world = _shop.World;
            var wares = _shop.Wares.Select(ware => ReadWare(world, ware)).ToList();
            _filled |= wares.Count > 0;
            string merchant = world.Mobiles.Get(_shop.LocalSerial)?.Name?.Trim();
            _model.Read(_shop.IsBuyGump ? ShopKind.Buy : ShopKind.Sell, merchant, world.Player?.Gold ?? 0, wares);
        }

        private static Ware ReadWare(World world, (uint Serial, ushort Graphic, ushort Hue, int Amount, uint Price, string Name) ware)
        {
            // An animal of the stables has a body where a thing has a picture, and the names are other ones too.
            bool animal = SerialHelper.IsMobile(ware.Serial);
            ref GUO.Assets.StaticTiles tile = ref Client.Game.UO.FileManager.TileData.StaticData[ware.Graphic];
            string name = ware.Name?.Trim() ?? "";
            if (world.OPL.TryGetNameAndData(ware.Serial, out string told, out _) && !string.IsNullOrWhiteSpace(told))
                name = told.Trim();
            else if (animal && (name.Length == 0 || name == tile.Name))
                name = MobNames.Get(ware.Graphic);
            if (name.Length > 0)
                name = char.ToUpperInvariant(name[0]) + name[1..];
            return new Ware(new ItemLook(ware.Serial, animal ? (ushort) 0 : ware.Graphic, ware.Hue, tile.IsPartialHue, ware.Amount, name), ware.Price, animal);
        }

        private void Fill()
        {
            if (_send == null)
                return;
            bool open = _model.State == OrderState.Open;
            Say(_title, _model.Title);
            Say(_merchant, _model.Merchant);
            if (_search.Text != _model.Search)
                _search.Text = _model.Search;

            IReadOnlyList<Ware> wares = _model.Visible();
            Say(_count, _model.CountText(wares.Count));
            _listScroll.Visible = wares.Count > 0;
            _none.Visible = wares.Count == 0;
            Say(_noneHead, _model.Searching ? "Nenhuma mercadoria encontrada." : "Esperando as mercadorias...");
            Say(_noneWhy, _model.Searching ? "Limpe a busca para ver tudo." : " ");
            Kit.Parts.Fill(_list, _rows, wares, () => new WareRow(Ask, Add), (row, ware) =>
                row.Fill(ware, _model.Wanted(ware.Look.Serial), _model.StockText(ware), open));

            IReadOnlyList<OrderLine> order = _model.Order();
            Say(_orderHeading, _model.OrderHeading);
            _orderScroll.Visible = order.Count > 0;
            _nothing.Visible = order.Count == 0;
            Kit.Parts.Fill(_order, _lines, order, MakeLine, (line, ordered) =>
            {
                line.Fill(new RowText(ordered.Ware.Look.Name, Words.Number(ordered.Cost), $"{Words.Number(ordered.Amount)} × {Words.Number(ordered.Ware.Price)}"),
                    look: ordered.Ware.Look);
                line.Disabled = !open;
            });

            Say(_total, _model.TotalText);
            Say(_gold, _model.GoldText);
            Say(_notice, _model.Notice());
            Say(_send, _model.Title);
            _send.Disabled = !_model.CanSend;
            _clear.Disabled = !open || order.Count == 0;
            FillHints();
        }

        private ListRow MakeLine()
        {
            ListRow line = null;
            line = new ListRow(() => Ask(line.Serial));
            return line;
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

        private void FillHints()
        {
            var hints = new[]
            {
                ("Clique/Enter", "Escolher quantos"), ("Shift", "com + ou -: tudo ou nada"), ("Esc", _model.Searching ? "Limpar busca" : "Fechar"),
            };
            string all = string.Join('\n', hints);
            if (all == _hinted)
                return;
            _hinted = all;
            Kit.Parts.Clear(_hints);
            foreach ((string key, string does) in hints)
                _hints.AddChild(Kit.Parts.Hint(key, does));
        }

        // --- what the player does ------------------------------------------------------------------------------

        private void Add(uint serial, int by)
        {
            int all = Keyboard.Shift ? ushort.MaxValue : 1;
            _model.Want(serial, _model.Wanted(serial) + by * all);
            Fill();
        }

        /// <summary>Asks how many of a ware. Of a single one there is nothing to ask: it is taken, or put back.</summary>
        private void Ask(uint serial)
        {
            Ware ware = _model.All.Find(other => other.Look.Serial == serial);
            if (_model.State != OrderState.Open || ware.Look.Serial == 0)
                return;
            int wanted = _model.Wanted(serial);
            if (ware.Look.Amount <= 1)
            {
                _model.Want(serial, 1 - wanted);
                Fill();
                return;
            }
            bool byKey = WindowKeys.Pressing;
            AmountPane pane = AmountPane.Ask(ware.Look.Name, ware.Look.Amount, amount =>
            {
                _model.Want(serial, amount);
                if (!Gone)
                    Fill();
            }, first: Math.Max(1, wanted), does: "Escolher");
            if (byKey)
                WindowKeys.GoSoon(pane);
        }

        private void ClearOrder()
        {
            _model.ClearOrder();
            Fill();
        }

        /// <summary>Sends the order. The window stays until the shard closes it, pays, or the merchant says no.</summary>
        private void Send()
        {
            if (_shop is not { IsDisposed: false } || !_model.CanSend)
                return;
            Tuple<uint, ushort>[] order = _model.Request();
            _model.Sent(Godot.Time.GetTicksMsec());
            if (_shop.IsBuyGump)
                NetClient.Socket.Send_BuyRequest(_shop.LocalSerial, order);
            else
                NetClient.Socket.Send_SellRequest(_shop.LocalSerial, order);
            Fill();
        }

        /// <summary>A ware, and how many of it: less, the number itself, more.</summary>
        private sealed partial class WareRow : HBoxContainer
        {
            private readonly Button _less, _many, _more;

            public WareRow(Action<uint> ask, Action<uint, int> add)
            {
                MouseFilter = MouseFilterEnum.Ignore;
                AddThemeConstantOverride("separation", 3);
                Line = new ListRow(() => ask(Line.Serial));
                _less = Kit.Parts.Press("-", () => add(Line.Serial, -1), 28);
                _many = Kit.Parts.Press("0", () => ask(Line.Serial), 58);
                _more = Kit.Parts.Press("+", () => add(Line.Serial, 1), 28);
                Parts = new BaseButton[] { Line, _less, _many, _more };
                foreach (BaseButton part in Parts)
                {
                    part.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                    AddChild(part);
                }
                Kit.Parts.Tip(_less, "Um a menos (com Shift, nenhum)");
                Kit.Parts.Tip(_many, "Dizer quantos");
                Kit.Parts.Tip(_more, "Um a mais (com Shift, todos)");
            }

            public ListRow Line { get; }

            public BaseButton[] Parts { get; }

            public void Fill(Ware ware, int wanted, string stock, bool open)
            {
                Line.Fill(new RowText(ware.Look.Name, ShopModel.Coins(ware.Price), stock), picked: wanted > 0, look: ware.Look);
                Say(_many, Words.Number(wanted));
                Line.Disabled = _many.Disabled = !open;
                _less.Disabled = !open || wanted == 0;
                _more.Disabled = !open || wanted >= ware.Look.Amount;
            }
        }
    }
}
