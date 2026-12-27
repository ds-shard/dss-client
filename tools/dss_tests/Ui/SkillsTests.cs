// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Skills;
using GUO.Dss.Ui;

namespace DssTests.Ui;

/// <summary>The skills page's model: mine vs catalog, hierarchy, base vs effective, locks, fallback and empty states.</summary>
internal static class SkillsTests
{
    public static void Run(Action<bool, string> check)
    {
        var model = new SkillsModel();

        // Non-skills_ext fallback state.
        model.Update(new SkillBook(), skillsExtOn: false);
        check(!model.SkillsExtOn && !model.Ready, "without skills_ext the model stays in classic fallback mode");
        check(model.Domains().Count == 0 && model.Rows().Count == 0 && model.Detail() == null, "fallback mode returns no domains, rows or detail");
        check(model.EmptyText().Head == "Este servidor usa as skills clássicas.", "fallback mode explains classic skills");

        // Unloaded / empty book while skills_ext is on.
        model.Update(new SkillBook(), skillsExtOn: true);
        check(model.SkillsExtOn && !model.Ready, "empty book with skills_ext is not ready yet");
        check(model.SummaryText(0) == "", "summary is blank before catalog arrives");
        check(model.EmptyText().Head == "As skills ainda estão chegando...", "unloaded book shows waiting message");

        // Loaded empty character states (valid catalog, no states practised).
        var emptyBook = new SkillBook();
        emptyBook.Take(new SkillNews.Piece(99, 700, 0, 1,
            new List<SkillDomain> { new("combate", "Combate") },
            new List<SkillDef>
            {
                new(0, 0, SkillLayer.Trunk, null, SkillAttr.For, SkillDifficulty.Average, SkillKind.Passive,
                    Array.Empty<SkillSource>(), "espadas", "Espadas", "Luta com espadas"),
            }));
        emptyBook.Take(new SkillNews.All(new List<SkillState>()));
        model.Update(emptyBook, skillsExtOn: true);
        check(model.Ready && model.Rows().Count == 0, "empty character in Minhas skills has zero rows");
        check(model.EmptyText().Head == "Você ainda não praticou nenhuma skill.", "empty character gets helpful guidance");
        model.Filter = model.Filter with { Domain = 0 };
        check(model.EmptyText().Head == "Você ainda não praticou Combate.", "empty domain names that domain");
        model.Filter = new SkillFilter(Mine: false);
        check(model.Rows().Count == 1 && model.Picked == 0, "catalog shows unpracticed skills and selects first");

        // Rich sample data covers all edge cases.
        model.Sample();
        check(model.SkillsExtOn && model.Ready, "sample model is ready with shard skills");
        IReadOnlyList<SkillDomainItem> domains = model.Domains();
        check(domains.Count == 5 && domains[0].Name == "Todos os domínios" && domains[0].Count == 8, "sample Minhas skills counts 8 discovered/trained skills across 4 domains");
        check(domains[4].Name == "Rituais" && domains[4].Count == 0, "Rituais domain has zero trained skills in Minhas skills");

        IReadOnlyList<SkillRowItem> mine = model.Rows();
        check(mine.Count == 8, "Minhas skills shows all practiced or locked skills");
        check(mine[0].Id == 8 && mine[0].WorthText == "100,0" && mine[0].CanUse && mine[0].Lock == SkillLock.Up, "cap skill (100,0) sorts first and is usable");
        check(mine.Any(r => r.Id == 0 && r.WorthText == "92,5" && r.SubText == "base 85,0"), "buffed skill shows effective value and base note");
        check(mine.Any(r => r.Id == 2 && r.WorthText == "42,5" && r.Lent && r.Lock == SkillLock.Locked && r.SubText == "emprestado · base 0,0"),
            "locked lent specialty shows lent value, base 0,0 and locked state");
        check(mine.Any(r => r.Id == 3 && r.WorthText == "60,0" && r.SubText == "efetivo 52,0"), "debuffed skill shows both base and lower effective value");
        check(mine.Any(r => r.Id == 4 && r.Lock == SkillLock.Down), "sample includes a descending skill");
        check(mine.Any(r => r.Name.Length > 35), "sample includes long Portuguese skill names");

        // Detail pane exposes base vs effective, lock badge, heirs and actions.
        model.Picked = 0;
        SkillDetailItem detail = model.Detail();
        check(detail != null && detail.Skill.Id == 0 && detail.BaseEffectiveLine == "Efetivo: 92,5 · Base: 85,0", "detail shows effective vs base for buffed skill");
        check(detail.Heirs.Count == 2 && !detail.CanUse && detail.LearnText == "Parar de aprender", "Espadas lists its two heirs and offers to stop learning");
        model.Picked = 7;
        SkillDetailItem anatomy = model.Detail();
        check(anatomy != null && anatomy.CanUse && anatomy.Lock == SkillLock.Locked && anatomy.LearnText == "Voltar a aprender", "locked usable skill offers both use and resume learning");

        // Catalog mode shows full trunk/specialty hierarchy with indentation.
        model.Filter = new SkillFilter(Mine: false);
        IReadOnlyList<SkillRowItem> catalog = model.Rows();
        check(catalog.Count == 11, "catalog shows all 11 sample skills");
        int swordsIdx = catalog.ToList().FindIndex(r => r.Id == 0);
        int greatIdx = catalog.ToList().FindIndex(r => r.Id == 1);
        int lightIdx = catalog.ToList().FindIndex(r => r.Id == 2);
        check(swordsIdx >= 0 && greatIdx == swordsIdx + 1 && lightIdx == swordsIdx + 2, "specialties appear right below their trunk in catalog");
        check(catalog[swordsIdx].Indent == 0 && catalog[greatIdx].Indent == 14 && catalog[lightIdx].Indent == 14, "specialties are indented in catalog mode");
        check(model.Domains()[4].Count == 2, "Rituais shows its 2 skills in catalog mode");

        // Search and filters work without accents, and Back-style helpers reset them.
        model.Filter = model.Filter with { Text = "pocoes" };
        check(model.Rows().Select(r => r.Id).SequenceEqual(new ushort[] { 5 }), "accent-insensitive search finds Poções");
        model.ClearSearch();
        check(model.Filter.Text == "", "ClearSearch clears text");
        model.Filter = model.Filter with { Domain = 0, Layer = SkillLayer.Specialty, Attr = SkillAttr.Des };
        check(model.HasFilters && model.Rows().Select(r => r.Id).SequenceEqual(new ushort[] { 2 }), "combined filters narrow to Lâminas Leves");
        check(model.SummaryText(1) == "Combate: 1 skill", "summary includes domain name and singular count");
        model.ClearFilters();
        check(!model.HasFilters, "ClearFilters resets all narrowing filters");

        // Lock symbols and labels.
        check(SkillsModel.LockSymbol(SkillLock.Up) == "▲" && SkillsModel.LockText(SkillLock.Up) == "Subindo", "up lock symbol and text");
        check(SkillsModel.LockSymbol(SkillLock.Down) == "▼" && SkillsModel.LockText(SkillLock.Down) == "Descendo", "down lock symbol and text");
        check(SkillsModel.LockSymbol(SkillLock.Locked) == "■" && SkillsModel.LockText(SkillLock.Locked) == "Travada", "locked symbol and text");

        // Domain out of range after catalog switch is clamped safely.
        model.Filter = model.Filter with { Domain = 10 };
        model.Update(emptyBook, skillsExtOn: true);
        check(model.Filter.Domain == null, "out-of-range domain resets to all domains");
    }
}
