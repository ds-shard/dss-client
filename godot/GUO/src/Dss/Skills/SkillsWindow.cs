// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Input.Touch;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;

namespace GUO.Dss.Skills
{
    /// <summary>
    /// The shard's skills (dss RFC-0046 §4). On the left the domains, in the middle the skills of
    /// the one that is picked, on the right all there is to know of one of them. "Minhas Skills" holds the
    /// ones the character practised, "Catálogo Completo" every one there is; a search and three filters
    /// narrow both down.
    /// </summary>
    internal sealed partial class SkillsWindow : ShardPane
    {
        private const int Wide = 1000, High = 620, DomainWidth = 230, SkillWidth = 240, Gap = 10, Margin = 24;

        /// <summary>How many of the skills that a skill helps are named.</summary>
        private const int HeirsShown = 8;

        private static SkillsWindow Window => Front<SkillsWindow>(_ => true);

        /// <summary>What the player last looked for and at, and where they left the window: it opens on the same.</summary>
        private static SkillFilter _filter = new(Mine: true);
        private static ushort? _picked;
        private static Compat.Point? _place;

        private readonly List<Control> _controls = new();
        private readonly List<SkillRow> _domains = new();
        private readonly SortedDictionary<ushort, SkillRow> _rows = new();
        private readonly VBoxContainer _domainList = Box(0), _skillList = Box(0), _about = Box(-2);
        private readonly ScrollContainer _domainScroll = Scroll(), _skillScroll = Scroll(), _aboutScroll = Scroll();
        private readonly LineEdit _search = new() { PlaceholderText = "Procurar...", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MaxLength = 40 };
        private Button _mine, _all, _layer, _attr, _difficulty, _learn, _use;
        private Label _count, _nothing;
        private uint _catalog;

        /// <summary>Opens the skills page in the panel when on, else the standalone shard skills window. False when the shard has only classic skills.</summary>
        public static bool Open()
        {
            if (!SkillSheet.On)
                return false;
            if (Ui.GamePanel.On)
            {
                Shut();
                Ui.GamePanel.Open(Ui.PageId.Skills);
                return true;
            }
            return OpenStandalone();
        }

        /// <summary>Opens the standalone shard skills window directly, bypassing the panel.</summary>
        public static bool OpenStandalone()
        {
            if (!SkillSheet.On)
                return false;
            if (Window == null)
            {
                WindowKeys.Expect();
                new SkillsWindow { Name = "DssSkillsWindow" }.Build();
            }
            return true;
        }

        /// <summary>Closes it. False when it was not open.</summary>
        public static bool Shut()
        {
            bool open = Window != null;
            Window?.Remove();
            return open;
        }

        /// <summary>Shows what changed, when it is open.</summary>
        public static void Refresh() => Window?.Fill();

        protected override IEnumerable<Control> Controls => _controls.Concat(_domains).Concat(_rows.Values);

        /// <summary>The skills on the list, from the top.</summary>
        private IEnumerable<SkillRow> Listed => _rows.Values.Where(row => row.Visible).OrderBy(row => row.GetIndex());

        /// <summary>The keyboard begins on the skill that is picked, for that is what one came to see.</summary>
        public override Control Start => _picked is ushort id && _rows.TryGetValue(id, out SkillRow row) && row.Visible ? row
            : Listed.FirstOrDefault() ?? (Control) (_filter.Mine ? _all : _mine);

        /// <summary>Left and right go from sheet to sheet, to what is picked there; up and down stay in one.</summary>
        public override Control Toward(Control from, int dx, int dy)
        {
            Control picked = _picked is ushort id ? _rows[id] : null;
            Node sheet = from.GetParent();
            if (sheet == _skillList)
                return dx < 0 ? _domains[_filter.Domain + 1 ?? 0] : dx > 0 ? _use.Visible ? _use : _learn : dy > 0 && from == Listed.Last() ? from : null;
            if (sheet == _domainList)
                return dx > 0 ? picked : dy > 0 && from == _domains[^1] ? from : null;
            return dx < 0 && (from == _use || from == _learn) ? picked : null;
        }

