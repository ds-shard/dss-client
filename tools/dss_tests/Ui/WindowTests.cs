// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>Where windows go when they are dragged, stretched, moved together and opened, on a screen of 960x540.</summary>
internal static class WindowTests
{
    private const float Wide = 960, High = 540;

    private static readonly Box Sheet = Box.Of(100, 60, 400, 300);

    public static void Run(Action<bool, string> check)
    {
        Box Stick(float x, float y, params Box[] others) => Magnet.Stick(Box.Of(x, y, 200, 150), others, Wide, High);
        check(Stick(9, 7) == Box.Of(0, 0, 200, 150), "a window sticks to a corner of the screen");
        check(Stick(751, 380) == Box.Of(760, 390, 200, 150), "it sticks to the lower right corner too");
        check(Stick(-8, 200) == Box.Of(0, 200, 200, 150), "what goes a little over the edge comes back");
        check(Stick(40, 200) == Box.Of(40, 200, 200, 150), "far from everything it stays where it is dragged");
        check(Stick(508, 150, Sheet) == Box.Of(500, 150, 200, 150), "it sticks to the side of another window");
        check(Stick(508, 66, Sheet) == Box.Of(500, 60, 200, 150), "beside another its top draws to the other's top");
        check(Stick(508, 217, Sheet) == Box.Of(500, 210, 200, 150), "beside another its foot draws to the other's foot");
        check(Stick(508, 375, Sheet) == Box.Of(508, 375, 200, 150), "a window that does not lie beside another is not drawn to its side");
        check(Stick(106, 365, Sheet) == Box.Of(100, 360, 200, 150), "it sticks under another, and to its left edge");

        Box Stretch(Box window, params Box[] others) => Magnet.Stretch(window, others, Wide, High);
        check(Stretch(Box.Of(500, 60, 452, 292), Sheet) == Box.Of(500, 60, 460, 300), "a corner that is dragged draws to the edge of the screen and to the foot of its neighbour");
        check(Stretch(Box.Of(600, 100, 200, 200), Sheet) == Box.Of(600, 100, 200, 200), "and stays where nothing is near");

        Box[] three = { Sheet, Box.Of(500, 60, 200, 100), Box.Of(700, 100, 100, 100), Box.Of(100, 400, 100, 100) };
        check(Magnet.Touch(three[0], three[1]) && !Magnet.Touch(three[0], three[2]), "two windows touch when they share a part of an edge");
        check(!Magnet.Touch(Box.Of(0, 0, 10, 10), Box.Of(10, 10, 10, 10)), "a corner alone is no touch");
        check(Magnet.Group(0, three).Order().SequenceEqual(new[] { 0, 1, 2 }), "what hangs together goes on from window to window");
        check(Magnet.Group(3, three).Count == 1, "a window by itself goes alone");

        check(Magnet.Place(200, 100, Array.Empty<Box>(), Wide, High) == (380, 220), "the first window goes to the middle");
        check(Magnet.Place(300, 200, new[] { Sheet }, Wide, High) == (500, 60), "the next goes beside it, where it covers nothing");
        (float x, float y) = Magnet.Place(420, 400, new[] { Box.Of(0, 0, 940, 520) }, Wide, High);
        check((x, y) == (540, 140), "with no room left it covers as little as it can, in a corner");
        check(Magnet.Place(1200, 700, new[] { Sheet }, Wide, High) == (0, 0), "a window larger than the screen begins where the screen does");

        foreach (PageId id in Enum.GetValues<PageId>())
        {
            WindowSize size = WindowSize.Of(id);
            check(size.Wide >= size.LeastWide && size.High >= size.LeastHigh && size.Wide <= Wide && size.High <= High, $"{id}: its window fits a screen of 1920x1080 at a scale of 2");
        }
        WindowSize map = WindowSize.Of(PageId.Map);
        check(map.LeastWide + WindowSize.Of(PageId.Character).LeastWide <= Wide, "the map finds room beside the character on that screen");
        check(map.Fit(10, 10, 960, 540) == (map.LeastWide, map.LeastHigh) && map.Fit(2000, 2000, 960, 540) == (960, 540), "a window is not made smaller than its page, nor larger than the screen");
    }
}
