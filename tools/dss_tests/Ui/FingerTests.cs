// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.ShardUi;

namespace DssTests.Ui;

/// <summary>What a finger on a window does: a tap, a long press, a push and a drag.</summary>
internal static class FingerTests
{
    public static void Run(Action<bool, string> check)
    {
        var finger = new FingerModel();
        finger.Down(100, 100, waits: true, scrolls: true);
        check(finger.Now == Touching.Resting && finger.Move(104, 107) == Touching.Resting && finger.Up(), "a finger that rolls a little taps");
        check(!finger.Up() && !finger.Held(), "a finger that is gone does nothing more");

        finger.Down(100, 100, waits: true, scrolls: true);
        check(finger.Move(103, 80) == Touching.Scrolling && finger.Move(160, 80) == Touching.Scrolling, "a push up or down moves the list, and goes on doing so");
        check(!finger.Held() && !finger.Up(), "a push is neither a long press nor a tap");

        finger.Down(100, 100, waits: true, scrolls: true);
        check(finger.Move(120, 104) == Touching.Pressing && !finger.Up(), "sideways it takes the thing out of the list");
        finger.Down(100, 100, waits: true, scrolls: false);
        check(finger.Move(100, 120) == Touching.Pressing, "with nothing to move along a push drags");

        finger.Down(100, 100, waits: true, scrolls: false);
        check(finger.Held() && finger.Move(150, 150) == Touching.None && !finger.Up(), "after a long press the finger does nothing more");

        finger.Down(100, 100, waits: false, scrolls: false);
        check(finger.Now == Touching.Pressing && !finger.Held() && !finger.Up(), "paper is dragged from the start, however long it is held");
        finger.Down(100, 100, waits: false, scrolls: true);
        check(finger.Up(), "a tap between the lines of a list is a tap");

        check(FingerModel.Suits(2560, 1600, 274, 3) && FingerModel.Suits(2000, 1200, 224, 2) && FingerModel.Suits(1280, 800, 149, 1), "our windows suit a tablet");
        check(!FingerModel.Suits(2400, 1080, 400, 2) && !FingerModel.Suits(3120, 1440, 500, 3), "and no telephone");
        check(!FingerModel.Suits(1600, 2560, 274, 3), "nor a tablet that stands upright, where no page has room");
    }
}