        /// <summary>A skill the keyboard stands on is the one the right side tells of.</summary>
        public override void Stood(Control on)
        {
            foreach ((ushort id, SkillRow row) in _rows)
                if (row == on)
                    Pick(id);
        }

        protected override void CloseByPlayer() => Remove();

        protected override void Moved(Compat.Point at) => _place = at;

        // --- what it is made of -----------------------------------------------------------------------

        private static VBoxContainer Box(int separation)
        {
            var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            box.AddThemeConstantOverride("separation", separation);
            return box;
        }

        private static ScrollContainer Scroll() => new()
        {
            MouseFilter = Control.MouseFilterEnum.Pass,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };

        private static HBoxContainer Line(int separation)
        {
            var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", separation);
            return line;
        }

        private Button Press(string text, float width, Action does)
        {
            Button button = UoTheme.Button(text, width);
            button.FocusMode = Control.FocusModeEnum.None;
            button.Pressed += does;
            _controls.Add(button);
            return button;
        }

        /// <summary>A sheet of the parchment that the client's fields are cut from, for ink to be read on.</summary>
        private static PanelContainer Sheet(ScrollContainer held, float width, bool wide)
        {
            var sheet = new PanelContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                CustomMinimumSize = new Vector2(width, 0),
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = wide ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill,
            };
            sheet.AddThemeStyleboxOverride("panel", UoTheme.Theme.GetStylebox("normal", "LineEdit"));
            sheet.AddChild(held);
            return sheet;
        }

        private void Build()
        {
            var card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            VBoxContainer body = Box(8);

            HBoxContainer head = Line(8);
            head.AddChild(_mine = Press("Minhas Skills", 130, () => Turn(_filter with { Mine = true })));
            head.AddChild(_all = Press("Catálogo Completo", 160, () => Turn(_filter with { Mine = false })));
            // The one that is open is no button any more, and reads as the title.
            foreach (Button tab in new[] { _mine, _all })
                tab.AddThemeColorOverride("font_disabled_color", UoTheme.Gold);
            _count = UoTheme.Label("", UoTheme.Ink);
            _count.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _count.HorizontalAlignment = HorizontalAlignment.Right;
            head.AddChild(_count);
            head.AddChild(Press("Fechar", 70, Remove));
            body.AddChild(head);

            HBoxContainer filters = Line(8);
            _search.Text = _filter.Text;
            _search.TextChanged += text => Show(_filter with { Text = text });
            // Enter is done with the words, and goes down to what they found.
            _search.TextSubmitted += _ =>
            {
                _search.ReleaseFocus();
                ToTheList();
            };
            _controls.Add(_search);
            filters.AddChild(_search);
            filters.AddChild(_layer = Press("", 190, () => Show(_filter with { Layer = SkillWords.Next(_filter.Layer) })));
            filters.AddChild(_attr = Press("", 150, () => Show(_filter with { Attr = SkillWords.Next(_filter.Attr) })));
            filters.AddChild(_difficulty = Press("", 140, () => Show(_filter with { Difficulty = SkillWords.Next(_filter.Difficulty) })));
            body.AddChild(filters);

            HBoxContainer sheets = Line(Gap);
            sheets.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _domainScroll.AddChild(_domainList);
            sheets.AddChild(Sheet(_domainScroll, DomainWidth, wide: false));
            _skillList.AddChild(_nothing = Prose("", UoTheme.Muted));
            _skillScroll.AddChild(_skillList);
            sheets.AddChild(Sheet(_skillScroll, 0, wide: true));
            VBoxContainer right = Box(6);
            right.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            _aboutScroll.AddChild(_about);
            right.AddChild(Sheet(_aboutScroll, SkillWidth, wide: false));
            right.AddChild(_use = Press("Usar", SkillWidth, () => Do(SkillSheet.Use)));
            right.AddChild(_learn = Press("", SkillWidth, () => Do(id => SkillSheet.Learn(id, SkillSheet.Book.State(id).Lock != SkillLock.Up))));
            sheets.AddChild(right);
            body.AddChild(sheets);
            foreach (ScrollContainer scroll in new[] { _domainScroll, _skillScroll, _aboutScroll })
                _controls.Add(scroll.GetVScrollBar());

            card.AddChild(body);
            Vector2 room = new Vector2(Client.Game.ClientBounds.Width, Client.Game.ClientBounds.Height) * ClientToArt;
            var size = new Vector2I(Math.Min(Wide, (int) room.X - Margin), Math.Min(High, (int) room.Y - Margin));
            card.Size = size;
            Fill();
            Show(card, size, _place ?? Centred(size));
        }

