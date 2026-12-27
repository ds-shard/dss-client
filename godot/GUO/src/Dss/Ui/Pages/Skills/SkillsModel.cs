// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Skills;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>A domain entry for the left column of the skills page.</summary>
    internal readonly record struct SkillDomainItem(int? Domain, string Name, int Count, bool Selected)
    {
        public string ReadOut => $"{Name} | {Count}";
    }

    /// <summary>A row in the skills list: value, optional secondary base/effective note, lock state and hierarchy indent.</summary>
    internal readonly record struct SkillRowItem(
        ushort Id,
        string Name,
        string WorthText,
        string SubText,
        float Progress,
        bool Lent,
        SkillLock Lock,
        int Indent,
        bool IsSpecialty,
        bool Selected,
        bool CanUse)
    {
        public bool Faint => Progress <= 0f;

        public string ReadOut => SubText.Length > 0
            ? $"{Name} | {WorthText} ({SubText}) | {SkillsModel.LockText(Lock)}"
            : $"{Name} | {WorthText} | {SkillsModel.LockText(Lock)}";
    }

    /// <summary>A skill source contribution shown in the detail pane.</summary>
    internal readonly record struct SkillSourceItem(string Name, string Part, string Given, bool HasGiven);

    /// <summary>A skill that benefits from the selected skill.</summary>
    internal readonly record struct SkillHeirItem(string Name, string Part);

    /// <summary>Everything shown in the right-hand detail pane for the selected skill.</summary>
    internal sealed record SkillDetailItem(
        SkillDef Skill,
        SkillState State,
        ushort Worth,
        string WorthText,
        string BaseEffectiveLine,
        string Kin,
        IReadOnlyList<string> WorthLines,
        string LockText,
        SkillLock Lock,
        bool CanUse,
        string LearnText,
        IReadOnlyList<SkillSourceItem> Sources,
        IReadOnlyList<SkillHeirItem> Heirs,
        int MoreHeirsCount);

    /// <summary>
    /// State and presentation logic for the panel's Skills page. Pure: no Godot and no <c>World</c>,
    /// so <c>tools/dss_tests</c> verifies it directly.
    /// </summary>
    internal sealed class SkillsModel
    {
        /// <summary>Maximum number of heir skills listed in the detail pane.</summary>
        public const int HeirsShown = 8;

        private SkillBook _book = new();

        public SkillBook Book => _book;

        /// <summary>Whether the server negotiated <c>skills_ext</c> (false triggers classic fallback view).</summary>
        public bool SkillsExtOn { get; private set; }

        /// <summary>Whether both the catalog and character states have arrived.</summary>
        public bool Ready => SkillsExtOn && _book.Hash != 0 && _book.HasStates;

        /// <summary>Current view filter ("Minhas skills" vs full catalog, search, domain, layer, attr, difficulty).</summary>
        public SkillFilter Filter { get; set; } = new(Mine: true);

        /// <summary>Selected skill ID, or null when nothing is selected.</summary>
        public ushort? Picked { get; set; }

        /// <summary>Whether any narrowing filter (domain, layer, attribute, difficulty) is active.</summary>
        public bool HasFilters => Filter.Domain != null || Filter.Layer != null || Filter.Attr != null || Filter.Difficulty != null;

        /// <summary>Updates the model from the live shard skill sheet.</summary>
        public void Update(SkillBook book, bool skillsExtOn)
        {
            _book = book ?? new SkillBook();
            SkillsExtOn = skillsExtOn;
            if (Filter.Domain >= _book.Domains.Count)
                Filter = Filter with { Domain = null };
        }

        /// <summary>Clears the active search text.</summary>
        public void ClearSearch() => Filter = Filter with { Text = "" };

        /// <summary>Clears domain, layer, attribute and difficulty filters.</summary>
        public void ClearFilters() => Filter = Filter with { Domain = null, Layer = null, Attr = null, Difficulty = null };

        /// <summary>Domain rows with counts for all skills matching the rest of the current filter.</summary>
        public IReadOnlyList<SkillDomainItem> Domains()
        {
            if (!Ready)
                return Array.Empty<SkillDomainItem>();

            List<SkillDef> anywhere = _book.Find(Filter with { Domain = null });
            var items = new List<SkillDomainItem>(_book.Domains.Count + 1)
            {
                new(null, "Todos os domínios", anywhere.Count, Filter.Domain == null),
            };
            for (int i = 0; i < _book.Domains.Count; i++)
            {
                int domain = i;
                items.Add(new SkillDomainItem(domain, _book.Domains[i].Name, anywhere.Count(skill => skill.Domain == domain), Filter.Domain == domain));
            }
            return items;
        }

        /// <summary>Visible skill rows matching the current filter, keeping <see cref="Picked"/> valid.</summary>
        public IReadOnlyList<SkillRowItem> Rows()
        {
            if (!Ready)
            {
                Picked = null;
                return Array.Empty<SkillRowItem>();
            }

            List<SkillDef> found = _book.Find(Filter);
            if (Picked is not ushort old || found.All(skill => skill.Id != old))
                Picked = found.Count > 0 ? found[0].Id : null;

            var rows = new List<SkillRowItem>(found.Count);
            foreach (SkillDef skill in found)
            {
                SkillState state = _book.State(skill.Id);
                SkillSource? lender = _book.Lender(skill);
                ushort worth = _book.Worth(skill);
                string sub = SubText(state, worth, lender != null);
                int indent = !Filter.Mine && skill.Layer == SkillLayer.Specialty ? 14 : 0;
                rows.Add(new SkillRowItem(
                    skill.Id,
                    skill.Name,
                    SkillBook.Points(worth),
                    sub,
                    Math.Clamp(worth / (float) SkillBook.Cap, 0f, 1f),
                    lender != null,
                    state.Lock,
                    indent,
                    skill.Layer == SkillLayer.Specialty,
                    skill.Id == Picked,
                    _book.CanUse(skill)));
            }
            return rows;
        }

        /// <summary>Detail data for the currently selected skill, or null when none is available.</summary>
        public SkillDetailItem Detail()
        {
            if (!Ready || Picked is not ushort id || _book.Skill(id) is not { } skill)
                return null;

            SkillState state = _book.State(id);
            SkillSource? lender = _book.Lender(skill);
            ushort worth = _book.Worth(skill);
            string baseEffective = BaseEffectiveSummary(state, worth, lender != null);

            var sources = skill.Sources
                .OrderByDescending(_book.Given)
                .ThenByDescending(source => source.Factor)
                .Select(source =>
                {
                    ushort given = _book.Given(source);
                    return new SkillSourceItem(_book.Skill(source.Skill).Name, SkillWords.Part(source.Factor), SkillBook.Points(given), given > 0);
                })
                .ToList();

            List<(SkillDef Skill, ushort Factor)> allHeirs = _book.Heirs(id);
            var heirs = allHeirs.Take(HeirsShown).Select(heir => new SkillHeirItem(heir.Skill.Name, SkillWords.Part(heir.Factor))).ToList();

            return new SkillDetailItem(
                skill,
                state,
                worth,
                SkillBook.Points(worth),
                baseEffective,
                SkillWords.Kin(_book, skill),
                SkillWords.Worth(_book, skill),
                LockText(state.Lock),
                state.Lock,
                _book.CanUse(skill),
                LearnButtonText(state.Lock),
                sources,
                heirs,
                Math.Max(0, allHeirs.Count - HeirsShown));
        }

        /// <summary>Summary line showing domain and skill count.</summary>
        public string SummaryText(int count)
        {
            if (!Ready)
                return "";
            string many = Words.Count(count, "skill", "skills");
            return Filter.Domain is int domain && domain >= 0 && domain < _book.Domains.Count
                ? $"{_book.Domains[domain].Name}: {many}"
                : many;
        }

        /// <summary>Heading and guidance shown when the list has nothing to display.</summary>
        public (string Head, string Why) EmptyText()
        {
            if (!SkillsExtOn)
                return ("Este servidor usa as skills clássicas.", "Abra a janela de sempre para ver e ajustar suas skills.");
            if (!Ready)
                return ("As skills ainda estão chegando...", "Aguardando o catálogo e o seu progresso do servidor.");
            if (Filter with { Domain = null } != new SkillFilter(Mine: true))
                return ("Nenhuma skill encontrada.", "Ajuste a busca ou os filtros para ver outras skills.");
            if (Filter.Domain is int domain && domain >= 0 && domain < _book.Domains.Count)
                return ($"Você ainda não praticou {_book.Domains[domain].Name}.", "O Catálogo mostra todas as skills deste domínio.");
            return ("Você ainda não praticou nenhuma skill.", "Faça algo no mundo para despertar uma skill, ou abra o Catálogo.");
        }

        public static string LockSymbol(SkillLock lockState) => lockState switch
        {
            SkillLock.Up => "▲",
            SkillLock.Down => "▼",
            _ => "■",
        };

        public static string LockText(SkillLock lockState) => lockState switch
        {
            SkillLock.Up => "Subindo",
            SkillLock.Down => "Descendo",
            _ => "Travada",
        };

        public static string LearnButtonText(SkillLock lockState) =>
            lockState == SkillLock.Up ? "Parar de aprender" : "Voltar a aprender";

        private static string SubText(SkillState state, ushort worth, bool lent)
        {
            if (lent)
                return state.Base > 0 ? $"emprestado · base {SkillBook.Points(state.Base)}" : "emprestado · base 0,0";
            if (worth != state.Base)
                return $"base {SkillBook.Points(state.Base)}";
            if (state.Effective > 0 && state.Effective != state.Base)
                return $"efetivo {SkillBook.Points(state.Effective)}";
            return "";
        }

        private static string BaseEffectiveSummary(SkillState state, ushort worth, bool lent)
        {
            if (lent)
                return $"Emprestado: {SkillBook.Points(worth)} · Base: {SkillBook.Points(state.Base)}";
            if (state.Effective > 0 && state.Effective != state.Base)
                return $"Efetivo: {SkillBook.Points(state.Effective)} · Base: {SkillBook.Points(state.Base)}";
            if (worth != state.Base)
                return $"Efetivo: {SkillBook.Points(worth)} · Base: {SkillBook.Points(state.Base)}";
            return "";
        }

        /// <summary>
        /// Loads sample shard skills covering long Portuguese names, trunk/specialty hierarchy,
        /// effective != base (lent, buffed and debuffed), locked vs up vs down, usable vs passive,
        /// cap value (100,0) and an empty domain in "Minhas skills".
        /// </summary>
        public void Sample()
        {
            var book = new SkillBook();
            var domains = new List<SkillDomain>
            {
                new("combate", "Combate"),
                new("oficios", "Ofícios"),
                new("conhecimento", "Conhecimento"),
                new("rituais", "Rituais"),
            };
            var skills = new List<SkillDef>
            {
                new(0, 0, SkillLayer.Trunk, null, SkillAttr.For, SkillDifficulty.Average, SkillKind.Passive,
                    Array.Empty<SkillSource>(), "espadas", "Espadas", "Luta com lâminas de uma ou duas mãos"),
                new(1, 0, SkillLayer.Specialty, 0, SkillAttr.For, SkillDifficulty.Hard, SkillKind.Passive,
                    new[] { new SkillSource(0, 5000) }, "montantes", "Montantes", "Golpes pesados com espadas grandes"),
                new(2, 0, SkillLayer.Specialty, 0, SkillAttr.Des, SkillDifficulty.Easy, SkillKind.Passive,
                    new[] { new SkillSource(0, 5000) }, "laminas_leves", "Lâminas Leves", "Precisão e rapidez com lâminas curtas"),
                new(3, 0, SkillLayer.Trunk, null, SkillAttr.For, SkillDifficulty.Average, SkillKind.Passive,
                    Array.Empty<SkillSource>(), "escudos", "Escudos e Defesa de Torre", "Aparar golpes e proteger o grupo"),
                new(4, 1, SkillLayer.Trunk, null, SkillAttr.Int, SkillDifficulty.Average, SkillKind.Craft,
                    Array.Empty<SkillSource>(), "alquimia", "Alquimia", "Preparar extratos, óleos e elixires"),
                new(5, 1, SkillLayer.Specialty, 4, SkillAttr.Int, SkillDifficulty.Hard, SkillKind.Craft,
                    new[] { new SkillSource(4, 6000) }, "pocoes", "Poções de Cura e Antídotos", "Misturas para curar ferimentos e venenos"),
                new(6, 1, SkillLayer.Trunk, null, SkillAttr.For, SkillDifficulty.Hard, SkillKind.Craft,
                    Array.Empty<SkillSource>(), "ferraria", "Ferraria de Armaduras Pesadas e Escudos", "Forjar chapas e escudos resistentes"),
                new(7, 2, SkillLayer.Trunk, null, SkillAttr.Int, SkillDifficulty.Easy, SkillKind.Active,
                    Array.Empty<SkillSource>(), "anatomia", "Anatomia", "Reconhecer pontos vitais e ferimentos"),
                new(8, 2, SkillLayer.Trunk, null, SkillAttr.Von, SkillDifficulty.VeryHard, SkillKind.Active,
                    new[] { new SkillSource(7, 2500) }, "sobrevivencia", "Sobrevivência nas Terras Áridas e Cavernas", "Orientação, abrigo e resistência longe da cidade"),
                new(9, 3, SkillLayer.Trunk, null, SkillAttr.Von, SkillDifficulty.VeryHard, SkillKind.Ritual,
                    Array.Empty<SkillSource>(), "circulos", "Conjuração de Círculos Arcanos", "Desenhar e manter selos ritualísticos"),
                new(10, 3, SkillLayer.Specialty, 9, SkillAttr.Int, SkillDifficulty.Hard, SkillKind.Ritual,
                    new[] { new SkillSource(9, 5000) }, "runas", "Leitura de Runas Antigas", "Interpretar inscrições e pergaminhos"),
            };

            book.Take(new SkillNews.Piece(Hash: 42, DecayFloor: 700, Index: 0, Count: 1, domains, skills));
            book.Take(new SkillNews.All(new List<SkillState>
            {
                new(0, 850, 925, 880, SkillBook.Cap, SkillLock.Up),     // buffed: effective > base
                new(2, 0, 0, 0, SkillBook.Cap, SkillLock.Locked),       // locked & lent from Espadas (42,5 vs base 0,0)
                new(3, 600, 520, 640, SkillBook.Cap, SkillLock.Up),     // debuffed: effective < base
                new(4, 482, 482, 550, SkillBook.Cap, SkillLock.Down),   // descending with peak
                new(5, 310, 360, 310, SkillBook.Cap, SkillLock.Up),     // specialty practiced & buffed
                new(6, 245, 245, 245, SkillBook.Cap, SkillLock.Up),     // long Portuguese name
                new(7, 734, 734, 734, SkillBook.Cap, SkillLock.Locked), // usable & locked
                new(8, 1000, 1000, 1000, SkillBook.Cap, SkillLock.Up),  // cap value (100,0) & usable
            }));
            book.Take(new SkillNews.Usable(new List<ushort> { 7, 8 }));

            _book = book;
            SkillsExtOn = true;
            Filter = new SkillFilter(Mine: true);
            Picked = 0;
        }
    }
}
