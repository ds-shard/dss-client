// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Agent;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Input.Touch;
using GUO.Input;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// The one window with all that is the character's own: a rail of pages at its left, the open page beside
    /// it, and at its foot the keys that work there. Each page has a key that goes straight to it, Ctrl+Tab
    /// goes to the next, Escape goes back and in the end closes. On unless the player says no:
    /// <c>--no-panel</c> after <c>--</c>, or <c>DSS_PANEL=0</c>; then the client's own windows open.
    /// </summary>
    /// <remarks>
    /// The player can take a page out of it (<see cref="Detach"/>). Then it has a window of its own, which is
    /// another of these with that page only, and no rail. A page is in one of the two, never in both, for
    /// there is one of each (<see cref="PanelBook"/>).
    /// </remarks>
    internal sealed partial class GamePanel : ShardPane
    {
        private const int Wide = PanelSizeModel.FullWide, High = PanelSizeModel.FullHigh, RailWidth = 124, SignWide = 32, MenuWide = 68, Margin = 16, Apart = 6;

        /// <summary>A screen narrower than this, in client pixels, has the menu of pages put away at first.</summary>
        private const int Tablet = 900;

        /// <summary>How often a page reads the world, in seconds: the client tells nobody when something changes in it.</summary>
        private const double ReadEvery = 0.25;

        private const string PageKept = "painel.pagina", XKept = "painel.x", YKept = "painel.y", RailMinKept = "painel.menu_min", PanelMinKept = "painel.minimizado", CompactKept = "painel.compacto", LayoutsKept = "layouts";

        private static bool? _on;

        /// <summary>Whether there is a panel. An agent reads the client's own windows, and a touch screen has its own.</summary>
        public static bool On => _on ??= Suits && PlayerOption.Read(
            OS.GetCmdlineUserArgs(),
            "panel",
            System.Environment.GetEnvironmentVariable("DSS_PANEL"),
            byDefault: !AgentOptions.Enabled);

        /// <summary>Whether the screen is large enough for a finger, where fingers are what there is.</summary>
        public static bool Suits
        {
            get
            {
                if (!TouchInput.Enabled || !OS.HasFeature("mobile"))
                    return true;
                Vector2I screen = DisplayServer.WindowGetSize();
                return FingerModel.Suits(screen.X, screen.Y, DisplayServer.ScreenGetDpi(), Client.Game?.DpiScale ?? 1);
            }
        }

        /// <summary>The panel itself, with the rail; or null.</summary>
        private static GamePanel Current => Front<GamePanel>(pane => pane._own == null);

        /// <summary>The panel or the page's own window, whichever shows a page; or null.</summary>
        private static GamePanel With(PageId id) => Front<GamePanel>(pane => pane._page?.Id == id);

        /// <summary>The page the player looks at, in the panel or in a window of its own, or null.</summary>
        public static PageId? Shown => Front<GamePanel>(_ => true)?._page.Id;

        /// <summary>Whether a page is on the screen, in the panel or in a window of its own.</summary>
        public static bool Shows(PageId id) => With(id) != null;

        /// <summary>The page this is the own window of, or null for the panel.</summary>
        private PageId? _own;

        private readonly List<RailTab> _rail = new();
        private readonly Dictionary<PageId, (Control Body, Control Head, Control Beside, Control Marks)> _built = new();
        private readonly Stack<PageId> _trail = new();

        /// <summary>The pages with things made up on them (<see cref="ShardPane.Staged"/>): once, or a step back would be undone.</summary>
        private readonly HashSet<PageId> _sampled = new();

        private PanelPage _page;
        private Label _name;
        private Button _close, _minimize, _compactBtn, _railHide, _railShow, _out;
        private Control _card, _gap;
        private HBoxContainer _foot;
        private Grip _grip;
        private bool _railHidden, _compact;
        private Vector2I _panelSize;
        private Control _bodies, _heads, _marks, _side, _all;
        private PanelContainer _sheet;
        private StyleBox _book;
        private HFlowContainer _hints;
        private VBoxContainer _always;
        private string _hinted;
        private double _since;
        private Vector2 _room;

        // --- opening and closing ------------------------------------------------------------------------

        /// <summary>Opens the panel on a page, or turns it to it.</summary>
        public static void Open(PageId id)
        {
            if (!On && Staged == null)
                return;
            if (IsOut(id))
            {
                if (With(id) is { } own)
                    own.Raise();
                else
                    new GamePanel { Name = "DssPage", _own = id }.Build(id);
                return;
            }
            PanelDock.Dismiss();
            Remembered.Set(PanelMinKept, 0);
            if (Current is { } open)
            {
                open._trail.Clear();
                open.Raise();
                open.Turn(id);
                if (InputMode.Current == InputKind.Gamepad)
                    WindowKeys.GoSoon(open);
            }
            else
            {
                new GamePanel { Name = "DssPanel" }.Build(id);
            }
        }

        /// <summary>Goes from one page to another that has more to say of the same thing: Escape comes back.</summary>
        public static void Follow(PageId id)
        {
            if (Current is not { } open || open._page.Id == id || IsOut(id))
            {
                Open(id);
                return;
            }
            open._trail.Push(open._page.Id);
            open.Turn(id);
        }

        /// <summary>Opens the panel where the player left it, or closes it.</summary>
        public static void Toggle()
        {
            if (Current is { } open)
                open.Remove();
            else
                Open(Last);
        }

        public static void Shut()
        {
            PanelDock.Dismiss();
            Current?.Remove();
        }

        /// <summary>Closes what a page is in.</summary>
        public static void Shut(PageId id)
        {
            if (IsOut(id))
                With(id)?.Remove();
            else
                Shut();
        }

        // --- a page in a window of its own ---------------------------------------------------------------

        private static string Kept(PageId id, string what) => $"janela.{PanelMap.Slug(id)}.{what}";

        /// <summary>
        /// Whether a page opens in a window of its own. The map does from the start: one looks at it while
        /// doing something else.
        /// </summary>
        public static bool IsOut(PageId id) => Remembered.Get(Kept(id, "solta"), id == PageId.Map && (Staged == null || AsPlayed) ? 1 : 0) != 0;

        /// <summary>Whether a staged map has a window of its own, as in the game: <c>tools/dss_ui</c> draws it in the panel too.</summary>
        internal static bool AsPlayed { get; set; }

        /// <summary>Takes a page out of the panel, to a place in client pixels or to where it was last.</summary>
        private static GamePanel Detach(PageId id, Compat.Point? at = null)
        {
            Remembered.Set(Kept(id, "solta"), 1);
            if (at is { } place)
            {
                Remembered.Set(Kept(id, "x"), place.X);
                Remembered.Set(Kept(id, "y"), place.Y);
            }
            if (Current is { } panel)
            {
                // With the page the player looked at, the panel has done what it was opened for.
                if (panel._page.Id == id)
                    panel.Remove();
                else
                    panel.Forget(id);
            }
            Open(id);
            return With(id);
        }

        /// <summary>Where things of the panel and of a page's own window are, in device pixels, for <see cref="WindowDrill"/>.</summary>
        internal static Rect2? PlaceOf(PageId id, string what = "") => With(id) is not { } pane ? null : what switch
        {
            "aba" => pane.Where(pane._rail.First(tab => tab.Id != id && tab.Id == PageId.Map)),
            "nome" => pane.Where(pane._name),
            "canto" => pane.Where(pane._grip),
            "menu" => pane.Where(pane._railShow.IsVisibleInTree() ? pane._railShow : pane._railHide),
            "pagina" => pane.Where(pane._sheet),
            "voltar" => pane.Where(pane._out),
            _ => pane.Bounds,
        };

        /// <summary>Where the name of a page is in the menu, in device pixels, or null while the menu is away.</summary>
        internal static Rect2? TabOf(PageId id) => Current is { RailStands: true } panel ? panel.Where(panel._rail.First(tab => tab.Id == id)) : null;

        /// <summary>A page in a window of its own, for <c>tools/dss_ui</c>.</summary>
        internal static ShardPane Alone(PageId id, bool least)
        {
            Sized(id, least);
            Detach(id);
            Unset(id);
            return With(id);
        }

        /// <summary>Whether the panel opens in its compact form, for <c>tools/dss_ui</c>.</summary>
        internal static void Tight(bool compact) => Remembered.Set(CompactKept, compact ? 1 : 0);

        /// <summary>The compact panel with its menu unfolded, for <c>tools/dss_ui</c>.</summary>
        internal static ShardPane TightWithMenu()
        {
            Tight(true);
            Open(PageId.Party);
            Tight(false);
            Current.Menu(true);
            return Current;
        }

        /// <summary>Forgets whether a page was taken out of the panel, for <c>tools/dss_ui</c>.</summary>
        internal static void Unset(PageId id) => Remembered.Set(Kept(id, "solta"), "");

        internal static void Sized(PageId id, bool least)
        {
            WindowSize size = WindowSize.Of(id);
            Remembered.Set(Kept(id, "largura"), least ? size.LeastWide : size.Wide);
            Remembered.Set(Kept(id, "altura"), least ? size.LeastHigh : size.High);
        }

        /// <summary>Puts a page back into the panel, and opens the panel on it.</summary>
        private static void Attach(PageId id)
        {
            With(id)?.Remove();
            Remembered.Set(Kept(id, "solta"), 0);
            Open(id);
        }

        /// <summary>Lets go of what was made of a page that is not here any more.</summary>
        private void Forget(PageId id)
        {
            if (!_built.Remove(id, out (Control Body, Control Head, Control Beside, Control Marks) made))
                return;
            PanelBook.Of(id).Closed();
            foreach (Control part in new[] { made.Body, made.Head, made.Beside, made.Marks })
            {
                part?.GetParent().RemoveChild(part);
                part?.QueueFree();
            }
        }

        protected override ShardPane PulledOff(Control on, Vector2 to)
        {
            if (_own != null || on is not RailTab tab || IsOut(tab.Id) || _side.GetGlobalRect().Grow(8).HasPoint(Inside(to)))
                return null;
            float dpi = Math.Max(0.01f, Bounds.Size.X / Math.Max(1, Size.X));
            return Detach(tab.Id, new Compat.Point((int) (to.X / dpi) - 60, (int) (to.Y / dpi) - 40));
        }

        protected override Control Corner => _grip;

        protected override void Stretched(Vector2I size)
        {
            Vector2 screen = Screen;
            (int wide, int high) = WindowSize.Of(_page.Id).Fit(size.X, size.Y, (int) screen.X, (int) screen.Y);
            if (Size.X == wide && Size.Y == high)
                return;
            _panelSize = new Vector2I(wide, high);
            _card.Size = _panelSize;
            Resize(_panelSize);
            ApplyRail();
            _page.Fit(_room.X);
            _stretched = true;
        }

        private bool _stretched;

        /// <summary>Loads this character's named layout presets, logging and falling back to default if damaged.</summary>
        public static LayoutPresetStore LoadPresets()
        {
            var store = new LayoutPresetStore();
            string raw = Remembered.Get(Remembered.Mine(LayoutsKept));
            if (!store.TryLoad(raw, out string warning) && !string.IsNullOrEmpty(warning))
                GUO.Utility.Logging.Log.Warn(warning);
            return store;
        }

        public static void SavePresets(LayoutPresetStore store) =>
            Remembered.Set(Remembered.Mine(LayoutsKept), store.ToJson());

        public static LayoutPreset CapturePreset(string name)
        {
            Vector2 screen = Screen;
            var panel = new PanelPlacement(
                Remembered.Get(XKept, LayoutPresetStore.Default.Panel.X),
                Remembered.Get(YKept, LayoutPresetStore.Default.Panel.Y),
                Open: Current != null,
                Page: Current?._page.Id ?? Last,
                Compact: Remembered.Get(CompactKept, 0) != 0,
                RailHidden: Remembered.Get(RailMinKept, 0) != 0,
                ShowOpponent: GUO.Dss.Hud.OpponentView.Enabled,
                ShowEffects: GUO.Dss.Hud.EffectsView.Enabled,
                DockX: Remembered.Get("painel.dock.x", 12),
                DockY: Remembered.Get("painel.dock.y", 40),
                Windows: PanelMap.All.Where(entry => IsOut(entry.Id)).Select(entry => WindowOf(entry.Id)).ToList());
            return new LayoutPreset(name, Math.Max(1, (int) screen.X), Math.Max(1, (int) screen.Y), panel);
        }

        /// <summary>Where a page's own window is, or was last.</summary>
        private static WindowPlacement WindowOf(PageId id)
        {
            WindowSize size = WindowSize.Of(id);
            return new WindowPlacement(id, With(id) != null, Remembered.Get(Kept(id, "x"), -1), Remembered.Get(Kept(id, "y"), -1),
                Remembered.Get(Kept(id, "largura"), size.Wide), Remembered.Get(Kept(id, "altura"), size.High));
        }

        /// <summary>Applies a saved layout locally: only moves, opens or shuts our own windows.</summary>
        public static void ApplyPreset(LayoutPreset preset)
        {
            if (preset?.Panel is not { } p)
                return;
            Vector2 screen = Screen;
            int winW = p.Compact ? PanelSizeModel.CompactWide : Wide;
            int winH = p.Compact ? PanelSizeModel.CompactHigh : High;
            (int x, int y) = LayoutPresetStore.ClampWindow(p.X, p.Y, winW, winH, preset.ScreenWidth, preset.ScreenHeight, (int) screen.X, (int) screen.Y);
            (int dx, int dy) = LayoutPresetStore.ClampWindow(p.DockX, p.DockY, 144, 36, preset.ScreenWidth, preset.ScreenHeight, (int) screen.X, (int) screen.Y);

            Remembered.Set(XKept, x);
            Remembered.Set(YKept, y);
            Remembered.Set(CompactKept, p.Compact ? 1 : 0);
            Remembered.Set(RailMinKept, p.RailHidden ? 1 : 0);
            Remembered.Set(PageKept, p.Page.ToString());
            Remembered.Set("painel.dock.x", dx);
            Remembered.Set("painel.dock.y", dy);
            GUO.Dss.Hud.OpponentView.Enabled = p.ShowOpponent;
            GUO.Dss.Hud.EffectsView.Enabled = p.ShowEffects;

            Shut();
            foreach (PanelMap.Entry entry in PanelMap.All)
            {
                if (IsOut(entry.Id))
                    With(entry.Id)?.Remove();
                // A layout from before pages had windows says nothing of them: they stay as they are, shut.
                if (p.Windows == null)
                    continue;
                WindowPlacement own = p.Windows.FirstOrDefault(window => window.Page == entry.Id);
                Remembered.Set(Kept(entry.Id, "solta"), own != null ? 1 : 0);
                if (own == null)
                    continue;
                (int ownX, int ownY) = LayoutPresetStore.ClampWindow(own.X, own.Y, own.Wide, own.High, preset.ScreenWidth, preset.ScreenHeight, (int) screen.X, (int) screen.Y);
                Remembered.Set(Kept(entry.Id, "x"), own.X < 0 ? -1 : ownX);
                Remembered.Set(Kept(entry.Id, "y"), own.Y < 0 ? -1 : ownY);
                Remembered.Set(Kept(entry.Id, "largura"), own.Wide);
                Remembered.Set(Kept(entry.Id, "altura"), own.High);
            }
            if (p.Open)
                Open(p.Page);
            foreach (WindowPlacement own in p.Windows ?? Array.Empty<WindowPlacement>())
                if (own.Open)
                    Open(own.Page);
        }

        /// <summary>The page the panel was left on, or the first that is in it.</summary>
        private static PageId Last => Enum.TryParse(Remembered.Get(PageKept), out PageId id) && Enum.IsDefined(id) && !IsOut(id) ? id
            : In.DefaultIfEmpty(PanelMap.All[0].Id).First();

        /// <summary>The pages that are in the panel, and in no window of their own.</summary>
        private static IReadOnlyList<PageId> In => PanelMap.All.Select(entry => entry.Id).Where(id => !IsOut(id)).ToList();

        /// <summary>Takes a key that is about a page (<see cref="PanelMap.Of"/>). False leaves it to what it did before there was a panel.</summary>
        public static bool Press(KeyAction action)
        {
            if (!On || PanelMap.Of(action) is not PageId id || PanelBook.Of(id) is not { } page || !page.Answers(action))
                return false;
            // The key closes what it opened, but a window that others cover comes to the front first.
            if (With(id) is { } open && page.Shows(action) && (open._own == null || !open.Covered))
            {
                open.Remove();
                return true;
            }
            page.Turn(action);
            if (With(id) == null)
                WindowKeys.Expect();
            Open(id);
            if (With(id) is { } now)
                WindowKeys.GoSoon(now);
            return true;
        }

        /// <summary>Ctrl+Tab: the next page, or with Shift the one before. It opens the panel when it is shut.</summary>
        public static bool Step(int by)
        {
            if (!On && Staged == null)
                return false;
            if (Current is { } open)
            {
                open._trail.Clear();
                open.Turn(PanelMap.Next(open._page.Id, by, In));
            }
            else
            {
                WindowKeys.Expect();
                Open(Last);
            }
            if (Current is { } now)
                WindowKeys.GoSoon(now);
            return true;
        }

        /// <summary>Ctrl+M: toggles between the full panel and its compact form (issue #135).</summary>
        public static bool ToggleCompact()
        {
            if (!On && Staged == null)
                return false;
            if (Current == null && Staged == null)
                return false;
            bool next = Remembered.Get(CompactKept, 0) == 0;
            Remembered.Set(CompactKept, next ? 1 : 0);
            if (Current is { } open)
            {
                PageId id = open._page.Id;
                open.Remove();
                Open(id);
            }
            return true;
        }

        /// <summary>Ctrl+F: the search of the open page. False when there is none.</summary>
        public static bool Look()
        {
            if (Active?._page.Search is not { } search)
                return false;
            search.GrabFocus();
            search.SelectAll();
            return true;
        }

        /// <summary>Puts the keyboard where the open page begins.</summary>
        public static void ToThePage()
        {
            if (Active is { } open)
                WindowKeys.GoSoon(open);
        }

        /// <summary>Whether the keyboard is in the panel itself, and not in a page's own window.</summary>
        public static bool Keyed => Front<GamePanel>(WindowKeys.IsIn) is { _own: null };

        /// <summary>Gives the page that the keyboard is in a key.</summary>
        public static bool Take(string key, bool shift, bool echo) =>
            Front<GamePanel>(WindowKeys.IsIn) is { } open && open._page.Key(key, shift, echo);

        /// <summary>What the player is at: where the keyboard is, else what is in front.</summary>
        private static GamePanel Active => Front<GamePanel>(WindowKeys.IsIn) ?? Front<GamePanel>(_ => true);

        // --- the pane ------------------------------------------------------------------------------------

        protected override IEnumerable<Control> Controls => _page.Controls
            .Where(control => control != null)
            .Concat(RailStands ? _rail.Append<Control>(_railHide) : new[] { _railShow })
            .Append(_out)
            .Concat(_own != null ? new Control[] { _grip } : new Control[] { _compactBtn, _minimize })
            .Append(_close);

        /// <summary>The rail, the page, its bookmarks and what stands between them are things of their own: around them is the world.</summary>
        protected override bool Covers(Vector2 at) =>
            new[] { _side.Visible ? _side : null, _sheet, _built[_page.Id].Beside, _built[_page.Id].Marks }.Any(part => part?.GetGlobalRect().HasPoint(at) == true);

        /// <summary>In the page, and not on the rail or on the button that closes it all.</summary>
        public override Control Start => _page.Start ?? Spots.FirstOrDefault(spot => _page.Controls.Contains(spot));

        public override Control Toward(Control from, int dx, int dy)
        {
            int at = _rail.IndexOf(from as RailTab);
            if (at < 0)
                return _page.Toward(from, dx, dy);
            if (dy != 0)
                return _rail[Math.Clamp(at + dy, 0, _rail.Count - 1)];
            return dx > 0 ? Start : from;
        }

        public override LineEdit Finder => _page.Search;

        public override void Stood(Control on)
        {
            if (on is not RailTab && !IsChrome(on))
                _page.Stood(on);
        }

        protected override bool RightClicked(Control on) => on is not RailTab && !IsChrome(on) && _page.RightClicked(on);

        private bool IsChrome(Control on) => on == _close || on == _minimize || on == _compactBtn || on == _railHide || on == _railShow || on == _out || on == _grip;

        /// <summary>
        /// Whether the menu of pages stands beside the page. A compact panel has it folded away, and unfolds
        /// it until a page is picked; a page's own window has none, and its button goes to the panel.
        /// </summary>
        private bool RailStands => _own == null && (_compact ? _unfolded : !_railHidden);

        /// <summary>The menu that a compact panel has unfolded is beside the page, and takes none of its room.</summary>
        private int Unfolded => _compact && _unfolded ? RailWide + Apart : 0;

        /// <summary>How wide the menu is: its letters may need more than it is given.</summary>
        private int RailWide => Math.Max(RailWidth, (int) MathF.Ceiling(_side.GetCombinedMinimumSize().X));

        private bool _unfolded;
        private int _pageAt;

        private void ApplyRail()
        {
            _side.Visible = RailStands;
            _railShow.Visible = !RailStands;
            _room = new Vector2(_panelSize.X - (RailStands && !_compact ? RailWide + Apart : 0) - Apart, _panelSize.Y);
            if (_own == null && !_compact)
                Remembered.Set(RailMinKept, _railHidden ? 1 : 0);
        }

        /// <summary>Shows the menu of pages, or puts it away.</summary>
        private void Menu(bool stands)
        {
            if (_own != null)
            {
                ToTheMenu();
                return;
            }
            bool keyed = WindowKeys.IsIn(this);
            if (_compact)
                Unfold(stands);
            else
                _railHidden = !stands;
            ApplyRail();
            Hint();
            if (keyed || WindowKeys.Pressing)
                WindowKeys.GoSoon(this);
        }

        /// <summary>The page stays where it is on the screen: the menu comes out to its left.</summary>
        private void Unfold(bool stands)
        {
            if (stands == _unfolded)
                return;
            // At the left edge the menu pushes the page aside, and it goes back unless the player moved it.
            int page = !stands && Place.X == 0 ? _pageAt : Place.X + Unfolded;
            _pageAt = page;
            _unfolded = stands;
            var size = new Vector2I(_panelSize.X + Unfolded, _panelSize.Y);
            _card.Size = size;
            Resize(size);
            MoveTo(new Compat.Point(Math.Max(0, page - Unfolded), Place.Y));
        }

        /// <summary>From a page's own window: the panel comes to the front, with the menu of pages in sight.</summary>
        private static void ToTheMenu()
        {
            if (Current == null)
                Open(Last);
            if (Current is not { } panel)
                return;
            panel.Raise();
            if (!panel.RailStands)
                panel.Menu(true);
            panel.GoKeyed();
        }

        private void Minimize()
        {
            PageId id = _page.Id;
            Remembered.Set(PanelMinKept, 1);
            Remove();
            PanelDock.Show(id);
        }

        protected override bool Dropped(Control on) => _page.Dropped(on);

        protected override void Moved(Compat.Point at)
        {
            if (_own is not PageId id)
            {
                Remembered.Set(XKept, at.X + Unfolded);
                Remembered.Set(YKept, at.Y);
                return;
            }
            // Let go of over the rail, it goes back where it came from.
            if (!_stretched && Current is { _side.Visible: true } panel && panel._side.GetGlobalRect().HasPoint(panel.Inside(Pointer)))
            {
                Attach(id);
                return;
            }
            Remembered.Set(Kept(id, "x"), at.X);
            Remembered.Set(Kept(id, "y"), at.Y);
            if (!_stretched)
                return;
            _stretched = false;
            Remembered.Set(Kept(id, "largura"), Size.X);
            Remembered.Set(Kept(id, "altura"), Size.Y);
            // A book and what stands beside a scroll are drawn for one size, so they are made again for this one.
            if (_page.InBook || _built[id].Beside != null)
            {
                Remove();
                Open(id);
            }
        }

        protected override void CloseByPlayer()
        {
            if (_compact && _unfolded)
                Menu(false);
            else if (_page.Back())
                Refresh();
            else if (_trail.TryPop(out PageId from) && !IsOut(from))
                Turn(from);
            else
                Remove();
        }

        protected override void Removed()
        {
            foreach (PageId id in _built.Keys)
                PanelBook.Of(id).Closed();
        }

        public override void _Process(double delta)
        {
            base._Process(delta);
            _since += delta;
            if (Gone || _since < ReadEvery)
                return;
            Refresh();
        }

        // --- what it is made of ---------------------------------------------------------------------------

        private void Build(PageId id)
        {
            // No ground of its own: the rail and the page are two things that lie over the world.
            var card = new MarginContainer { Theme = Guise.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            _card = card;
            HBoxContainer all = Parts.Row(Apart);
            _all = all;

            var side = new PanelContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(RailWidth, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            };
            side.AddThemeStyleboxOverride("panel", Guise.Night());
            VBoxContainer rail = Parts.Column(2);
            rail.AddChild(_railHide = Parts.Press("« Menu", () => Menu(false), RailWidth - 16));
            foreach (PanelMap.Entry entry in PanelMap.All)
            {
                RailTab tab = Parts.Tip(new RailTab(entry.Id, () => Open(entry.Id)), "Arraste para fora para abrir em outra janela");
                _rail.Add(tab);
                rail.AddChild(tab);
            }
            rail.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
            rail.AddChild(_always = Parts.Column(4));
            side.AddChild(rail);
            _side = side;
            all.AddChild(side);

            VBoxContainer page = Parts.Column(6);
            HBoxContainer head = Parts.Row(8);
            _compact = _own == null && Remembered.Get(CompactKept, 0) != 0;
            head.AddChild(_name = GameFont.Name(""));
            head.AddChild(_heads = Parts.Row(0));
            // Signs, with their names beside the pointer: with words these push the page out of a window at a scale of 2.
            // A compact panel has no room for them beside the name of the page, and they stand at its foot.
            HBoxContainer foot = Parts.Row(10), signs = _compact ? foot : head;
            // At the foot too, where there is room for its name however narrow the window is.
            foot.AddChild(_railShow = Parts.Press("» Menu", () => Menu(true), MenuWide));
            foot.AddChild(_hints = Parts.Grid(12));
            foot.AddChild(_gap = Parts.Gap());
            _foot = foot;
            signs.AddChild(_out = Parts.Tip(Sign.Press(_own != null ? Sign.In : Sign.Out, ComeOrGo, SignWide), _own != null ? "Voltar ao painel" : "Abrir em outra janela"));
            signs.AddChild(_compactBtn = Parts.Tip(Parts.Press(_compact ? "«»" : "»«", () => ToggleCompact(), SignWide), _compact ? "Expandir (Ctrl+M)" : "Compacto (Ctrl+M)"));
            signs.AddChild(_minimize = Parts.Tip(Parts.Press("–", Minimize, SignWide), "Minimizar"));
            head.AddChild(_close = Parts.Press("Fechar", Remove, 70));
            page.AddChild(head);
            page.AddChild(_bodies = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            });
            _compactBtn.Visible = _minimize.Visible = _own == null;
            if (_own != null)
                foot.AddChild(_grip = new Grip());
            page.AddChild(foot);
            var sheet = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            sheet.AddChild(page);
            // The book lies over the feet of its bookmarks.
            VBoxContainer over = Parts.Column(-2);
            _marks = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Book.MarkHeight) };
            _marks.AddThemeConstantOverride("margin_left", 48);
            over.AddChild(_marks);
            sheet.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            over.AddChild(sheet);
            all.AddChild(over);
            _sheet = sheet;
            card.AddChild(all);

            Vector2 room = Screen * ClientToArt;
            int targetWide = _compact ? PanelSizeModel.CompactWide : Wide;
            int targetHigh = _compact ? PanelSizeModel.CompactHigh : High;
            var size = new Vector2I(Math.Min(targetWide, (int) room.X - Margin), Math.Min(targetHigh, (int) room.Y - Margin));
            if (_own != null)
            {
                WindowSize asked = WindowSize.Of(id);
                (size.X, size.Y) = asked.Fit(Remembered.Get(Kept(id, "largura"), asked.Wide), Remembered.Get(Kept(id, "altura"), asked.High), (int) room.X, (int) room.Y);
            }
            card.Size = size;
            _panelSize = size;
            // On a tablet the page needs the room, and the menu is a tap away.
            _railHidden = Remembered.Get(RailMinKept, Screen.X < Tablet ? 1 : 0) != 0;
            if (_own != null)
            {
                Compat.Point free = Free(size);
                int x = Remembered.Get(Kept(id, "x"), -1), y = Remembered.Get(Kept(id, "y"), -1);
                Show(card, size, x < 0 && y < 0 ? free : new Compat.Point(x, y));
            }
            else
            {
                Compat.Point middle = Centred(size);
                Show(card, size, new Compat.Point(Remembered.Get(XKept, middle.X), Remembered.Get(YKept, middle.Y)));
            }
            // Shown first, for only then can it be told how much room the things on it take.
            ApplyRail();
            Turn(id);
        }

        /// <summary>The page leaves the panel, or comes back to it.</summary>
        private void ComeOrGo()
        {
            if (_own is PageId id)
                Attach(id);
            else
                Detach(_page.Id);
            Active?.GoKeyed();
        }

        private void GoKeyed()
        {
            if (WindowKeys.Pressing)
                WindowKeys.GoSoon(this);
        }

        /// <summary>Shows a page. Its controls are made the first time, and kept while the panel is open.</summary>
        private void Turn(PageId id)
        {
            bool keyed = WindowKeys.IsIn(this);
            if (_compact && _unfolded)
            {
                Unfold(false);
                ApplyRail();
            }
            _page = PanelBook.Of(id);
            if (!_built.ContainsKey(id))
            {
                Control beside = _page.Beside(_room - new Vector2(_page.SheetWidth, 0), Scale), body = _page.Build(), head = _page.Head() ?? Parts.Gap(), marks = _page.Marks();
                _built[id] = (body, head, beside, marks);
                _bodies.AddChild(body);
                _heads.AddChild(head);
                if (beside != null)
                {
                    _all.AddChild(beside);
                    _all.MoveChild(beside, _sheet.GetParent().GetIndex());
                }
                if (marks != null)
                {
                    marks.AddThemeConstantOverride("separation", 6);
                    _marks.AddChild(marks);
                }
            }
            foreach ((PageId other, (Control body, Control head, Control beside, Control marks)) in _built)
            {
                body.Visible = head.Visible = other == id;
                if (beside != null)
                    beside.Visible = other == id;
                if (marks != null)
                    marks.Visible = other == id;
            }
            _marks.Visible = _built[id].Marks != null;
            if (_page.InBook)
                _sheet.AddThemeStyleboxOverride("panel", _book ??= Book.Sheet(new Vector2I((int) _room.X + Apart, (int) _room.Y - Book.MarkHeight + 2)));
            else
                _sheet.RemoveThemeStyleboxOverride("panel");
            // The keys of a book stand under its left page, clear of the fold.
            // Beside a figure or a bag the sheet of a compact panel is narrow, and they have a line of their own.
            bool above = _compact && _built[id].Beside != null;
            Node home = above ? _foot.GetParent() : _foot;
            if (_hints.GetParent() != home)
            {
                _hints.GetParent().RemoveChild(_hints);
                home.AddChild(_hints);
                home.MoveChild(_hints, above ? _foot.GetIndex() : 1);
            }
            _gap.Visible = above || _page.InBook;
            _hints.SizeFlagsHorizontal = _page.InBook ? Control.SizeFlags.ShrinkBegin : Control.SizeFlags.ExpandFill;
            _hints.CustomMinimumSize = new Vector2(_page.InBook ? (_room.X + Apart) / 2 - Book.Gutter - _book.ContentMarginLeft - (RailStands ? 0 : MenuWide + 10) : 0, 0);
            _name.Text = PanelMap.Name(id);
            _page.Fit(_room.X);
            foreach (RailTab tab in _rail)
                tab.Fill(GameKeys.Map.Cap(KeyOf(PanelBook.Of(tab.Id))), tab.Id == id, IsOut(tab.Id));
            Refresh();
            if (_own == null)
                Remembered.Set(PageKept, id.ToString());
            if (keyed)
                WindowKeys.GoSoon(this);
        }

        /// <summary>The key that goes to a page: its own, unless that one still opens a window by itself and another goes there.</summary>
        private static KeyAction KeyOf(PanelPage page)
        {
            KeyAction own = PanelMap.Key(page.Id);
            return page.Answers(own) ? own
                : Enum.GetValues<KeyAction>().FirstOrDefault(action => PanelMap.Of(action) == page.Id && page.Answers(action)) is var other and not KeyAction.None ? other : own;
        }

        private void Refresh()
        {
            _since = 0;
            if (Staged != null)
            {
                if (_sampled.Add(_page.Id))
                    _page.Sample();
            }
            else if (Client.Game?.UO?.World is { InGame: true } world)
                _page.Read(world);
            _page.Fill();
            Hint();
            GiveWay();
        }

        /// <summary>The page's own keys at its foot, and under the rail those that work on all of them.</summary>
        /// <summary>
        /// The paper keeps the room that the things on it take, which is known once they are filled. What lies
        /// beside it, as the backpack, is made again so much narrower when the two do not fit the window.
        /// </summary>
        private void GiveWay()
        {
            (Control body, Control head, Control beside, Control marks) = _built[_page.Id];
            float over = MathF.Ceiling(_all.GetCombinedMinimumSize().X - Size.X);
            if (beside == null || over <= 0 || !_all.IsInsideTree())
                return;
            Vector2 room = beside.GetCombinedMinimumSize() - new Vector2(over, 0);
            int at = beside.GetIndex();
            _all.RemoveChild(beside);
            beside.QueueFree();
            beside = _page.Beside(room, Scale);
            _built[_page.Id] = (body, head, beside, marks);
            _all.AddChild(beside);
            _all.MoveChild(beside, at);
            _page.Fill();
        }

        private void Hint()
        {
            var hints = new List<(string Key, string Does)>(_page.Hints);
            if (_page.Search != null && !_compact)
                hints.Add(("Ctrl+F", "Procurar"));
            // The menu says this while it stands.
            if (_own == null && !RailStands)
                hints.Add(("Ctrl+Tab", "Próxima"));
            if (_own != null && Stuck)
                hints.Add(("Shift", "Arrastar junto"));
            string leaves = _trail.Count > 0 ? "Voltar" : "Fechar", all = string.Join('\n', hints) + leaves;
            if (all == _hinted)
                return;
            _hinted = all;
            Parts.Clear(_hints);
            foreach ((string key, string does) in hints)
                _hints.AddChild(Parts.Hint(key, does));
            _hints.Visible = hints.Count > 0;
            Parts.Clear(_always);
            _always.AddChild(Parts.Hint("Ctrl+Tab", "Próxima", UoTheme.Cream));
            _always.AddChild(Parts.Hint("Ctrl+M", _compact ? "Expandir" : "Compacto", UoTheme.Cream));
            _always.AddChild(Parts.Hint("Esc", leaves, UoTheme.Cream));
        }
    }
}
