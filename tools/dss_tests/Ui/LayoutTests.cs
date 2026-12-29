// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Keys;
using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>
/// What <c>tools/dss_ui/run.py cards</c> says of a page: each fault is made on a page that is good
/// otherwise, and is the only one found, under the name of the control.
/// </summary>
internal static class LayoutTests
{
    private static readonly Box Window = Box.Of(0, 0, 300, 200);

    public static void Run(Action<bool, string> check)
    {
        Page(check);
        Walk(check);
        Order(check);
    }

    private static void Page(Action<bool, string> check)
    {
        var list = Box.Of(10, 60, 100, 50);
        Placed[] good =
        {
            new("name", Box.Of(10, 10, 100, 20), Words: new Written[] { new("Bolsa", 40, 100), new("Um nome comprido...", 180, 100, Dots: true) }),
            new("button", Box.Of(120, 10, 60, 23), Target: true),
            new("beside it", Box.Of(180, 10, 60, 23), Target: true),
            new("row", Box.Of(10, 60, 100, 24), list, Target: true),
            new("number in the row", Box.Of(80, 62, 28, 20), list, Parent: 3),
            new("scrolled away", Box.Of(10, 400, 100, 24), list, Target: true),
            new("foot", Box.Of(10, 112, 100, 23), Target: true),
        };
        check(!LayoutModel.Faults(Window, good, 23).Any(), "a good page has no faults: words end in dots, a part lies on its row, a list goes on behind its opening");

        void Only(Placed broken, string fault, string what)
        {
            string[] found = LayoutModel.Faults(Window, good.Append(broken).ToArray(), 23).ToArray();
            check(found.Length == 1 && found[0].StartsWith("broken: ") && found[0].Contains(fault), $"{what}: {string.Join("; ", found)}");
        }
        Only(new("broken", Box.Of(200, 60, 50, 20), Words: new Written[] { new("Sobrevivência", 90, 50) }), "is cut without", "words that do not fit and have no dots");
        Only(new("broken", Box.Of(270, 60, 60, 23), Target: true), "leaves the window", "a button half outside");
        Only(new("broken", Box.Of(60, 300, 80, 24), list, Target: true), "leaves what it scrolls in", "a row wider than its list");
        Only(new("broken", Box.Of(200, 60, 40, 12), Target: true), "the least to hit is 23", "a button too low");
        Only(new("broken", Box.Of(200, 60, 12, 40), Target: true), "the least to hit is 23", "or too narrow");

        string[] over = LayoutModel.Faults(Window, good.Append(new("broken", Box.Of(150, 20, 60, 30), Target: true)).ToArray(), 23).ToArray();
        check(over.Length == 2 && over.All(fault => fault.Contains("it overlaps broken")), "a button over two others");
        Placed sword = new("sword", Box.Of(200, 60, 12, 40), Target: true, Shaped: true), cloak = new("cloak", Box.Of(190, 58, 60, 50), Target: true, Shaped: true);
        check(!LayoutModel.Faults(Window, good.Append(sword).Append(cloak).ToArray(), 23).Any(), "what answers only where it is seen may lie over another such thing, and be thin");
        check(LayoutModel.Faults(Window, new[] { sword, new Placed("button", Box.Of(195, 60, 60, 23), Target: true) }, 23).Any(fault => fault.Contains("it overlaps")), "but not over a button");
        check(!LayoutModel.Faults(Window, good.Append(new("scrolled over", Box.Of(10, 112, 100, 24), list, Target: true)).ToArray(), 23).Any(),
            "what is scrolled away lies over nothing");
        check(!LayoutModel.Faults(Window, new Placed[] { new("words", Box.Of(10, 10, 60, 12), Words: new Written[] { new("12", 60.6f, 60) }) }, 23).Any(),
            "words may be small, and less than a pixel is rounding");
    }

    private static void Walk(Action<bool, string> check)
    {
        string[] names = { "a", "b", "c" };
        bool[] always = { true, true, true };
        const int stays = WalkModel.Stays, lost = WalkModel.Lost;
        int[][] line = { new[] { stays, 1 }, new[] { 0, 2 }, new[] { 1, stays } };
        int[] ring = { 1, 2, 0 };
        string Found(int[] next, int[][] arrows, bool[] there = null) => string.Join("; ", WalkModel.Faults(names, there ?? always, 0, next, arrows));

        check(Found(ring, line) == "", "a line of three, there and back");
        check(Found(new[] { 1, 0, 0 }, new[] { new[] { 1 }, new[] { 0 }, new[] { 1 } }) == "c: the keyboard cannot reach it", "one that nothing leads to");
        check(Found(new[] { 1, 0, 0 }, line) == "c: Tab never comes to it", "Tab goes round before it");
        check(Found(new[] { 1, 0, 0 }, line, new[] { true, true, false }) == "", "which is no fault of one that is only there at times");
        check(Found(ring, new[] { new[] { 1 }, new[] { 0, 2 }, new[] { stays, stays } }) == "c: the arrows get stuck there", "one that the arrows do not leave");
        check(Found(ring, new[] { new[] { 1 }, new[] { 0, lost }, new[] { 1 } }).StartsWith("b: the keyboard goes from it to something that is not there"), "a step into nothing");
        check(!WalkModel.Faults(Array.Empty<string>(), Array.Empty<bool>(), 0, Array.Empty<int>(), Array.Empty<int[]>()).Any(), "a window with nothing in it");
    }

    private static void Order(Action<bool, string> check)
    {
        // A name, a list of six rows seen through an opening for two, and a button under it.
        Box name = Box.Of(0, 0, 50, 20), button = Box.Of(0, 90, 50, 23), opening = Box.Of(0, 30, 100, 48);
        List<int> At(float scrolled)
        {
            var spots = new List<Box> { button, name };
            var through = new List<Box?> { null, null };
            for (int i = 0; i < 6; i++)
            {
                spots.Add(Box.Of(0, 30 + 24 * i - scrolled, 100, 24));
                through.Add(opening);
            }
            return WalkModel.InOrder(spots, through, 1);
        }
        int[] read = { 1, 2, 3, 4, 5, 6, 7, 0 };
        check(new[] { 0f, 7f, 48f, 96f }.All(far => At(far).SequenceEqual(read)), "a list is read whole, and in the same order however far it is scrolled");

        Box[] grid = { Box.Of(60, 2, 50, 20), Box.Of(0, 0, 50, 20), Box.Of(0, 40, 50, 20), Box.Of(60, 41, 50, 20) };
        check(WalkModel.InOrder(grid, new Box?[4], 1).SequenceEqual(new[] { 1, 0, 2, 3 }), "by lines, from left to right");
        check(WalkModel.Nearest(grid, 1, 1, 0) == 0 && WalkModel.Nearest(grid, 1, 0, 1) == 2 && WalkModel.Nearest(grid, 1, 0, -1) == WalkModel.Stays,
            "an arrow goes to the nearest that way, or nowhere");
        check(WalkModel.Nearest(new[] { Box.Of(0, 0, 10, 10), Box.Of(100, 20, 10, 10), Box.Of(0, 60, 10, 10) }, 0, 0, 1) == 2, "what is straight ahead comes before what is off to the side");

        check(PanelSizeModel.CompactWide < PanelSizeModel.FullWide && PanelSizeModel.CompactHigh < PanelSizeModel.FullHigh,
            "compact panel is strictly smaller than full panel");
        check(PanelSizeModel.Coverage(PanelSizeModel.CompactWide, PanelSizeModel.CompactHigh, 2, 1920, 1080) <= 0.60,
            "compact panel covers at most 60% of 1920x1080 at scale 2");
    }
}
