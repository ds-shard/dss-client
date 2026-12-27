// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Hud;

namespace DssTests.Ui;

/// <summary>The bar of keys: which key is which place, what stands for an item that is gone, what is kept, and where it stands.</summary>
internal static class HotbarTests
{
    public static void Run(Action<bool, string> check)
    {
        Keys(check);
        Items(check);
        Places(check);
        Kept(check);
        Said(check);
        Stands(check);
    }

    private static void Keys(Action<bool, string> check)
    {
        check(HotbarModel.At("Key1") == 0 && HotbarModel.At("Key9") == 8 && HotbarModel.At("Key0") == 9, "the places go from 1 to 0, as the keys lie");
        check(HotbarModel.At("Kp1") == null && HotbarModel.At("K") == null && HotbarModel.At("Keyx") == null && HotbarModel.At(null) == null, "no other key has a place");
        check(Enumerable.Range(0, HotbarModel.Count).All(at => HotbarModel.At(HotbarModel.KeyOf(at)) == at), "a place knows its key");
        check(HotbarModel.Cap(0) == "1" && HotbarModel.Cap(9) == "0", "what is written on them");
    }

    private static void Items(Action<bool, string> check)
    {
        var potion = new Place(PlaceKind.Item, 10, "Poção", 0x0F07, 0, Stacks: true, Said: "cure potion");
        check(HotbarModel.Fits(potion, 10, 0x0F07, 0, "cure potion") == 2, "that very item comes first");
        check(HotbarModel.Fits(potion, 11, 0x0F07, 0, "3 cure potions") == 1, "another pile of the same serves");
        check(HotbarModel.Fits(potion, 11, 0x0F07, 0, "greater cure potion") == 0, "not one the shard calls something else, though it looks the same");
        check(HotbarModel.Fits(potion, 11, 0x0F07, 0x21, "cure potion") == 0 && HotbarModel.Fits(potion, 11, 0x0F0C, 0, "cure potion") == 0, "nor one of another colour or form");
        check(HotbarModel.Fits(potion, 11, 0x0F07, 0, null) == 1, "a name the shard did not say yet is nothing against it");
        var sword = new Place(PlaceKind.Item, 20, "Espada", 0x0F5E);
        check(HotbarModel.Fits(sword, 21, 0x0F5E, 0, "") == 0, "of what does not stack only that very one");
        check(HotbarModel.Fits(new Place(PlaceKind.Skill, 10, "Anatomia"), 10, 0, 0, "") == 0, "a skill is no item");

        var bar = new HotbarModel();
        bar.Put(0, potion);
        bar.Put(1, sword);
        check(bar.State(0) == PlaceState.Unseen && bar.Amount(0) == 0, "no number before the shard told one");
        check(!bar.Found(0, there: false, 0, whole: false) && bar.State(0) == PlaceState.Unseen, "with bags still shut it is not said to be gone");
        check(bar.Found(0, there: true, 7, whole: false) && bar.State(0) == PlaceState.Ready && bar.Amount(0) == 7, "found, with how many there are");
        check(!bar.Found(0, there: true, 7, whole: false), "the same again is no news");
        check(bar.Found(0, there: false, 0, whole: false) && bar.State(0) == PlaceState.UsedUp && bar.Amount(0) == 0, "what was seen and is not there any more is used up");
        check(bar[0] == potion, "and its place stays");
        bar.Follow(0, 99);
        check(bar[0].Id == 99 && bar[0].Said == "cure potion", "another pile takes its place");
        check(bar.Found(1, there: false, 0, whole: true) && bar.State(1) == PlaceState.Missing, "with every bag open, what is not there is missing");
        bar.Found(1, there: true, 1, whole: true);
        check(bar.State(1) == PlaceState.Ready && bar.Amount(1) == 0, "no number on what does not stack");
    }

    private static void Places(Action<bool, string> check)
    {
        var bar = new HotbarModel();
        var skill = new Place(PlaceKind.Skill, 7, "Anatomia");
        var macro = new Place(PlaceKind.Macro, 0, "Arco");
        bar.Put(2, skill);
        bar.Is(2, PlaceState.Ready);
        bar.Move(2, 5);
        check(bar[2].Kind == PlaceKind.Empty && bar.State(2) == PlaceState.Empty && bar[5] == skill && bar.State(5) == PlaceState.Ready, "a place moves with how it stands");
        bar.Put(6, macro);
        bar.Move(5, 6);
        check(bar[6] == skill && bar[5] == macro, "two places change with each other");
        bar.Clear(6);
        check(bar[6].Kind == PlaceKind.Empty && bar.State(6) == PlaceState.Empty, "an emptied place has nothing");
    }

