# SPDX-License-Identifier: AGPL-3.0-or-later
"""A mouse button pressed over a window and let go outside it, and the other way round (#63)."""

from ui import Failure

PAGE = False
EDGE = (3, 300)  # beside the panel at every scale: it leaves a little of the world to be seen


def press(ui, at, button, pressed):
    x, y = ui._at(at)
    ui.mcp.call("guo_input", kind="motion", x=x, y=y)
    ui.mcp.call("guo_input", kind="button", x=x, y=y, button=button, pressed=pressed)
    ui.wait(6)


def where(ui):
    state = ui.state()
    return state.get("player") or state


def play(ui):
    ui.open("labirinto")
    # Down over the panel and up outside: the panel must not think that it is still down.
    for button in ("Middle", "Right"):
        press(ui, "Bestiário", button, True)
        press(ui, EDGE, button, False)
        if ui.page() is None:
            ui.open("labirinto")
    ui.click("Bolsa")
    ui.expect("Bolsa")
    ui.click("Labirinto")
    ui.expect("Labirinto")
    ui.shot("solto-fora")

    # Down in the world, where the right button walks, and up over the panel: the character stops, the panel stays.
    press(ui, EDGE, "Right", True)
    ui.wait(40)
    press(ui, "Bestiário", "Right", False)
    ui.wait(60)
    ui.expect("Labirinto")
    before = where(ui)
    ui.wait(60)
    after = where(ui)
    if {k: before.get(k) for k in ("x", "y")} != {k: after.get(k) for k in ("x", "y")}:
        raise Failure(f"the character walks on: {before} and then {after}")
    ui.shot("solto-dentro")
