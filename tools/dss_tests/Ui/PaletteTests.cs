// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Keys;
using GUO.Dss.Skills;
using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>The quick search's model: what is found and in which order, what stays picked, and what each line says.</summary>
internal static class PaletteTests
{
    public static void Run(Action<bool, string> check)
    {
        var keys = new KeyMap();
        List<PaletteThing> always = PaletteModel.Pages(keys).Concat(PaletteModel.Actions(keys, _ => true)).ToList();
        PaletteThing Item(uint serial, string name, string where = "Mochila", int amount = 1, bool bag = false, bool opened = true) =>
            PaletteModel.Of(new ItemLook(serial, 0x0F0C, 0, false, amount, name), where, bag, opened);
        string[] Names(PaletteModel model) => model.Found.Select(thing => thing.Name).ToArray();
        PaletteModel With(string text, params PaletteThing[] things)
        {
            var made = new PaletteModel();
            made.Take(things);
            made.Look(text);
            return made;
        }

        // Nothing written yet.
        PaletteModel all = With("", always.Append(Item(1, "Adaga")).ToArray());
        check(Names(all).Take(8).SequenceEqual(PanelMap.All.Select(page => page.Name)), "an empty field shows the pages, in the order of the panel");
        check(all.Found.Skip(8).All(thing => thing.Kind == PaletteKind.Action) && all.Found.Count == always.Count, "and then the actions, but no items");
        check(!all.Looking && !With("   ", always.ToArray()).Looking, "spaces look for nothing");

        // What is always there.
        check(always.First(thing => thing.Name == "Mapa").Key == "M" && always.First(thing => thing.Name == "Atacar").Key == "Q", "each has the key that does the same");
        KeyAction[] actions = always.Where(thing => thing.Kind == PaletteKind.Action).Select(thing => (KeyAction) thing.Id).ToArray();
        check(!actions.Intersect(new[] { KeyAction.Up, KeyAction.Down, KeyAction.Left, KeyAction.Right, KeyAction.Next, KeyAction.Previous, KeyAction.Close, KeyAction.Windows }).Any(),
            "what makes no sense from a list is not in it");
        check(!actions.Contains(KeyAction.Backpack) && !actions.Contains(KeyAction.Labyrinth) && actions.Contains(KeyAction.Rumours), "a page is not there twice, but a part of one is");
        check(PaletteModel.Actions(keys, action => !PaletteModel.IsAtTheWorld(action)).All(thing => thing.Name != "Atacar"), "an action that does not work is left out");
        var own = new KeyMap();
        own.Give(KeyAction.Map, "Q");
        check(PaletteModel.Pages(own).First(thing => thing.Name == "Mapa").Key == "Q"
            && PaletteModel.Actions(own, _ => true).First(thing => thing.Name == "Atacar").Key == "", "the keys are the player's own");
        check(Names(With("mochila", always.ToArray())).SequenceEqual(new[] { "Bolsa" }) && Names(With("atributos", always.ToArray())).SequenceEqual(new[] { "Personagem" })
            && Names(With("habilidade", always.ToArray())).SequenceEqual(new[] { "Skills" }), "a page is found by its other names too");

        // The order.
        PaletteThing[] potions =
        {
            Item(5, "Frasco que era de poção"), Item(4, "Supocao"), Item(3, "Poção de Vigor"), Item(2, "poção de cura"),
            new(PaletteKind.Skill, 9, "Poções de Cura"), Item(7, "Espada"),
        };
        check(Names(With("POCAO", potions)).SequenceEqual(new[] { "poção de cura", "Poção de Vigor", "Frasco que era de poção", "Supocao" }),
            "what begins so comes first, then a word that does, then what only holds it; accents and capitals do not matter");
        check(Names(With("cura poc", potions)).SequenceEqual(new[] { "poção de cura", "Poções de Cura" }), "words are found in any order, items before skills");
        check(Names(With("poção", potions.Reverse().ToArray())).SequenceEqual(Names(With("poção", potions))), "the order does not depend on the order things came in");
        check(With("nada disso", potions) is { Count: 0, Picked: null }, "nothing is found where there is nothing");
        check(new PaletteModel() is { Picked: null, Found.Count: 0 }, "nor in an empty list");

        // Up and down.
        PaletteModel model = With("po", potions);
        check(model.At == 0, "the best is picked");
        model.Move(-1);
        check(model.At == 0, "up stays at the top");
        model.Move(100);
        check(model.At == model.Found.Count - 1, "down stays at the end");
        model.Look("pocao");
        check(model.At == 0, "another word picks the best again");

        // The world goes on.
        model.Move(1);
        PaletteThing picked = model.Picked.Value;
        model.Take(potions.Append(Item(1, "Poção amarga")).ToArray());
        check(model.Found[0].Id == 1 && model.Picked.Value.Is(picked), "what is picked stays picked when something new comes before it");
        model.Take(potions.Where(thing => !thing.Is(picked)).ToArray());
        check(model.Picked is { Gone: true } gone && gone.Is(picked) && PaletteModel.Does(gone, false) == "" && model.Below(gone) == "Não está mais na mochila",
            "an item that went away keeps its place and says so, and Enter does nothing with it");
        model.Take(potions);
        check(model.Picked is { Gone: false } back && back.Is(picked) && model.Found.Count(thing => thing.Is(picked)) == 1, "it may come back");
        model.Take(potions.Where(thing => !thing.Is(picked)).ToArray());
        model.Look("poca");
        check(model.Found.All(thing => !thing.Gone), "another word forgets it");

        // Things of one name.
        model = With("bolsa", Item(12, "Bolsa"), Item(11, "bolsa"), Item(13, "Bolsa", "Caixa"), Item(14, "Bolsa de ervas", bag: true, opened: false), Item(15, "Bolsa de ouro", amount: 12_345));
        string Below(uint id) => model.Below(model.Found.First(thing => thing.Id == id));
        check(Below(13) == "1 de 3 com este nome · Em: Caixa" && Below(11) == "2 de 3 com este nome · Em: Mochila" && Below(12) == "3 de 3 com este nome · Em: Mochila",
            "things of one name say how many there are and where each is");
        check(Below(14) == "Ainda fechada · Em: Mochila" && Below(15) == "Quantidade: 12.345 · Em: Mochila", "a shut bag and a pile say what they are");

        // What Enter does.
        PaletteThing sword = Item(20, "Espada"), bag = Item(21, "Bolsa", bag: true);
        check(PaletteModel.Does(sword, false) == "Usar" && PaletteModel.Does(bag, false) == "Abrir" && PaletteModel.Does(sword, true) == "Escolher como alvo", "an item is used, opened or aimed at");
        check(PaletteModel.Does(new(PaletteKind.Skill, 1, "Anatomia"), false) == "Usar" && PaletteModel.Does(new(PaletteKind.Skill, 1, "Tática", Usable: false), false) == ""
            && PaletteModel.Does(new(PaletteKind.Skill, 1, "Espadas", Usable: false, Opens: true), false) == "Ver na página", "a skill is used only when it can be");

        // Skills of the shard.
        var skills = new SkillsModel();
        skills.Sample();
        PaletteThing[] known = PaletteModel.Skills(skills.Book).ToArray();
        check(known.First(thing => thing.Name == "Anatomia") is { Usable: true, About: "Vale 73,4" }
            && known.First(thing => thing.Name == "Espadas") is { Usable: false, About: "Vale 92,5 · Não se usa diretamente" }, "a skill says what it is worth, and whether it is used");
        check(!PaletteModel.Skills(new SkillBook()).Any() && PaletteModel.SkillText(0, true) == "", "none before the shard sent them");

        // Many things.
        PaletteThing[] many = Enumerable.Range(1, 250).Select(i => Item((uint) i, $"Flecha {i}")).ToArray();
        model = With("flecha", many);
        check(model.Found.Count == PaletteModel.Most && model.Count == 250 && model.Summary("x") == "100 de 250: escreva mais para achar melhor.", "a list has an end, and says so");
        check(With("flecha 249", many).Summary("") == "1 resultado" && With("flecha 24", many).Summary("Falta.") == "13 resultados · Falta.", "the foot counts, and says what may be missing");
        check(PaletteModel.Missing(false, 3).Contains("mochila") && PaletteModel.Missing(true, 1) == "Sem o que há em 1 bolsa ainda fechada." && PaletteModel.Missing(true, 0) == "",
            "what was not opened yet is told");

        model = new PaletteModel();
        model.Sample();
        check(model.Found.Select(thing => thing.Kind).Distinct().Count() == 4 && model.Found.Any(thing => thing.Gone), "the sample has all kinds, and an item that went away");
    }
}