    private static void Kept(Action<bool, string> check)
    {
        var bar = new HotbarModel();
        var gold = new Place(PlaceKind.Item, 0x4000_1234, "Moedas de ouro", 0x0EED, 0x21, true, true, "gold coin", 0x0EEF);
        bar.Put(0, gold);
        bar.Put(9, new Place(PlaceKind.Skill, 3, "Leitura de Runas Antigas"));
        var next = new HotbarModel();
        next.Read(bar.Write());
        check(next[0] == gold && next[9].Name == "Leitura de Runas Antigas" && next[4].Kind == PlaceKind.Empty, "what is written is read");
        check(next.State(0) == PlaceState.Unseen, "but is not said to be there");
        foreach (string broken in new[] { "", null, "não é json", "null", "[null,null]", "[{\"Kind\":1}]", "[{\"Kind\":77,\"Name\":\"x\"}]", "{}" })
        {
            next.Read(broken);
            check(Enumerable.Range(0, HotbarModel.Count).All(at => next[at].Kind == PlaceKind.Empty), $"an unsound file leaves it empty: {broken}");
        }
    }

    private static void Said(Action<bool, string> check)
    {
        foreach (PlaceState state in Enum.GetValues<PlaceState>())
            check(HotbarModel.Sign(state).Length > 0 == state is not (PlaceState.Empty or PlaceState.Ready), $"what does nothing has a sign, and only that: {state}");
        var bandages = new Place(PlaceKind.Item, 1, "Bandagens", 0x0E21, Stacks: true);
        check(HotbarModel.Why(bandages, PlaceState.Ready, 1250).StartsWith("1.250 com você"), "the number, as one reads it");
        check(HotbarModel.Tip(0, bandages, PlaceState.UsedUp, 0, taken: false).Contains("Acabou"), "the tip says what became of it");
        check(HotbarModel.Tip(3, Place.None, PlaceState.Empty, 0, taken: true).Contains("A tecla 4 já é de outra coisa"), "and when the key is another's");
        check(HotbarModel.Letters("Leitura de Runas Antigas") == "LR" && HotbarModel.Letters("anatomia") == "An" && HotbarModel.Letters("") == "?", "letters for what has no picture");
        var sample = new HotbarModel();
        sample.Sample();
        check(Enum.GetValues<PlaceState>().All(state => Enumerable.Range(0, HotbarModel.Count).Any(at => sample.State(at) == state)), "the sample shows every state");
    }

    private static void Stands(Action<bool, string> check)
    {
        // The two screens that count, in client pixels, with the orbs of each and the messages beside them.
        foreach ((int width, int height, float scale, int device) in new[] { (1280, 720, 1f, 720), (960, 540, 2f, 1080) })
        {
            OrbLayout orbs = OrbLayout.For((int) (width * scale), device, scale);
            int orb = orbs.Clear(0, scale);
            HotbarLayout bar = HotbarLayout.For(width, height, orb, 22, 1f);
            int right = bar.X + HotbarLayout.Wide(bar.Side), foot = bar.Y + HotbarLayout.High(bar.Side);
            check(bar.Side is >= HotbarLayout.Least and <= HotbarLayout.Largest, $"{width}x{height}: a place can be read");
            check(bar.X >= orb + 320 && right <= width - orb, $"{width}x{height}: between the messages and the orb");
            check(foot <= height - 22 && bar.Y > height / 2, $"{width}x{height}: over the chat line");
            check(HotbarLayout.For(width, height, orb, 60, 1f).Y == bar.Y - 38, $"{width}x{height}: it goes up with a long message");
        }
        HotbarLayout small = HotbarLayout.For(640, 480, 113, 22, 1f);
        check(small.X >= 0 && small.Y >= 0 && small.X + HotbarLayout.Wide(small.Side) <= 640 && small.Y + HotbarLayout.High(small.Side) <= 480 - 22 - 101, "a small screen: over the orb, and whole");
        HotbarLayout wide = HotbarLayout.For(2560, 1440, 0, 22, 1f);
        check(Math.Abs(wide.X + HotbarLayout.Wide(wide.Side) / 2 - 1280) <= 1 && wide.Side == HotbarLayout.Largest, "a large one: in the middle, at its largest");
    }
}