        /// <summary>A text that is broken where the sheet ends.</summary>
        private static Label Prose(string text, Color color)
        {
            Label label = UoTheme.Label(text, color);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.AddThemeConstantOverride("line_spacing", SkillRow.Height - (int) UoTheme.Font.GetHeight(UoTheme.FontSize));
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            label.CustomMinimumSize = new Vector2(1, 0);
            return label;
        }

        // --- what it shows ------------------------------------------------------------------------------

        private void Show(SkillFilter filter)
        {
            _filter = filter;
            Fill();
        }

        /// <summary>Shows other skills than before: whoever got here by key goes on among them.</summary>
        private void Turn(SkillFilter filter)
        {
            Show(filter);
            _skillScroll.ScrollVertical = 0;
            if (WindowKeys.Pressing)
                ToTheList();
        }

        /// <summary>Puts the keyboard on the first skill, once the key that asked for it is done with.</summary>
        private void ToTheList() => Callable.From(() =>
        {
            if (!Gone)
                WindowKeys.Go(this);
        }).CallDeferred();

        private void Pick(ushort id)
        {
            if (_picked == id)
                return;
            _picked = id;
            Fill();
            _aboutScroll.ScrollVertical = 0;
        }

        private void Do(Action<ushort> does)
        {
            if (_picked is ushort id)
                does(id);
        }

        private void Fill()
        {
            SkillBook book = SkillSheet.Book;
            _mine.Disabled = _filter.Mine;
            _all.Disabled = !_filter.Mine;
            _layer.Text = SkillWords.Of(_filter.Layer);
            _attr.Text = SkillWords.Of(_filter.Attr);
            _difficulty.Text = SkillWords.Of(_filter.Difficulty);
            if (SkillSheet.Ready && _catalog != book.Hash)
                Rebuild(book);

            List<SkillDef> found = SkillSheet.Ready ? book.Find(_filter) : new List<SkillDef>();
            // A line that is not there is not what the right side tells of.
            if (_picked is not ushort old || found.All(skill => skill.Id != old))
                _picked = found.Count > 0 ? found[0].Id : null;
            FillDomains(book);
            FillSkills(book, found);
            FillAbout(book);
        }

        /// <summary>A catalog is new to the window: its lines are made once, and then only filled.</summary>
        private void Rebuild(SkillBook book)
        {
            _catalog = book.Hash;
            // The catalog of another shard may have fewer.
            if (_filter.Domain >= book.Domains.Count)
                _filter = _filter with { Domain = null };
            foreach (SkillRow row in _domains.Concat(_rows.Values))
                row.QueueFree();
            _domains.Clear();
            _rows.Clear();
            for (int i = -1; i < book.Domains.Count; i++)
            {
                int? domain = i < 0 ? null : i;
                var row = new SkillRow(() => Turn(_filter with { Domain = domain }));
                _domains.Add(row);
                _domainList.AddChild(row);
            }
            foreach (SkillDef skill in book.Skills)
            {
                ushort id = skill.Id;
                var row = new SkillRow(() => Pick(id)) { Visible = false };
                _rows.Add(id, row);
                _skillList.AddChild(row);
            }
        }

        /// <summary>Each domain with how many of the skills that the rest of the filter lets through are of it.</summary>
        private void FillDomains(SkillBook book)
        {
            if (_domains.Count == 0)
                return;
            List<SkillDef> anywhere = book.Find(_filter with { Domain = null });
            _domains[0].Fill("Todos os domínios", anywhere.Count.ToString(), _filter.Domain == null);
            for (int i = 0; i < book.Domains.Count; i++)
                _domains[i + 1].Fill(book.Domains[i].Name, anywhere.Count(skill => skill.Domain == i).ToString(), _filter.Domain == i);
        }

