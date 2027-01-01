// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Keys;

namespace DssTests.Ui;

/// <summary>When the ring of the keyboard comes and goes.</summary>
internal static class RingTests
{
    public static void Run(Action<bool, string> check)
    {
        var ring = new RingModel();
        check(!ring.Seen, "a window that opens shows no ring");
        check(!ring.Key() && ring.Seen, "the first key that goes about only brings it");
        check(ring.Key() && ring.Seen, "the next one does what it is for");

        ring.Mouse(2);
        check(ring.Seen, "a knock on the mouse leaves it");
        ring.Mouse(2);
        ring.Mouse(-2);
        check(!ring.Seen, "the mouse that goes on, whichever way, puts it away");
        ring.Mouse(50);
        check(!ring.Key(), "then a key brings it again before anything else");
        ring.Mouse(RingModel.Meant - 1);
        check(ring.Key(), "a key forgets how far the mouse had gone");
        ring.Mouse(RingModel.Meant - 1);
        check(ring.Seen, "so a little more of it does nothing");

        ring.Hide();
        check(!ring.Seen && !ring.Key(), "a click or a step puts it away at once");
    }
}
