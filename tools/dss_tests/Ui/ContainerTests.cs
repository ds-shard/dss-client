// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>The dual-pane container window's model: titles, weight parsing, shared search/order and transfers.</summary>
internal static class ContainerTests
{
    public static void Run(Action<bool, string> check)
    {
        // Titles and labels in Portuguese.
        check(ContainerModel.TitleFor(ContainerKind.Bank, "bank box") == "Banco", "bank box always reads as Banco");
        check(ContainerModel.TitleFor(ContainerKind.Corpse, "") == "Corpo", "unnamed corpse reads as Corpo");
        check(ContainerModel.TitleFor(ContainerKind.Corpse, "a corpse") == "Corpo", "generic corpse reads as Corpo");
        check(ContainerModel.TitleFor(ContainerKind.Corpse, "corpo de goblin") == "Corpo de goblin", "named corpse is capitalized");
        check(ContainerModel.TitleFor(ContainerKind.Container, "") == "Baú", "unnamed container reads as Baú");
        check(ContainerModel.TitleFor(ContainerKind.Container, "wooden box") == "Wooden box", "named container is capitalized");
        check(ContainerModel.DropLabel(ContainerKind.Bank) == "No Banco"
            && ContainerModel.DropLabel(ContainerKind.Corpse) == "No Corpo"
            && ContainerModel.DropLabel(ContainerKind.Container) == "No Baú", "drop labels match container kind");
        check(ContainerModel.TransferVerb(ContainerSide.Source) == "Pegar →"
            && ContainerModel.TransferVerb(ContainerSide.Backpack) == "← Guardar", "transfer verbs show direction");

        // OPL weight extraction.
        check(ContainerModel.ParseWeight("Contents: 5/125 items, 120/400 stones") == "120 / 400 pedras", "ratio weight parses in Portuguese");
        check(ContainerModel.ParseWeight("Blessed\nWeight: 18 stones") == "18 pedras", "single weight line parses");
        check(ContainerModel.ParseWeight("Peso: 1 pedra") == "1 pedra", "Portuguese singular weight parses");
        check(ContainerModel.ParseWeight("Nothing special") == "", "missing weight returns empty string");

        // Dual-pane model setup and shared search / sort order.
        var model = new ContainerModel();
        model.Reset(
            sourceRoot: 50,
            sourceName: "baú antigo",
            kind: ContainerKind.Container,
            sourceOpened: true,
            sourceWeight: "12 / 400 pedras",
            packRoot: 1,
            packOpened: true,
            playerWeight: 80,
            playerWeightMax: 400,
            playerGold: 500,
            held: 0,
            heldName: "");
        model.Source.All.Add(new BagItem(new ItemLook(51, 0x0E76, 0x0044, false, 1, "Bolsa interna"), 50, true, false, 1, true, "", "Baú antigo"));
        model.Source.All.Add(new BagItem(new ItemLook(52, 0x0F0C, 0, false, 10, "Poção de cura"), 50, false, true, 0, false, "", "Baú antigo"));
        model.Source.All.Add(new BagItem(new ItemLook(53, 0x0E21, 0, false, 20, "Bandagens"), 51, false, true, 0, false, "", "Bolsa interna"));
        model.Backpack.All.Add(new BagItem(new ItemLook(10, 0x0F0C, 0, false, 2, "Poção menor"), 1, false, true, 0, false, "", "Mochila"));
        model.Backpack.All.Add(new BagItem(new ItemLook(11, 0x0F5E, 0, false, 1, "Espada"), 1, false, false, 0, false, "", "Mochila"));

        check(model.Source.RootName == "Baú antigo" && model.Backpack.RootName == "Mochila", "both sides keep their root names");
        check(model.TargetBag(ContainerSide.Source) == 1 && model.TargetBag(ContainerSide.Backpack) == 50, "each side targets the opposite open bag");

        // Shared search filters both sides and nested bags without accents.
        model.Search = "pocao";
        IReadOnlyList<BagItem> src = model.Source.Visible();
        IReadOnlyList<BagItem> pack = model.Backpack.Visible();
        check(src.Select(i => i.Look.Serial).SequenceEqual(new uint[] { 52 }), "search filters source container");
        check(pack.Select(i => i.Look.Serial).SequenceEqual(new uint[] { 10 }), "search filters backpack simultaneously");
        check(model.ClearSearch() && !model.Searching && !model.ClearSearch(), "clear search resets both sides once");

        // Shared sort order syncs both sides.
        model.Order = BagOrder.Amount;
        check(model.Source.Order == BagOrder.Amount && model.Backpack.Order == BagOrder.Amount, "sort order applies to both sides");
        model.Order = BagOrder.Default;

        // Selection and nested target tracking.
        check(model.Source.Open(51) && model.TargetBag(ContainerSide.Backpack) == 51, "opening a nested bag on the left aims transfers from the backpack into it");
        model.Select(ContainerSide.Source, 53);
        var picked = model.Picked(model.Source.Visible(), model.Backpack.Visible());
        check(picked is { Side: ContainerSide.Source, Item.Look.Serial: 53 }, "picked returns the selected item on the active side");

        // Summary text appends weight only when present.
        check(ContainerModel.VesselOf(ContainerKind.Container) == VesselKind.Chest && ContainerModel.VesselOf(ContainerKind.Bank) == VesselKind.Strongbox
            && ContainerModel.VesselOf(ContainerKind.Corpse) == VesselKind.Corpse, "each kind of container is drawn as what it is");

        // Sample data populates both sides with plenty of items to scroll.
        model.Sample();
        IReadOnlyList<BagItem> sampleSource = model.Source.Visible();
        IReadOnlyList<BagItem> samplePack = model.Backpack.Visible();
        check(sampleSource.Count >= 30 && samplePack.Count >= 30, "sample populates both sides with scrollable grids");
        check(model.Picked(sampleSource, samplePack) is { Item: { } samplePicked } && BagModel.CanSplit(samplePicked), "sample selects a splittable item");
    }
}