        private void FillSkills(SkillBook book, List<SkillDef> found)
        {
            foreach (SkillRow row in _rows.Values)
                row.Visible = false;
            for (int i = 0; i < found.Count; i++)
            {
                SkillDef skill = found[i];
                SkillRow row = _rows[skill.Id];
                ushort worth = book.Worth(skill);
                int indent = !_filter.Mine && skill.Layer == SkillLayer.Specialty ? 14 : 0;
                row.Fill(skill.Name, SkillBook.Points(worth), indent, worth / (float) SkillBook.Cap, book.Lender(skill) != null,
                    book.State(skill.Id).Lock != SkillLock.Up, skill.Id == _picked);
                row.Visible = true;
                if (row.GetIndex() != i)
                    _skillList.MoveChild(row, i);
            }
            string many = found.Count == 1 ? "1 skill" : $"{found.Count} skills";
            _count.Text = !SkillSheet.Ready ? "" : _filter.Domain is int domain ? $"{book.Domains[domain].Name}: {many}" : many;
            _nothing.Visible = found.Count == 0;
            _nothing.Text = !SkillSheet.Ready ? "As skills ainda estão chegando..."
                : _filter with { Domain = null } != new SkillFilter(Mine: true) ? "Nenhuma skill assim."
                : _filter.Domain is int none ? $"Você ainda não praticou nada de {book.Domains[none].Name}. O Catálogo Completo mostra o que há."
                : "Você ainda não praticou nada. Faça alguma coisa, e a skill correspondente desperta aqui. O Catálogo Completo mostra todas as que existem.";
        }

        private void FillAbout(SkillBook book)
        {
            foreach (Node old in _about.GetChildren())
            {
                _about.RemoveChild(old);
                old.QueueFree();
            }
            SkillDef skill = _picked is ushort id ? book.Skill(id) : null;
            _use.Visible = skill != null && book.CanUse(skill);
            _learn.Visible = skill != null;
            if (skill == null)
                return;

            _learn.Text = book.State(skill.Id).Lock == SkillLock.Up ? "Parar de aprender" : "Voltar a aprender";
            void Say(string text, Color color) => _about.AddChild(Prose(text, color));
            void Apart() => _about.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

            Say(skill.Name, UoTheme.Heading);
            Say(skill.Role + ".", UoTheme.Ink);
            Say(SkillWords.Kin(book, skill), UoTheme.Muted);
            Apart();
            _about.AddChild(UoTheme.Label(SkillBook.Points(book.Worth(skill)), UoTheme.Heading, 2));
            foreach (string line in SkillWords.Worth(book, skill))
                Say(line, UoTheme.Ink);
            if (book.State(skill.Id).Lock != SkillLock.Up)
                Say("Parada: a prática não ensina mais nada.", UoTheme.Danger);
            if (skill.Sources.Length > 0)
            {
                Apart();
                Say("Aproveita o que você sabe de", UoTheme.Heading);
                foreach (SkillSource source in skill.Sources.OrderByDescending(book.Given).ThenByDescending(s => s.Factor))
                    Say($"{book.Skill(source.Skill).Name}: {SkillWords.Part(source.Factor)}, hoje {SkillBook.Points(book.Given(source))}",
                        book.Given(source) > 0 ? UoTheme.Ink : UoTheme.Muted);
            }
            List<(SkillDef Skill, ushort Factor)> heirs = book.Heirs(skill.Id);
            if (heirs.Count > 0)
            {
                Apart();
                Say("Ajuda em", UoTheme.Heading);
                foreach ((SkillDef heir, ushort factor) in heirs.Take(HeirsShown))
                    Say($"{heir.Name}: {SkillWords.Part(factor)}", UoTheme.Ink);
                if (heirs.Count > HeirsShown)
                    Say($"e mais {heirs.Count - HeirsShown}", UoTheme.Muted);
            }
        }
    }
}
