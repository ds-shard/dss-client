# SPDX-License-Identifier: AGPL-3.0-or-later
"""Verify Portuguese context menus (0xBF 0x13-0x15) on the player character."""


def run(t):
    uo = t.client("ctx1").uo
    t.wait_until(lambda: uo.state.get("charID"), 15, "client never reported charID")
    me = uo.state["charID"]

    lines = t.wait_until(
        lambda: (res := uo.call(f"contextmenu {me}", timeout=10.0))
        if any("Ver meu progresso" in line for line in (res := uo.call(f"contextmenu {me}", timeout=10.0)))
        else None,
        20,
        f"context menu for {me} never returned Portuguese entries",
    )
    t.check(any("Ver meu progresso" in line for line in lines), f"missing expected entry in {lines!r}")
    t.note(f"received Portuguese context menu for {me} ({len(lines)} line(s))")
