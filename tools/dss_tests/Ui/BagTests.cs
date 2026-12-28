// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>The bag page's model: nested bags, search, sort order, weight and splitting.</summary>
internal static class BagTests
{
    public static void Run(Action<bool, string> check)
    {
        var model = new BagModel();
        model.Reset(root: 1, rootName: "Mochila", rootOpened: true, weight: 120, weightMax: 400, gold: 1_250, held: 0, heldName: "");
        model.All.Add(new BagItem(new ItemLook(10, 0x0F5E, 0, false, 1, "Espada longa"), 1, false, false, Details: "Peso: 7 pedras\nAbençoada", BagName: "Mochila"));
        model.All.Add(new BagItem(new ItemLook(11, 0x0E76, 0x0044, false, 1, "Bolsa de cura"), 1, true, false, ChildCount: 2, Opened: true, BagName: "Mochila"));
        model.All.Add(new BagItem(new ItemLook(12, 0x0F0C, 0, false, 25, "Poção de cura"), 1, false, true, BagName: "Mochila"));
        model.All.Add(new BagItem(new ItemLook(13, 0x09D0, 0, false, 10, "Maçã"), 1, false, true, BagName: "Mochila"));
        model.All.Add(new BagItem(new ItemLook(20, 0x0E21, 0, false, 50, "Bandagens limpas"), 11, false, true, BagName: "Bolsa de cura"));
        model.All.Add(new BagItem(new ItemLook(21, 0x0E79, 0, false, 1, "Bolsinha interna"), 11, true, false, ChildCount: 1, Opened: true, BagName: "Bolsa de cura"));
        model.All.Add(new BagItem(new ItemLook(30, 0x0F07, 0, false, 3, "Poção de antídoto"), 21, false, true, BagName: "Bolsinha interna"));

        // Like with like is how a bag comes, until the player says otherwise.
        check(new BagModel().Order == BagOrder.Type, "a bag comes sorted by kind");
        Kinds(check);
        model.Order = BagOrder.Default;

        // Direct contents and stable default order.
        uint[] Serials(IReadOnlyList<BagItem> list) => list.Select(item => item.Look.Serial).ToArray();
        check(model.CurrentBag == 1 && !model.CanGoUp, "starts at the backpack");
        check(Serials(model.Visible()).SequenceEqual(new uint[] { 10, 11, 12, 13 }), "default order shows direct items of the backpack");
        check(model.Trail().Select(crumb => crumb.Name).SequenceEqual(new[] { "Mochila" }), "trail at root has only the backpack");

        // Removing an item does not reorder what remains; a newcomer goes to the end.
        model.All.RemoveAll(item => item.Look.Serial == 11);
        model.All.Add(new BagItem(new ItemLook(14, 0x0EEF, 0, false, 500, "Ouro"), 1, false, true, BagName: "Mochila"));
        check(Serials(model.Visible()).SequenceEqual(new uint[] { 10, 12, 13, 14 }), "stable default order keeps items in place and appends newcomers");
        model.All.RemoveAll(item => item.Look.Serial == 14);
        model.All.Insert(1, new BagItem(new ItemLook(11, 0x0E76, 0x0044, false, 1, "Bolsa de cura"), 1, true, false, ChildCount: 2, Opened: true, BagName: "Mochila", Kind: ItemKind.Bag));

        // Sort orders.
        model.Order = BagOrder.Name;
        check(Serials(model.Visible()).SequenceEqual(new uint[] { 11, 10, 13, 12 }), "name order ignores Portuguese accents");
        model.Order = BagOrder.Type;
        check(Serials(model.Visible())[0] == 11, "type order puts nested bags first");
        model.Order = BagOrder.Amount;
        check(Serials(model.Visible()).SequenceEqual(new uint[] { 12, 13, 11, 10 }), "amount order puts the biggest piles first");
        model.Order = BagOrder.Default;

        // Order cycling and parsing.
        check(BagModel.NextOrder(BagOrder.Type) == BagOrder.Name
            && BagModel.NextOrder(BagOrder.Name) == BagOrder.Amount
            && BagModel.NextOrder(BagOrder.Amount) == BagOrder.Default
            && BagModel.NextOrder(BagOrder.Default) == BagOrder.Type, "order cycles cleanly through all four choices");
        check(BagModel.ParseOrder("Amount") == BagOrder.Amount && BagModel.ParseOrder("bogus") == BagOrder.Type, "saved order falls back safely");
        check(BagModel.OrderName(BagOrder.Default) == "Chegada" && BagModel.OrderName(BagOrder.Amount) == "Quantidade", "order names are in Portuguese");

        // Nested bags and breadcrumbs.
        check(!model.Open(10) && model.Open(11) && model.CurrentBag == 11 && model.CanGoUp, "only containers can be opened");
        check(Serials(model.Visible()).SequenceEqual(new uint[] { 20, 21 }), "opening a nested bag shows its contents");
        check(model.Open(21) && model.Trail().Select(crumb => crumb.Name).SequenceEqual(new[] { "Mochila", "Bolsa de cura", "Bolsinha interna" }), "nested trail tracks every level");
        check(model.GoUp() && model.CurrentBag == 11 && model.Selected == 21, "going up returns to parent and keeps focus on the bag left behind");
        check(model.GoUp() && model.CurrentBag == 1 && !model.CanGoUp, "going up again returns to the backpack");

        // Disappearing nested bag falls back to the backpack.
        model.Open(21);
        model.All.RemoveAll(item => item.Look.Serial == 21);
        check(model.CurrentBag == 1, "when an open nested bag disappears, the view returns to the backpack");
        model.All.Add(new BagItem(new ItemLook(21, 0x0E79, 0, false, 1, "Bolsinha interna"), 11, true, false, ChildCount: 1, Opened: true, BagName: "Bolsa de cura"));
        model.Open(1);

        // Search across nested bags, accent-insensitive, also matching property lines.
        model.Search = "pocao";
        check(Serials(model.Visible()).SequenceEqual(new uint[] { 12, 30 }), "search finds items in the backpack and inside nested bags without accents");
        check(model.SummaryText(2, model.ScopeCount()) == "2 encontrados de 7 itens", "search summary counts matches in scope");
        model.Search = "abencoada";
        check(Serials(model.Visible()).SequenceEqual(new uint[] { 10 }), "search also matches property details");
        model.Search = "inexistente";
        check(model.Visible().Count == 0, "unmatched search returns empty");
        model.Search = "";

        // Splitting, weight and gold formatting.
        BagItem sword = model.All.First(item => item.Look.Serial == 10);
        BagItem potions = model.All.First(item => item.Look.Serial == 12);
        BagItem singlePotion = potions with { Look = potions.Look with { Amount = 1 } };
        check(!BagModel.CanSplit(sword) && !BagModel.CanSplit(singlePotion) && BagModel.CanSplit(potions), "only stackable piles of more than one can be split");
        check(model.WeightText() == "120 / 400 pedras" && !model.Overweight, "weight shows stones and limit");
        model.Weight = 420;
        check(model.Overweight, "overweight is flagged above the limit");
        check(model.GoldText() == "Ouro: 1.250", "gold uses Portuguese grouping");

        // Sample data populates every case cleanly.
        model.Sample();
        IReadOnlyList<BagItem> sampleVisible = model.Visible();
        check(sampleVisible.Count >= 30 && sampleVisible.Any(BagModel.CanSplit) && model.Picked(sampleVisible) != null && model.Worn.Name.Length > 0, "sample data has a full grid, piles, and a picked item to compare with what is worn");
    }

