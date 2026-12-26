// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Keys;
using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>The panel's shell and the kit: which page follows which, what each key is about, and the words.</summary>
internal static class PanelTests
{
    public static void Run(Action<bool, string> check)
    {
        PageId[] all = PanelMap.All.Select(entry => entry.Id).ToArray();
        check(all.SequenceEqual(Enum.GetValues<PageId>()), "every page is in the panel, once");
        check(all.Select(PanelMap.Key).Distinct().Count() == all.Length, "and each has a key of its own");
        check(all.All(id => KeyMap.Defaults.Any(entry => entry.Action == PanelMap.Key(id) && entry.Keys.Length > 0)), "that is on the keyboard");
        check(all.All(id => PanelMap.Of(PanelMap.Key(id)) == id), "a page's key is about that page");
        check(PanelMap.Of(KeyAction.Status) == PageId.Character && PanelMap.Of(KeyAction.Essences) == PageId.Labyrinth
            && PanelMap.Of(KeyAction.Attack) == null && PanelMap.Of(KeyAction.None) == null, "other keys are about a part of a page, or about none");

        check(all.All(id => PanelMap.Named(PanelMap.Slug(id)) == id), "a page is found by its name on a command line");
        check(PanelMap.Slug(PageId.Options) == "opcoes" && PanelMap.Named("Opções") == PageId.Options && PanelMap.Named("nada") == null, "with accents or without");

        check(PanelMap.Next(PageId.Character, 1, all) == PageId.Bag && PanelMap.Next(PageId.Character, -1, all) == PageId.Options
            && PanelMap.Next(PageId.Options, 1, all) == PageId.Character, "the next page goes round the end, both ways");
        PageId[] some = { PageId.Bag, PageId.Map };
        check(PanelMap.Next(PageId.Skills, 1, some) == PageId.Map && PanelMap.Next(PageId.Skills, -1, some) == PageId.Bag
            && PanelMap.Next(PageId.Options, 1, some) == PageId.Bag && PanelMap.Next(PageId.Character, -1, some) == PageId.Map, "from a page that is left out too");
        check(PanelMap.Next(PageId.Skills, 1, Array.Empty<PageId>()) == PageId.Skills, "and with none to go to one stays");

        check(Words.Has("Poção de Cura Maior", "cura pocao") && !Words.Has("Poção de Cura", "cura veneno") && Words.Has("tudo", "  "), "a search minds no accents, capitals or order");
        check(Words.Has(null, "") && !Words.Has(null, "a"), "nor a thing without a name");
        check(Words.Number(1234567) == "1.234.567" && Words.Number(-1000) == "-1.000" && Words.Number(0) == "0", "numbers have points");
        check(Words.Many(9999) == "9999" && Words.Many(12345) == "12 mil" && Words.Many(3_460_000) == "3,4 mi" && Words.Many(2_000_000) == "2 mi", "and are short in a corner");
        check(Words.Count(1, "item", "itens") == "1 item" && Words.Count(0, "item", "itens") == "0 itens" && Words.Count(1200, "item", "itens") == "1.200 itens", "one or many");
    }
}
