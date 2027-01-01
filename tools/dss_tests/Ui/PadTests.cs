// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Keys;

namespace DssTests.Ui;

/// <summary>What each button of a pad does, in a window and out of it.</summary>
internal static class PadTests
{
    public static void Run(Action<bool, string> check)
    {
        string[] buttons = { "DpadUp", "DpadDown", "DpadLeft", "DpadRight", "A", "B", "X", "Y", "LeftShoulder", "RightShoulder", "Start", "LeftStick", "RightStick" };
        check(buttons.Append("Back").All(b => PadModel.Of(b, false, false, false) == PadDeed.None), "with no window open every button is the game's");
        check(buttons.All(b => PadModel.Of(b, false, false, true) == PadDeed.None) && PadModel.Of("Back", false, false, true) == PadDeed.NextWindow,
            "a window the pad is not in leaves it all but the way in");

        PadDeed In(string button, bool panel) => PadModel.Of(button, true, panel, true);
        foreach (bool panel in new[] { false, true })
        {
            check(In("DpadUp", panel) == PadDeed.Up && In("DpadDown", panel) == PadDeed.Down && In("DpadLeft", panel) == PadDeed.Left && In("DpadRight", panel) == PadDeed.Right,
                "the arrows go about in a window");
            check(In("A", panel) == PadDeed.Press && In("B", panel) == PadDeed.Back && In("Y", panel) == PadDeed.Actions && In("Back", panel) == PadDeed.NextWindow,
                "the round buttons press, go back and list what can be done");
            check(new[] { "X", "Start", "LeftStick", "RightStick" }.All(b => In(b, panel) == PadDeed.None), "the other buttons stay the game's");
        }
        check(In("LeftShoulder", true) == PadDeed.PageBefore && In("RightShoulder", true) == PadDeed.PageAfter, "the shoulders turn the panel's pages");
        check(In("LeftShoulder", false) == PadDeed.ScrollUp && In("RightShoulder", false) == PadDeed.ScrollDown, "in a window with no pages they scroll");

        check(PadModel.Repeats(PadDeed.Down) && PadModel.Repeats(PadDeed.ScrollUp) && !PadModel.Repeats(PadDeed.Press) && !PadModel.Repeats(PadDeed.PageAfter) && !PadModel.Repeats(PadDeed.Back),
            "what moves goes on while it is held, and what does something does it once");
        check(PadModel.Again(1000, 1) == 1350 && PadModel.Again(1000, 2) == 1460, "it waits a while first, and then goes on faster");

        check(PadModel.Stands("Enter") == PadDeed.Press && PadModel.Stands("Esc") == PadDeed.Back && PadModel.Stands("F") == PadDeed.Actions && PadModel.Stands("Ctrl+Tab") == PadDeed.PageAfter,
            "the keys at the foot of a page have their buttons");
        check(PadModel.Stands("Ctrl+F") == PadDeed.None && PadModel.Stands("Shift+Enter") == PadDeed.None, "a key that no button stands for is not told of");
        check(PadModel.Shoulders("PlayStation") == "L1 R1" && PadModel.Shoulders("Nintendo") == "L R" && PadModel.Shoulders("Generic") == "LB RB", "the shoulders go by the name on the pad");
    }
}
