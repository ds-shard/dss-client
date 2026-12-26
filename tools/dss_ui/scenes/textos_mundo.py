# SPDX-License-Identifier: AGPL-3.0-or-later
"""World text, name plates and health bars following BodyScale at 100%, 50% and 250% (#27)."""

from ui import Failure

PAGE = False


def _set_scale(ui, percent: int) -> None:
    reply = ui.command(f"bodyscale self {percent}")
    if f"bodyScale={percent}%" not in reply:
        raise Failure(f"bodyscale self {percent} did not take effect: {reply!r}")


def play(ui):
    # Close the opening paperdoll so the world view is unobstructed.
    ui.command("closepaperdolls")
    ui.wait(10)

    # Enable overhead name plates (with embedded HP bar) and mobile HP display (% + bar under feet).
    reply = ui.command("worldtext on")
    if "worldtext=on" not in reply:
        raise Failure(f"worldtext on failed: {reply!r}")

    # Walk past the plaza NPC ring so the body, nameplate, health indicators and speech are unobstructed.
    for _ in range(11):
        ui.command("walk se")
        ui.wait(18)

    # 100% baseline with accented Portuguese speech, name plate and health indicators.
    ui.command("say Olá, coração! Escala 100%")
    ui.wait(25)
    ui.shot("escala-100")

    # 50% small body: overhead speech, name plate and health percentage drop to the smaller head.
    _set_scale(ui, 50)
    ui.command("say Olá, coração! Escala 50%")
    ui.wait(25)
    ui.shot("escala-50")

    # 250% colossal body: overhead speech, name plate and health percentage rise above the tall head.
    _set_scale(ui, 250)
    ui.command("say Olá, coração! Escala 250%")
    ui.wait(25)
    ui.shot("escala-250")
