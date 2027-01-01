// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Hud;
using GUO.Dss.Keys;
using GUO.Dss.Skills;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.UI.Gumps;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// The shard's skills (dss RFC-0046) inside the panel: an open book with "Minhas skills" and the full
    /// catalog as its bookmarks, a chapter for each domain on the left page, and on the right what there is
    /// to say of the picked skill and to do with it. Falls back cleanly to the classic skills gump when <c>skills_ext</c> is off.
    /// </summary>
    internal sealed partial class SkillsPage : PanelPage
    {
        private const int FilterWidth = 106;

        private static readonly Color UpInk = new("245e1e"), DownInk = new("8a5a14"),
            OwnBar = new("7a4e12"), LentBar = new("a8946a"), EmptyBar = new("1c1812", 0.18f),
            PickedBg = new("e0b050", 0.55f), HoverBg = new("e0b050", 0.25f), RuleBg = new("5c554a", 0.35f);

        private readonly SkillsModel _model = new();
        private readonly List<ChapterPart> _chapters = new();

        private PartTabs _tabs;
        private LineEdit _search;
        private HBoxContainer _filterBar;
        private Button _layerBtn, _attrBtn, _diffBtn, _useBtn, _learnBtn, _classicBtn;
        private Label _emptyHead, _emptyWhy;
        private ScrollContainer _skillScroll, _aboutScroll;
        private VBoxContainer _skillList, _aboutList, _emptyBox;
        private VBoxContainer _detail;
        private string _detailKey;

        public SkillsPage() : base(PageId.Skills) { }

        public override bool Takes(Gump classic) => classic is StandardSkillsGump or SkillGumpAdvanced;

        public override void OpenClassic(World world)
        {
            if (SkillSheet.On)
                SkillsWindow.OpenStandalone();
            else
                GameActions.OpenSkills(world);
        }

        /// <summary>The chapters on the page and the skills under the open ones, as one reads them.</summary>
        private IEnumerable<Button> Lines => _chapters.Where(chapter => chapter.Visible).SelectMany(chapter => chapter.Lines);

        private IEnumerable<SkillLine> SkillRows => Lines.OfType<SkillLine>();

        public override bool InBook => true;

        public override LineEdit Search => _model.SkillsExtOn ? _search : null;

        public override IEnumerable<Control> Controls
        {
            get
            {
                if (_tabs != null && _model.SkillsExtOn)
                    foreach (Button tab in _tabs.Tabs)
                        yield return tab;
                if (_search != null && _model.SkillsExtOn) yield return _search;
                if (_layerBtn != null && _model.SkillsExtOn) yield return _layerBtn;
                if (_attrBtn != null && _model.SkillsExtOn) yield return _attrBtn;
                if (_diffBtn != null && _model.SkillsExtOn) yield return _diffBtn;
                if (_skillScroll != null && _model.SkillsExtOn) yield return _skillScroll.GetVScrollBar();
                foreach (Button line in Lines)
                    yield return line;
                if (_aboutScroll != null && _model.SkillsExtOn) yield return _aboutScroll.GetVScrollBar();
                if (_useBtn != null) yield return _useBtn;
                if (_learnBtn != null) yield return _learnBtn;
                if (_classicBtn != null) yield return _classicBtn;
            }
        }

        public override Control Start =>
            !_model.SkillsExtOn
                ? _classicBtn
                : (Control) PickedRow
                    ?? (Control) _tabs?.Tabs.FirstOrDefault(tab => !tab.Disabled)
                    ?? _search;

        /// <summary>The line of the picked skill, or the first there is when its chapter is shut.</summary>
        private Button PickedRow => SkillRows.FirstOrDefault(row => row.SkillId == _model.Picked) ?? Lines.FirstOrDefault();

        public override Control Toward(Control from, int dx, int dy)
        {
            if (!_model.SkillsExtOn)
                return null;
            if (from is SkillLine or ChapterLine)
            {
                if (dx > 0)
                    return _useBtn is { Visible: true, Disabled: false } ? _useBtn : _learnBtn is { Visible: true, Disabled: false } ? _learnBtn : from;
                if (dy > 0 && from == Lines.LastOrDefault())
                    return from;
            }
            if (dx < 0 && (from == _useBtn || from == _learnBtn))
                return PickedRow;
            return null;
        }

        public override void Stood(Control on)
        {
            if (on is SkillLine row && _model.Picked != row.SkillId)
            {
                _model.Picked = row.SkillId;
                if (_aboutScroll != null)
                    _aboutScroll.ScrollVertical = 0;
                Fill();
            }
        }

        public override IEnumerable<(string Key, string Does)> Hints
        {
            get
            {
                if (!_model.SkillsExtOn)
                {
                    yield return ("Enter", "Abrir");
                    yield break;
                }
                if (Usable() != null)
                    yield return ("Shift+1 a 0", "Pôr na barra");
            }
        }

        /// <summary>Shift and a number put the picked skill on the bar of keys.</summary>
        public override bool Key(string key, bool shift, bool echo) =>
            shift && Usable() is { } skill && HotbarModel.At(key) != null && (echo || HotbarView.Put(key, new Hand.Thing(Hand.Skill, skill.Id, skill.Name)));

        /// <summary>The picked skill, when it is one that is used by asking; else null.</summary>
        private SkillDef Usable() =>
            _model.Picked is ushort id && _model.Book.Skill(id) is { } skill && _model.Book.CanUse(skill) ? skill : null;

        public override PartTabs Marks()
        {
            _tabs = Book.Marks(new PartTabs(new[] { "Minhas skills", "Catálogo" }, index => SwitchMode(index == 0)));
            _tabs.Open(_model.Filter.Mine ? 0 : 1);
            return _tabs;
        }

        public override Control Head()
        {
            _search = Parts.Search(_model.Filter.Text, OnSearch, "Procurar...");
            _search.CustomMinimumSize = new Vector2(92, 0); // the page beside the fold is narrow on a tablet
            return new Spread(Parts.Gap(), _search);
        }

        public override Control Build()
        {
            _chapters.Clear();
            _detailKey = null;

            // The left page: what narrows the list, and the list.
            VBoxContainer left = Parts.Column(6);
            _filterBar = Parts.Row(3);
            _layerBtn = Parts.Tip(Parts.Press("", () => UpdateFilter(_model.Filter with { Layer = SkillWords.Next(_model.Filter.Layer) }), FilterWidth), "Troncos, especialidades ou todos");
            _attrBtn = Parts.Tip(Parts.Press("", () => UpdateFilter(_model.Filter with { Attr = SkillWords.Next(_model.Filter.Attr) }), FilterWidth), "Só as skills de um atributo");
            _diffBtn = Parts.Tip(Parts.Press("", () => UpdateFilter(_model.Filter with { Difficulty = SkillWords.Next(_model.Filter.Difficulty) }), FilterWidth), "Só as skills de uma dificuldade");
            foreach (Button filter in new[] { _layerBtn, _attrBtn, _diffBtn })
            {
                filter.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                _filterBar.AddChild(filter);
            }
            left.AddChild(_filterBar);

            _skillList = Parts.Column(4);
            _skillScroll = Parts.Scroll(_skillList);
            left.AddChild(_skillScroll);

            _emptyBox = Parts.Empty(" ", " ");
            _emptyBox.Visible = false;
            _emptyHead = (Label) _emptyBox.GetChild(0);
            _emptyHead.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _emptyWhy = (Label) _emptyBox.GetChild(1);
            _classicBtn = Parts.Press("Abrir janela de sempre", () => ClassicWindows.Open(this), 220);
            _classicBtn.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            _classicBtn.Visible = false;
            _emptyBox.AddChild(_classicBtn);
            left.AddChild(_emptyBox);

            // The right page: the picked skill, and what one does with it at its foot.
            _detail = Parts.Column(6);
            _aboutList = Parts.Column(4);
            _aboutScroll = Parts.Scroll(_aboutList);
            _detail.AddChild(_aboutScroll);

            HBoxContainer does = Parts.Row(6);
            _useBtn = Parts.Press("Usar skill", UseSelected);
            _useBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _useBtn.Visible = false;
            does.AddChild(_useBtn);

            _learnBtn = Parts.Press("", ToggleLearnSelected);
            _learnBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _learnBtn.Visible = false;
            does.AddChild(_learnBtn);
            _detail.AddChild(does);

            return new Spread(left, _detail);
        }

        public override void Read(World world)
        {
            if (world is not { InGame: true })
            {
                _model.Update(new SkillBook(), SkillSheet.On);
                return;
            }
            _model.Update(SkillSheet.Book, SkillSheet.On);
        }

        public override void Sample() => _model.Sample();

        /// <summary>Refreshes the page immediately when shard skills arrive while it is shown.</summary>
        public static void RefreshIfShown()
        {
            if (GamePanel.Staged == null && GamePanel.Shows(PageId.Skills) && PanelBook.Of(PageId.Skills) is SkillsPage page)
            {
                page.Read(Client.Game?.UO?.World);
                page.Fill();
            }
        }

        /// <summary>Opens the panel on one skill of the shard's catalog, for who found it by its name (<see cref="PaletteWindow"/>).</summary>
        public static void OpenAt(ushort id)
        {
            if (PanelBook.Of(PageId.Skills) is not SkillsPage page)
                return;
            page._model.Update(SkillSheet.Book, SkillSheet.On);
            page._model.Filter = new SkillFilter();
            page._model.Show(SkillSheet.Book.State(id).IsMine, id);
            GamePanel.Open(PageId.Skills);
            // A panel that just opened takes a few frames to find how high its list is.
            Client.Game.GetTree().CreateTimer(0.1).Timeout += () =>
            {
                if (page._skillScroll is not { } scroll || page.SkillRows.FirstOrDefault(row => row.SkillId == id) is not { } line)
                    return;
                float top = line.GlobalPosition.Y - page._skillList.GlobalPosition.Y, bottom = top + line.Size.Y;
                if (top < scroll.ScrollVertical || bottom > scroll.ScrollVertical + scroll.Size.Y)
                    scroll.ScrollVertical = (int) (top - (scroll.Size.Y - line.Size.Y) / 2f);
            };
        }

        public override void Fill()
        {
            if (_filterBar == null)
                return;

            bool extOn = _model.SkillsExtOn;
            _tabs.Visible = extOn;
            _search.Visible = extOn;
            _filterBar.Visible = extOn;
            _detail.Visible = extOn;

            if (!extOn)
            {
                _skillScroll.Visible = false;
                _emptyBox.Visible = true;
                (string head, string why) = _model.EmptyText();
                _emptyHead.Text = head;
                _emptyWhy.Text = why;
                _classicBtn.Visible = true;
                return;
            }

            _tabs.Open(_model.Filter.Mine ? 0 : 1);
            if (_search.Text != _model.Filter.Text)
                _search.Text = _model.Filter.Text;
            // A filter that is off says what it is of, and one that is on what it lets through.
            _layerBtn.Text = _model.Filter.Layer == null ? "Tipo" : SkillWords.Of(_model.Filter.Layer);
            _attrBtn.Text = _model.Filter.Attr == null ? "Atributo" : SkillWords.Of(_model.Filter.Attr);
            _diffBtn.Text = _model.Filter.Difficulty == null ? "Dificuldade" : SkillWords.Of(_model.Filter.Difficulty);

            IReadOnlyList<SkillChapter> chapters = _model.Chapters();
            bool empty = chapters.Count == 0;
            _skillScroll.Visible = !empty;
            _emptyBox.Visible = empty;
            _classicBtn.Visible = false;
            if (empty)
            {
                (string head, string why) = _model.EmptyText();
                _emptyHead.Text = head;
                _emptyWhy.Text = why;
            }
            Parts.Fill(_skillList, _chapters, chapters, () => new ChapterPart(TurnChapter, SelectSkill), (part, chapter) => part.Fill(chapter));

            FillDetail(_model.Detail());
        }

        private void FillDetail(SkillDetailItem detail)
        {
            if (detail == null)
            {
                if (_detailKey == "")
                    return;
                _detailKey = "";
                Parts.Clear(_aboutList);
                _aboutList.AddChild(Parts.Prose("Escolha uma skill para ver seus detalhes.", UoTheme.Muted));
                _useBtn.Visible = false;
                _learnBtn.Visible = false;
                return;
            }

            string key = string.Join('|',
                detail.Skill.Id,
                detail.Worth,
                detail.State.Base,
                detail.State.Effective,
                detail.State.Peak,
                detail.Lock,
                detail.CanUse,
                string.Join(',', detail.Sources.Select(s => $"{s.Name}:{s.Given}")));
            if (key == _detailKey)
                return;
            _detailKey = key;

            Parts.Clear(_aboutList);

            Label name = GameFont.Name(detail.Skill.Name);
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.CustomMinimumSize = new Vector2(1, 0);
            _aboutList.AddChild(name);

            _aboutList.AddChild(Parts.Prose($"{detail.Skill.Role}.", UoTheme.Ink));
            _aboutList.AddChild(Parts.Prose(detail.Kin, UoTheme.Muted));
            _aboutList.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

            HBoxContainer worthRow = Parts.Row(6);
            Label bigWorth = GameFont.Name(detail.WorthText);
            bigWorth.AddThemeColorOverride("font_color", UoTheme.Ink);
            worthRow.AddChild(bigWorth);
            worthRow.AddChild(Parts.Gap());
            Label lockBadge = Parts.Text($"{SkillsModel.LockSymbol(detail.Lock)} {detail.LockText}", LockColor(detail.Lock));
            lockBadge.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            worthRow.AddChild(lockBadge);
            _aboutList.AddChild(worthRow);

            if (detail.BaseEffectiveLine.Length > 0)
                _aboutList.AddChild(Parts.Prose(detail.BaseEffectiveLine, UoTheme.Muted));

            foreach (string line in detail.WorthLines)
                _aboutList.AddChild(Parts.Prose(line, UoTheme.Ink));

            if (detail.Lock == SkillLock.Locked)
                _aboutList.AddChild(Parts.Prose("Travada: a prática não ensina mais nada.", UoTheme.Danger));
            else if (detail.Lock == SkillLock.Down)
                _aboutList.AddChild(Parts.Prose("Descendo: pode cair para abrir espaço.", DownInk));

            if (detail.Sources.Count > 0)
            {
                _aboutList.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
                _aboutList.AddChild(Parts.Prose("Aproveita o que você sabe de", UoTheme.Heading));
                foreach (SkillSourceItem source in detail.Sources)
                    _aboutList.AddChild(Parts.Prose($"{source.Name}: {source.Part}, hoje {source.Given}",
                        source.HasGiven ? UoTheme.Ink : UoTheme.Muted));
            }

            if (detail.Heirs.Count > 0)
            {
                _aboutList.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
                _aboutList.AddChild(Parts.Prose("Ajuda em", UoTheme.Heading));
                foreach (SkillHeirItem heir in detail.Heirs)
                    _aboutList.AddChild(Parts.Prose($"{heir.Name}: {heir.Part}", UoTheme.Ink));
                if (detail.MoreHeirsCount > 0)
                    _aboutList.AddChild(Parts.Prose($"e mais {detail.MoreHeirsCount}", UoTheme.Muted));
            }

            _useBtn.Visible = detail.CanUse;
            _learnBtn.Visible = true;
            _learnBtn.Text = detail.LearnText;
            Parts.Tip(_learnBtn, detail.Lock == SkillLock.Up
                ? "Trava esta skill para que a prática não a altere."
                : "Volta a aprender esta skill com a prática.");
        }

        public override bool Back()
        {
            if (_model.SkillsExtOn && _model.Filter.Text.Length > 0)
            {
                _model.ClearSearch();
                if (_search != null)
                    _search.Text = "";
                Fill();
                return true;
            }
            if (_model.SkillsExtOn && _model.HasFilters)
            {
                _model.ClearFilters();
                Fill();
                return true;
            }
            return false;
        }

        public override void Closed()
        {
            _chapters.Clear();
            _detailKey = null;
            _tabs = null;
            _search = null;
            _filterBar = null;
            _layerBtn = _attrBtn = _diffBtn = _useBtn = _learnBtn = _classicBtn = null;
            _emptyHead = _emptyWhy = null;
            _skillScroll = _aboutScroll = null;
            _skillList = _aboutList = _emptyBox = _detail = null;
        }

        // --- player actions --------------------------------------------------------------------------

        private void SwitchMode(bool mine)
        {
            _model.Show(mine);
            if (_skillScroll != null)
                _skillScroll.ScrollVertical = 0;
            Fill();
            if (WindowKeys.Pressing)
                GamePanel.ToThePage();
        }

        private void OnSearch(string text)
        {
            _model.Filter = _model.Filter with { Text = text ?? "" };
            if (_skillScroll != null)
                _skillScroll.ScrollVertical = 0;
            Fill();
        }

        private void UpdateFilter(SkillFilter filter)
        {
            _model.Filter = filter;
            if (_skillScroll != null)
                _skillScroll.ScrollVertical = 0;
            Fill();
        }

        private void TurnChapter(int domain)
        {
            _model.Turn(domain);
            Fill();
        }

        private void SelectSkill(ushort id)
        {
            if (_model.Picked == id)
                return;
            _model.Picked = id;
            if (_aboutScroll != null)
                _aboutScroll.ScrollVertical = 0;
            Fill();
        }

        private void UseSelected()
        {
            if (_model.Picked is ushort id && _model.Book.Skill(id) is { } skill && _model.Book.CanUse(skill)
                && Client.Game?.UO?.World is { InGame: true })
                SkillSheet.Use(id);
        }

        private void ToggleLearnSelected()
        {
            if (_model.Picked is not ushort id || Client.Game?.UO?.World is not { InGame: true })
                return;
            bool learn = _model.Book.State(id).Lock != SkillLock.Up;
            SkillSheet.Learn(id, learn);
            Fill();
        }

        private static Color LockColor(SkillLock lockState) => lockState switch
        {
            SkillLock.Up => UpInk,
            SkillLock.Down => DownInk,
            _ => UoTheme.Danger,
        };

        // --- custom parchment rows -------------------------------------------------------------------

        /// <summary>A domain and, while it is open, its skills.</summary>
        private sealed partial class ChapterPart : VBoxContainer
        {
            private readonly Action<ushort> _onPick;
            private readonly ChapterLine _head;
            private readonly VBoxContainer _list = Parts.Column(0);
            private readonly List<SkillLine> _rows = new();

            public ChapterPart(Action<int> onTurn, Action<ushort> onPick)
            {
                _onPick = onPick;
                MouseFilter = MouseFilterEnum.Ignore;
                SizeFlagsHorizontal = SizeFlags.ExpandFill;
                AddThemeConstantOverride("separation", 0);
                AddChild(_head = new ChapterLine(onTurn));
                AddChild(_list);
            }

            public IEnumerable<Button> Lines => _list.Visible ? _rows.Where(row => row.Visible).Prepend<Button>(_head) : new Button[] { _head };

            public void Fill(SkillChapter chapter)
            {
                _head.Fill(chapter);
                _list.Visible = chapter.Open;
                // The rows of a shut chapter are made when it opens.
                if (chapter.Open)
                    Parts.Fill(_list, _rows, chapter.Rows, () => new SkillLine(_onPick), (row, item) => row.Fill(item));
            }
        }

        /// <summary>The name of a chapter in red, with how many skills it has. A press opens it or shuts it.</summary>
        private sealed partial class ChapterLine : Button, IReadOut
        {
            private const int Height = 26, Pad = 6, Arrow = 14, Letters = 16;
            private (int Domain, string Name, int Count, bool Open, string ReadOut) _item;

            public string ReadOut => _item.ReadOut ?? "";

            public ChapterLine(Action<int> onTurn)
            {
                CustomMinimumSize = new Vector2(0, Height);
                SizeFlagsHorizontal = SizeFlags.ExpandFill;
                FocusMode = FocusModeEnum.None;
                foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                    AddThemeStyleboxOverride(state, new StyleBoxEmpty());
                Pressed += () => onTurn(_item.Domain);
            }

            public void Fill(SkillChapter chapter)
            {
                var item = (chapter.Domain, chapter.Name, chapter.Rows.Count, chapter.Open, chapter.ReadOut);
                if (item == _item)
                    return;
                _item = item;
                QueueRedraw();
            }

            public override void _Draw()
            {
                if (GetDrawMode() != DrawMode.Normal)
                    DrawRect(new Rect2(Vector2.Zero, Size), HoverBg);
                DrawRect(new Rect2(Pad, Size.Y - 1, Size.X - 2 * Pad, 1), Guise.Rubric with { A = 0.55f });

                float middle = MathF.Round(Size.Y / 2f), right = Size.X - Pad;
                DrawColoredPolygon(_item.Open
                    ? new[] { new Vector2(Pad, middle - 2), new Vector2(Pad + 8, middle - 2), new Vector2(Pad + 4, middle + 3) }
                    : new[] { new Vector2(Pad + 2, middle - 4), new Vector2(Pad + 7, middle), new Vector2(Pad + 2, middle + 4) }, Guise.Rubric);

                Font small = UoTheme.Font, font = PlayerFont.Classic ? small : GameFont.Title.Open();
                string count = _item.Count.ToString();
                float wide = small.GetStringSize(count, HorizontalAlignment.Left, -1, UoTheme.FontSize).X;
                this.Write(small, new Vector2(right - wide, Line(small, UoTheme.FontSize)), count, HorizontalAlignment.Left, -1, UoTheme.FontSize, UoTheme.Muted);
                string name = ListRow.Cut(font, _item.Name ?? "", right - wide - Pad - Pad - Arrow, Letters);
                this.Write(font, new Vector2(Pad + Arrow, Line(font, Letters)), name, HorizontalAlignment.Left, -1, Letters, Guise.Rubric);
            }

            private float Line(Font font, int size) => MathF.Round((Size.Y - font.GetHeight(size)) / 2f + font.GetAscent(size));
        }

        private sealed partial class SkillLine : Button, IReadOut, IHasThing
        {
            private const int RowHeight = 24, TallHeight = 38, Pad = 6, BarWidth = 40, LockWidth = 13, ValueWidth = 40, Small = 13;
            private readonly Action<ushort> _onPick;
            private readonly DragStart _drag = new();
            private SkillRowItem _item;
            private bool _has;

            public ushort SkillId => _item.Id;
            public string ReadOut => _item.ReadOut;

            public SkillLine(Action<ushort> onPick)
            {
                _onPick = onPick;
                CustomMinimumSize = new Vector2(0, RowHeight);
                SizeFlagsHorizontal = SizeFlags.ExpandFill;
                FocusMode = FocusModeEnum.None;
                foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                    AddThemeStyleboxOverride(state, new StyleBoxEmpty());
                Pressed += () => _onPick(_item.Id);
            }

            /// <summary>A drag takes the skill to the bar of keys, which says so when it is none to be used.</summary>
            public override void _GuiInput(InputEvent e)
            {
                if (_drag.Begins(e))
                    Hand.Carry(Thing);
            }

            public Hand.Thing Thing => new(Hand.Skill, _item.Id, _item.Name);

            public void Fill(SkillRowItem item)
            {
                if (_has && item == _item)
                    return;
                _has = true;
                _item = item;
                CustomMinimumSize = new Vector2(0, item.SubText.Length > 0 ? TallHeight : RowHeight);
                QueueRedraw();
            }

            public override void _Draw()
            {
                if (_item.Selected || GetDrawMode() != DrawMode.Normal)
                    DrawRect(new Rect2(Vector2.Zero, Size), _item.Selected ? PickedBg : HoverBg);
                DrawRect(new Rect2(Pad, Size.Y - 1, Size.X - 2 * Pad, 1), RuleBg);

                Font font = UoTheme.Font;
                bool two = _item.SubText.Length > 0;
                float middle = two ? Size.Y * 0.32f : Size.Y / 2f;
                float line = MathF.Round(middle - font.GetHeight(UoTheme.FontSize) / 2f + font.GetAscent(UoTheme.FontSize));
                Color ink = _item.Faint ? UoTheme.Muted : UoTheme.Ink;

                float right = Size.X - Pad;
                this.Write(font, new Vector2(right - ValueWidth, line), _item.WorthText, HorizontalAlignment.Right, ValueWidth, UoTheme.FontSize, ink);
                right -= ValueWidth + Pad;

                var barRect = new Rect2(right - BarWidth, MathF.Round(middle) - 3, BarWidth, 6);
                DrawRect(barRect, EmptyBar);
                if (_item.Progress > 0f)
                    DrawRect(barRect with { Size = new Vector2(MathF.Max(1f, MathF.Round(BarWidth * _item.Progress)), 6) }, _item.Lent ? LentBar : OwnBar);
                right -= BarWidth + Pad;

                DrawLock(new Vector2(right - LockWidth + 2, MathF.Round(middle)), _item.Lock);
                right -= LockWidth + 4;

                float left = Pad + 8 + _item.Indent;
                string name = ListRow.Cut(font, _item.Name, Math.Max(0, right - left), UoTheme.FontSize);
                this.Write(font, new Vector2(left, line), name, HorizontalAlignment.Left, -1, UoTheme.FontSize, ink);

                if (two)
                {
                    float subLine = MathF.Round(Size.Y * 0.72f - font.GetHeight(Small) / 2f + font.GetAscent(Small));
                    string sub = ListRow.Cut(font, _item.SubText, Math.Max(0, Size.X - Pad - left), Small);
                    this.Write(font, new Vector2(left, subLine), sub, HorizontalAlignment.Left, -1, Small, UoTheme.Muted);
                }
            }

            private void DrawLock(Vector2 center, SkillLock lockState)
            {
                if (lockState == SkillLock.Locked)
                {
                    Color ink = UoTheme.Danger;
                    DrawRect(new Rect2(center + new Vector2(0, -1), new Vector2(9, 6)), ink);
                    DrawRect(new Rect2(center + new Vector2(1, -5), new Vector2(1, 4)), ink);
                    DrawRect(new Rect2(center + new Vector2(7, -5), new Vector2(1, 4)), ink);
                    DrawRect(new Rect2(center + new Vector2(2, -6), new Vector2(5, 1)), ink);
                    return;
                }
                if (lockState == SkillLock.Up)
                {
                    var pts = new[] { center + new Vector2(4, -4), center + new Vector2(9, 3), center + new Vector2(-1, 3) };
                    DrawColoredPolygon(pts, UpInk);
                }
                else
                {
                    var pts = new[] { center + new Vector2(-1, -3), center + new Vector2(9, -3), center + new Vector2(4, 4) };
                    DrawColoredPolygon(pts, DownInk);
                }
            }
        }
    }
}
