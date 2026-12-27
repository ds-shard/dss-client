// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Keys;
using GUO.Dss.Skills;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>What the quick search finds, in the order the kinds stand in when nothing else tells two apart.</summary>
    internal enum PaletteKind
    {
        Page, Action, Item, Skill,
    }

    /// <summary>One thing the quick search can find.</summary>
    /// <param name="Id">Which one of its kind: a <see cref="PageId"/>, a <see cref="KeyAction"/>, a serial or a skill's number.</param>
    /// <param name="Key">The key that does the same, as the player reads it.</param>
    /// <param name="Also">Other words it is found by, that are not shown.</param>
    /// <param name="Where">The bag an item is in.</param>
    /// <param name="About">What there is to say of it in small letters.</param>
    /// <param name="Look">What an item looks like.</param>
    /// <param name="Opens">An item that opens, as a bag does; a skill that has a page to be read on.</param>
    /// <param name="Usable">Whether it can be used at all.</param>
    /// <param name="Gone">It was here when the player began to look, and is not any more.</param>
    internal readonly record struct PaletteThing(PaletteKind Kind, uint Id, string Name, string Key = "", string Also = "",
        string Where = "", string About = "", ItemLook Look = default, bool Opens = false, bool Usable = true, bool Gone = false)
    {
        public bool Is(PaletteThing other) => Kind == other.Kind && Id == other.Id;
    }

    /// <summary>
    /// What the quick search looks through, what it finds and which of it is picked. Without Godot or the
    /// world, so <c>tools/dss_tests</c> can check it.
    /// </summary>
    internal sealed class PaletteModel
    {
        /// <summary>The most lines there are: past these it is quicker to write one more letter.</summary>
        public const int Most = 100;

        /// <summary>How many things of one name there are, and which of them each is.</summary>
        private readonly Dictionary<uint, (int At, int Of)> _alike = new();

        private List<PaletteThing> _told = new(), _all = new();
        private int _at;

        public string Text { get; private set; } = "";

        /// <summary>What the lines show, the best first.</summary>
        public IReadOnlyList<PaletteThing> Found { get; private set; } = Array.Empty<PaletteThing>();

        /// <summary>How many things were found, shown or not.</summary>
        public int Count { get; private set; }

        public int At => _at;

        public PaletteThing? Picked => _at < Found.Count ? Found[_at] : null;

        /// <summary>Whether the player wrote something to look for.</summary>
        public bool Looking => !string.IsNullOrWhiteSpace(Text);

        /// <summary>The player wrote something else: the best of what is found is picked.</summary>
        public void Look(string text)
        {
            Text = text ?? "";
            _all = _told.ToList();
            _at = 0;
            Find();
        }

        /// <summary>
        /// Takes what there is to find just now. What is picked stays picked, wherever it stands. An item that
        /// went away keeps its line until the player writes again, or Enter would go to the one that took its place.
        /// </summary>
        public void Take(IReadOnlyList<PaletteThing> things)
        {
            if (things.SequenceEqual(_told))
                return;
            _told = things.ToList();
            var here = _told.Select(thing => (thing.Kind, thing.Id)).ToHashSet();
            PaletteThing? picked = Picked;
            _all = _told.Concat(Found.Where(thing => thing.Kind == PaletteKind.Item && !here.Contains((thing.Kind, thing.Id)))
                .Select(thing => thing with { Gone = true })).ToList();
            Find();
            if (picked is { } old && IndexOf(old) is var now and >= 0)
                _at = now;
        }

        /// <summary>Goes up or down the list, and stays at its ends.</summary>
        public void Move(int by) => _at = Math.Clamp(_at + by, 0, Math.Max(0, Found.Count - 1));

        public void Pick(PaletteThing thing)
        {
            if (IndexOf(thing) is var at and >= 0)
                _at = at;
        }

        private int IndexOf(PaletteThing thing)
        {
            for (int i = 0; i < Found.Count; i++)
                if (Found[i].Is(thing))
                    return i;
            return -1;
        }

        // --- finding ----------------------------------------------------------------------------------

        private void Find()
        {
            _alike.Clear();
            foreach (IGrouping<string, PaletteThing> alike in _all.Where(thing => thing is { Kind: PaletteKind.Item, Gone: false })
                .OrderBy(thing => Words.Plain(thing.Where), StringComparer.Ordinal).ThenBy(thing => thing.Id).GroupBy(thing => Words.Plain(thing.Name)))
            {
                int of = alike.Count(), at = 0;
                if (of > 1)
                    foreach (PaletteThing thing in alike)
                        _alike[thing.Id] = (++at, of);
            }

            List<PaletteThing> found;
            if (Looking)
            {
                string looked = string.Join(' ', Words.Plain(Text).Split(' ', StringSplitOptions.RemoveEmptyEntries));
                string[] words = looked.Split(' ');
                found = _all.Select(thing => (Thing: thing, Name: Words.Plain(thing.Name), Rank: Rank(thing, looked, words)))
                    .Where(one => one.Rank >= 0)
                    .OrderBy(one => one.Rank).ThenBy(one => one.Thing.Kind).ThenBy(one => one.Name, StringComparer.Ordinal)
                    .ThenBy(one => Words.Plain(one.Thing.Where), StringComparer.Ordinal).ThenBy(one => one.Thing.Id)
                    .Select(one => one.Thing).ToList();
            }
            else
            {
                // Nothing is looked for yet: where one can go and what one can do, in the order they were given.
                found = _all.Where(thing => thing.Kind is PaletteKind.Page or PaletteKind.Action).OrderBy(thing => thing.Kind).ToList();
            }
            Count = found.Count;
            Found = found.Take(Most).ToList();
            Move(0);
        }

        /// <summary>
        /// How well a thing answers to what was written: 0 when its name begins so, 1 when words in it do, 2
        /// when it only holds that, 3 when another word for it does, and -1 when it does not answer at all.
        /// </summary>
        private static int Rank(PaletteThing thing, string looked, string[] words)
        {
            string name = Words.Plain(thing.Name);
            if (name.StartsWith(looked, StringComparison.Ordinal))
                return 0;
            if (words.All(word => Begins(name, word)))
                return 1;
            if (words.All(name.Contains))
                return 2;
            string also = $"{name} {Words.Plain(thing.Also)}";
            return words.All(also.Contains) ? 3 : -1;
        }

        /// <summary>Whether a word of a text begins so.</summary>
        private static bool Begins(string text, string word)
        {
            for (int at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
                if (at == 0 || !char.IsLetterOrDigit(text[at - 1]))
                    return true;
            return false;
        }

        // --- what is always there ------------------------------------------------------------------------

        /// <summary>The pages of the panel. A page is found by what the keys that go to it are called too.</summary>
        public static IEnumerable<PaletteThing> Pages(KeyMap keys) => PanelMap.All.Select(page => new PaletteThing(
            PaletteKind.Page, (uint) page.Id, page.Name, keys.Cap(page.Key), page.Id == PageId.Skills ? "Habilidades Perícias" : string.Join(' ',
                KeyMap.Defaults.Where(entry => PanelMap.Of(entry.Action) == page.Id && !IsPart(entry.Action)).Select(entry => entry.Name))));

        /// <summary>
        /// The actions that do something when they are picked from a list. Walking and going round what is near
        /// are not among them: those are done by holding a key or pressing it over and over. Neither is what
        /// only opens a page, for the page is there itself.
        /// </summary>
        public static IEnumerable<PaletteThing> Actions(KeyMap keys, Func<KeyAction, bool> works) => KeyMap.Defaults
            .Where(entry => (IsPart(entry.Action) || IsDeed(entry.Action)) && works(entry.Action))
            .Select(entry => new PaletteThing(PaletteKind.Action, (uint) entry.Action,
                entry.Action == KeyAction.Help ? "Ver todas as teclas" : entry.Name, keys.Cap(entry.Action), entry.Action == KeyAction.Help ? "Ajuda" : ""));

        /// <summary>Whether an action goes to a part of a page that the page's own key does not go to.</summary>
        public static bool IsPart(KeyAction action) =>
            LabyrinthModel.TabOfAction(action) != null && PanelMap.All.All(page => page.Key != action);

        /// <summary>Whether an action is done to what is in focus in the world.</summary>
        public static bool IsAtTheWorld(KeyAction action) =>
            action is KeyAction.Interact or KeyAction.Actions or KeyAction.Examine or KeyAction.Attack;

        private static bool IsDeed(KeyAction action) => IsAtTheWorld(action) || action is KeyAction.WarMode or KeyAction.Talk or KeyAction.Help;

        /// <summary>The skills of the shard's own catalog, with what the character has of each.</summary>
        public static IEnumerable<PaletteThing> Skills(SkillBook book) => book.Skills.Select(skill => new PaletteThing(
            PaletteKind.Skill, skill.Id, skill.Name, About: SkillText(book.Worth(skill), book.CanUse(skill)), Opens: true, Usable: book.CanUse(skill)));

        /// <summary>What the line of a skill says under its name. What it is worth, in tenths, is told once it is worth something.</summary>
        public static string SkillText(ushort worth, bool usable) =>
            string.Join(" · ", new[] { worth > 0 ? $"Vale {SkillBook.Points(worth)}" : "", usable ? "" : "Não se usa diretamente" }.Where(part => part.Length > 0));

        // --- what it says ----------------------------------------------------------------------------------

        public static string KindName(PaletteKind kind) => kind switch
        {
            PaletteKind.Page => "Página",
            PaletteKind.Action => "Ação",
            PaletteKind.Item => "Item",
            _ => "Habilidade",
        };

        /// <summary>What the line of a thing says under its name.</summary>
        public string Below(PaletteThing thing)
        {
            if (thing.Kind != PaletteKind.Item)
                return thing.About;
            if (thing.Gone)
                return "Não está mais na mochila";
            var said = new List<string>();
            if (thing.Look.Amount > 1)
                said.Add($"Quantidade: {Words.Number(thing.Look.Amount)}");
            if (thing.About.Length > 0)
                said.Add(thing.About);
            if (thing.Where.Length > 0)
                said.Add($"Em: {thing.Where}");
            // Before the bag it is in, for that is what gets cut.
            if (_alike.TryGetValue(thing.Id, out (int At, int Of) alike))
                said.Insert(0, $"{alike.At} de {alike.Of} com este nome");
            return string.Join(" · ", said);
        }

        /// <summary>What Enter does with a thing, or nothing when it does not do anything.</summary>
        public static string Does(PaletteThing thing, bool targeting) => thing.Kind switch
        {
            PaletteKind.Page => "Abrir",
            PaletteKind.Action => "Fazer",
            PaletteKind.Item => thing.Gone ? "" : targeting ? "Escolher como alvo" : thing.Opens ? "Abrir" : "Usar",
            _ => thing.Usable ? "Usar" : thing.Opens ? "Ver na página" : "",
        };

        /// <summary>The line under the list: how much there is, and what may be missing.</summary>
        public string Summary(string missing)
        {
            if (!Looking)
                return "Escreva para achar também os itens da mochila e as habilidades.";
            string many = Count > Found.Count ? $"{Found.Count} de {Words.Number(Count)}: escreva mais para achar melhor."
                : Words.Count(Count, "resultado", "resultados");
            return Count > Found.Count || missing.Length == 0 ? many : $"{many} · {missing}";
        }

        /// <summary>What may be missing from the items, for the client knows only of what was opened.</summary>
        public static string Missing(bool packOpened, int shutBags) =>
            !packOpened ? "A mochila ainda não foi aberta, e pode haver mais nela."
            : shutBags > 0 ? $"Sem o que há em {Words.Count(shutBags, "bolsa ainda fechada", "bolsas ainda fechadas")}."
            : "";

        // --- things made up ----------------------------------------------------------------------------------

        /// <summary>All four kinds at once, long names, items of one name, a pile, and one that went away.</summary>
        public void Sample()
        {
            var keys = new KeyMap();
            var bag = new BagModel();
            bag.Sample();
            var skills = new SkillsModel();
            skills.Sample();
            List<PaletteThing> things = Pages(keys).Concat(Actions(keys, _ => true)).ToList();
            things.AddRange(bag.All.Select(item => Of(item.Look, item.BagName, item.IsContainer, item.Opened)));
            things.Add(Of(new ItemLook(900, 0x0F5E, 0, false, 1, "Espada longa"), "Mochila"));
            things.Add(Of(new ItemLook(901, 0x0F5E, 0x0480, false, 1, "Espada longa"), "Sacola de ferramentas de ferreiro"));
            things.Add(Of(new ItemLook(902, 0x0F3F, 0, false, 60_000, "Estacas de madeira de lei apontadas para a armadilha do corredor"), "Bolsa de poções e reagentes raros"));
            PaletteThing lost = Of(new ItemLook(903, 0x0F0C, 0, false, 1, "Essência que acabou de ser usada"), "Mochila");
            things.AddRange(Skills(skills.Book));
            Take(things.Append(lost).ToList());
            Look("es");
            Take(things);
            _at = Math.Min(3, Found.Count - 1);
        }

        /// <summary>An item of the backpack.</summary>
        public static PaletteThing Of(ItemLook look, string where, bool isBag = false, bool opened = true) => new(
            PaletteKind.Item, look.Serial, string.IsNullOrWhiteSpace(look.Name) ? "Item sem nome" : look.Name,
            Where: where, About: isBag && !opened ? "Ainda fechada" : "", Look: look, Opens: isBag);
    }
}