    /// <summary>What an item is for, and the groups a bag shows.</summary>
    private static void Kinds(Action<bool, string> check)
    {
        ItemKind Of(ushort graphic, ItemUse use = ItemUse.None, bool container = false) => ItemKindModel.Of(graphic, container, use);
        check(Of(0x0F0C) == ItemKind.Cure && Of(0x0E21) == ItemKind.Cure && Of(0x0F7A) == ItemKind.Reagent && Of(0x0EED) == ItemKind.Money, "potions, bandages, reagents and money by their picture");
        check(Of(0x1BF2) == ItemKind.Material && Of(0x103B) == ItemKind.Food && Of(0x1F2D) == ItemKind.Writing && Of(0x0F3F) == ItemKind.Weapon, "ingots, bread, scrolls and arrows too");
        check(Of(0x0E86, ItemUse.Weapon) == ItemKind.Tool, "a pickaxe is wielded, and is a tool");
        check(Of(0x0F5E, ItemUse.Weapon) == ItemKind.Weapon && Of(0x1415, ItemUse.Armour) == ItemKind.Armour && Of(0x1F03, ItemUse.Clothes) == ItemKind.Clothes, "the rest by what the client's data says of it");
        check(Of(0x0F0C, container: true) == ItemKind.Bag && Of(0x3FFF) == ItemKind.Other, "what holds things is a bag, and what nobody knows is something else");
        check(Enum.GetValues<ItemKind>().All(kind => ItemKindModel.Name(kind).Length > 0) && Enum.GetValues<ItemKind>().Select(ItemKindModel.Name).Distinct().Count() == Enum.GetValues<ItemKind>().Length, "every kind has a name of its own");

        var model = new BagModel();
        model.Sample();
        IReadOnlyList<BagItem> shown = model.Visible();
        IReadOnlyList<ItemGroup> groups = model.Groups(shown);
        check(groups[0].Name == "Bolsas" && groups.Select(group => group.Name).Distinct().Count() == groups.Count, "the bags first, and no kind twice");
        check(groups.SelectMany(group => group.Items).SequenceEqual(shown) && shown.Count == model.ScopeCount(), "every item is in one group, in the order it is shown");
        model.Order = BagOrder.Name;
        check(model.Groups(model.Visible()) is { Count: 1 } one && one[0].Name == "", "in another order there are no groups");
        BagItem pile = shown.First(item => item.Look.Amount == 27);
        check(model.KindText(pile) == "Cura e poções · 27" && model.KindText(groups[0].Items[0]).StartsWith("Bolsa · "), "under a name, the kind and how many");
    }
}
