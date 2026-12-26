# SPDX-License-Identifier: AGPL-3.0-or-later
"""The Party page: empty solo state, keyboard focus ring, inviting by targeting, and classic fallback."""

import time

from ui import Failure


def play(ui):
    # Under --classic (--no-panel), ui.manners() did not run and the panel is disabled: verify classic PartyGump opens.
    if ui.page() is None:
        ui.key("P")
        ui.wait(20)
        if ui.page() is not None:
            raise Failure("the panel opened even with --no-panel")
        ui.shot("classico")
        ui.key("Escape")
        return

    # Panel mode: verify solo empty state and focus ring on the primary action.
    ui.find("Você não está em um grupo.")
    ui.find("Sem grupo")
    ui.find("Chamar alguém")
    ui.shot("vazio")

    # Open by key so the keyboard focus ring starts on "Chamar alguém".
    ui.key("Escape")
    ui.expect(None)
    ui.key("P")
    ui.expect("Grupo")
    ui.shot("anel")

    # Trigger invite by targeting (0xBF 0x06): closes the panel and asks the shard for a target cursor.
    ui.key("Enter")
    ui.expect(None)
    end = time.time() + 5
    while True:
        journal = " ".join(str(entry) for entry in ui.state().get("journal", []))
        if "add to your party" in journal.lower() or "quem você deseja convidar" in journal.lower():
            break
        if time.time() > end:
            raise Failure(f"shard did not ask whom to invite; journal tail: {journal[-200:]!r}")
        ui.wait(6)
    ui.shot("alvo")

    # Cancel the target cursor with Escape, then reopen the page to confirm clean state.
    ui.key("Escape")
    ui.wait(12)
    ui.key("P")
    ui.expect("Grupo")
    ui.find("Você não está em um grupo.")
