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
    /// The shard's skills (dss RFC-0046) inside the panel: "Minhas skills" vs full catalog search and
    /// filters, domain counts, trunk/specialty hierarchy, base vs effective values, lock state, and
    /// usable-skill activation. Falls back cleanly to the classic skills gump when <c>skills_ext</c> is off.
    /// </summary>
    internal sealed partial class SkillsPage : PanelPage
    {
        private static readonly Color UpInk = new("245e1e"), DownInk = new("8a5a14"),
            OwnBar = new("7a4e12"), LentBar = new("a8946a"), EmptyBar = new("1c1812", 0.18f),
            PickedBg = new("e0b050", 0.55f), HoverBg = new("e0b050", 0.25f), RuleBg = new("5c554a", 0.35f);

        private readonly SkillsModel _model = new();
        private readonly List<DomainLine> _domainRows = new();
        private readonly List<SkillLine> _skillRows = new();

        private PartTabs _tabs;
        private LineEdit _search;
        private HBoxContainer _filterBar;
        private Button _layerBtn, _attrBtn, _diffBtn, _useBtn, _learnBtn, _classicBtn;
        private Label _countLabel, _emptyHead, _emptyWhy;
        private ScrollContainer _domainScroll, _skillScroll, _aboutScroll;
        private VBoxContainer _domainList, _skillList, _aboutList, _emptyBox;
        private PanelContainer _domainSheet, _detailSheet;
        private HBoxContainer _columns;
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
                if (_domainScroll != null && _model.SkillsExtOn) yield return _domainScroll.GetVScrollBar();
                foreach (DomainLine row in _domainRows)
                    yield return row;
                if (_skillScroll != null && _model.SkillsExtOn) yield return _skillScroll.GetVScrollBar();
                foreach (SkillLine row in _skillRows)
                    yield return row;
                if (_aboutScroll != null && _model.SkillsExtOn) yield return _aboutScroll.GetVScrollBar();
                if (_useBtn != null) yield return _useBtn;
                if (_learnBtn != null) yield return _learnBtn;
                if (_classicBtn != null) yield return _classicBtn;
            }
        }

        public override Control Start =>
            !_model.SkillsExtOn
                ? _classicBtn
                : (Control) _skillRows.FirstOrDefault(row => row.Visible && row.SkillId == _model.Picked)
                    ?? (Control) _skillRows.FirstOrDefault(row => row.Visible)
                    ?? (Control) _tabs?.Tabs.FirstOrDefault(tab => !tab.Disabled)
                    ?? _search;

        public override Control Toward(Control from, int dx, int dy)
        {
            if (!_model.SkillsExtOn)
                return null;
            Control picked = _skillRows.FirstOrDefault(row => row.Visible && row.SkillId == _model.Picked)
                ?? _skillRows.FirstOrDefault(row => row.Visible);
            if (from is SkillLine)
            {
                if (dx < 0)
                    return _domainRows.FirstOrDefault(row => row.Visible && row.Domain == _model.Filter.Domain)
                        ?? _domainRows.FirstOrDefault(row => row.Visible);
                if (dx > 0)
                    return _useBtn is { Visible: true, Disabled: false } ? _useBtn : _learnBtn is { Visible: true, Disabled: false } ? _learnBtn : from;
                if (dy > 0 && from == _skillRows.LastOrDefault(row => row.Visible))
                    return from;
            }
            if (from is DomainLine)
            {
                if (dx > 0 && picked != null)
                    return picked;
                if (dy > 0 && from == _domainRows.LastOrDefault(row => row.Visible))
                    return from;
            }
            if (dx < 0 && (from == _useBtn || from == _learnBtn) && picked != null)
                return picked;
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
                yield return ("Enter", "Escolher");
                yield return ("← →", "Trocar coluna");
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

        public override Control Head()
        {
            HBoxContainer head = Parts.Row(8);
            _tabs = new PartTabs(new[] { "Minhas skills", "Catálogo" }, index => SwitchMode(index == 0));
            _tabs.Open(_model.Filter.Mine ? 0 : 1);
            head.AddChild(_tabs);

            _search = Parts.Search(_model.Filter.Text, OnSearch, "Procurar...");
            head.AddChild(_search);
            return head;
        }

        public override Control Build()
        {
            _domainRows.Clear();
            _skillRows.Clear();
            _detailKey = null;

            VBoxContainer page = Parts.Column(6);

            // Narrowing filters and count on the stone header strip.
            _filterBar = Parts.Row(6);
            _layerBtn = Parts.Press("", () => UpdateFilter(_model.Filter with { Layer = SkillWords.Next(_model.Filter.Layer) }));
            _attrBtn = Parts.Press("", () => UpdateFilter(_model.Filter with { Attr = SkillWords.Next(_model.Filter.Attr) }));
            _diffBtn = Parts.Press("", () => UpdateFilter(_model.Filter with { Difficulty = SkillWords.Next(_model.Filter.Difficulty) }));
            _countLabel = Parts.Text("", UoTheme.Ink);
            _countLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _countLabel.HorizontalAlignment = HorizontalAlignment.Right;
            _filterBar.AddChild(_layerBtn);
            _filterBar.AddChild(_attrBtn);
            _filterBar.AddChild(_diffBtn);
            _filterBar.AddChild(_countLabel);
            page.AddChild(_filterBar);

            // Three parchment sheets: domains, skill list, selected skill detail + actions.
            _columns = Parts.Row(8);
            _columns.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            _domainList = Parts.Column(0);
            _domainScroll = Parts.Scroll(_domainList);
            _domainSheet = Parts.Sheet(_domainScroll, width: 228);
            _columns.AddChild(_domainSheet);

            VBoxContainer middle = Parts.Column(4);
            middle.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _skillList = Parts.Column(0);
            _skillScroll = Parts.Scroll(_skillList);
            middle.AddChild(_skillScroll);

            _emptyBox = Parts.Empty(" ", " ");
            _emptyBox.Visible = false;
            _emptyHead = (Label) _emptyBox.GetChild(0);
            _emptyWhy = (Label) _emptyBox.GetChild(1);
            _classicBtn = Parts.Press("Abrir janela de sempre", () => ClassicWindows.Open(this), 220);
            _classicBtn.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            _classicBtn.Visible = false;
            _emptyBox.AddChild(_classicBtn);
            middle.AddChild(_emptyBox);
            _columns.AddChild(Parts.Sheet(middle));

            VBoxContainer right = Parts.Column(6);
            right.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            var aboutPad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            aboutPad.AddThemeConstantOverride("margin_left", 4);
            aboutPad.AddThemeConstantOverride("margin_right", 8);
            _aboutList = Parts.Column(4);
            aboutPad.AddChild(_aboutList);
            _aboutScroll = Parts.Scroll(aboutPad);
            right.AddChild(_aboutScroll);

            _useBtn = Parts.Press("Usar skill", UseSelected);
            _useBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _useBtn.Visible = false;
            right.AddChild(_useBtn);

            _learnBtn = Parts.Press("", ToggleLearnSelected);
            _learnBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _learnBtn.Visible = false;
            right.AddChild(_learnBtn);

            _detailSheet = Parts.Sheet(right, width: 242);
            _columns.AddChild(_detailSheet);

            page.AddChild(_columns);
            return page;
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
            if (GamePanel.Staged == null && GamePanel.Shown == PageId.Skills && PanelBook.Of(PageId.Skills) is SkillsPage page)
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
            page._model.Filter = new SkillFilter(Mine: SkillSheet.Book.State(id).IsMine);
            page._model.Picked = id;
            GamePanel.Open(PageId.Skills);
            // A panel that just opened takes a few frames to find how high its list is.
            Client.Game.GetTree().CreateTimer(0.1).Timeout += () =>
            {
                if (page._skillScroll is not { } scroll || page._skillRows.FirstOrDefault(row => row.Visible && row.SkillId == id) is not { } line)
                    return;
                float top = line.Position.Y, bottom = top + line.Size.Y;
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
            _domainSheet.Visible = extOn;
            _detailSheet.Visible = extOn;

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
            _layerBtn.Text = SkillWords.Of(_model.Filter.Layer);
            _attrBtn.Text = SkillWords.Of(_model.Filter.Attr);
            _diffBtn.Text = SkillWords.Of(_model.Filter.Difficulty);

            IReadOnlyList<SkillDomainItem> domains = _model.Domains();
            Parts.Fill(_domainList, _domainRows, domains,
                () => new DomainLine(SelectDomain),
                (row, item) => row.Fill(item));

            IReadOnlyList<SkillRowItem> rows = _model.Rows();
            string countText = _model.SummaryText(rows.Count);
            if (_countLabel.Text != countText)
                _countLabel.Text = countText;

            bool empty = rows.Count == 0;
            _skillScroll.Visible = !empty;
            _emptyBox.Visible = empty;
            _classicBtn.Visible = false;
            if (empty)
            {
                (string head, string why) = _model.EmptyText();
                _emptyHead.Text = head;
                _emptyWhy.Text = why;
            }
            else
            {
                Parts.Fill(_skillList, _skillRows, rows,
                    () => new SkillLine(SelectSkill),
                    (row, item) => row.Fill(item));
            }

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

            Label name = GameFont.Heading(detail.Skill.Name);
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.CustomMinimumSize = new Vector2(1, 0);
            _aboutList.AddChild(name);

            _aboutList.AddChild(Parts.Prose($"{detail.Skill.Role}.", UoTheme.Ink));
            _aboutList.AddChild(Parts.Prose(detail.Kin, UoTheme.Muted));
            _aboutList.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

            HBoxContainer worthRow = Parts.Row(6);
            Label bigWorth = GameFont.Heading(detail.WorthText);
            bigWorth.AddThemeColorOverride("font_color", UoTheme.Heading);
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
            _domainRows.Clear();
            _skillRows.Clear();
            _detailKey = null;
            _tabs = null;
            _search = null;
            _filterBar = null;
            _layerBtn = _attrBtn = _diffBtn = _useBtn = _learnBtn = _classicBtn = null;
            _countLabel = _emptyHead = _emptyWhy = null;
            _domainScroll = _skillScroll = _aboutScroll = null;
            _domainList = _skillList = _aboutList = _emptyBox = null;
            _domainSheet = _detailSheet = null;
            _columns = null;
        }

        // --- player actions --------------------------------------------------------------------------

        private void SwitchMode(bool mine)
        {
            _model.Filter = _model.Filter with { Mine = mine };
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

        private void SelectDomain(int? domain)
        {
            _model.Filter = _model.Filter with { Domain = domain };
            if (_skillScroll != null)
                _skillScroll.ScrollVertical = 0;
            Fill();
            if (WindowKeys.Pressing)
                GamePanel.ToThePage();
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

        private sealed partial class DomainLine : Button, IReadOut
        {
            private const int Height = 24, Pad = 5, CountWidth = 34;
            private readonly Action<int?> _onPick;
            private SkillDomainItem _item;
            private bool _has;

            public int? Domain => _item.Domain;
            public string ReadOut => _item.ReadOut;

            public DomainLine(Action<int?> onPick)
            {
                _onPick = onPick;
                CustomMinimumSize = new Vector2(0, Height);
                SizeFlagsHorizontal = SizeFlags.ExpandFill;
                FocusMode = FocusModeEnum.None;
                foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                    AddThemeStyleboxOverride(state, new StyleBoxEmpty());
                Pressed += () => _onPick(_item.Domain);
            }

            public void Fill(SkillDomainItem item)
            {
                if (_has && item == _item)
                    return;
                _has = true;
                _item = item;
                QueueRedraw();
            }

            public override void _Draw()
            {
                if (_item.Selected || GetDrawMode() != DrawMode.Normal)
                    DrawRect(new Rect2(Vector2.Zero, Size), _item.Selected ? PickedBg : HoverBg);
                DrawRect(new Rect2(Pad, Size.Y - 1, Size.X - 2 * Pad, 1), RuleBg);

                Font font = UoTheme.Font;
                float line = MathF.Round((Size.Y - font.GetHeight(UoTheme.FontSize)) / 2f + font.GetAscent(UoTheme.FontSize));
                float right = Size.X - Pad;
                DrawString(font, new Vector2(right - CountWidth, line), _item.Count.ToString(), HorizontalAlignment.Right, CountWidth, UoTheme.FontSize, UoTheme.Muted);
                string label = ListRow.Cut(font, _item.Name, right - CountWidth - Pad - Pad, UoTheme.FontSize);
                DrawString(font, new Vector2(Pad, line), label, HorizontalAlignment.Left, -1, UoTheme.FontSize, UoTheme.Ink);
            }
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
                DrawString(font, new Vector2(right - ValueWidth, line), _item.WorthText, HorizontalAlignment.Right, ValueWidth, UoTheme.FontSize, ink);
                right -= ValueWidth + Pad;

                var barRect = new Rect2(right - BarWidth, MathF.Round(middle) - 3, BarWidth, 6);
                DrawRect(barRect, EmptyBar);
                if (_item.Progress > 0f)
                    DrawRect(barRect with { Size = new Vector2(MathF.Max(1f, MathF.Round(BarWidth * _item.Progress)), 6) }, _item.Lent ? LentBar : OwnBar);
                right -= BarWidth + Pad;

                DrawLock(new Vector2(right - LockWidth + 2, MathF.Round(middle)), _item.Lock);
                right -= LockWidth + 4;

                float left = Pad + _item.Indent;
                string name = ListRow.Cut(font, _item.Name, Math.Max(0, right - left), UoTheme.FontSize);
                DrawString(font, new Vector2(left, line), name, HorizontalAlignment.Left, -1, UoTheme.FontSize, ink);

                if (two)
                {
                    float subLine = MathF.Round(Size.Y * 0.72f - font.GetHeight(Small) / 2f + font.GetAscent(Small));
                    string sub = ListRow.Cut(font, _item.SubText, Math.Max(0, Size.X - Pad - left), Small);
                    DrawString(font, new Vector2(left, subLine), sub, HorizontalAlignment.Left, -1, Small, UoTheme.Muted);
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
