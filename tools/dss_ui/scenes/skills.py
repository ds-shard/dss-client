# SPDX-License-Identifier: AGPL-3.0-or-later
"""The Skills page: Minhas skills vs catalog, filters, search, keyboard focus ring, and classic fallback."""

from ui import Failure


def play(ui):
    # Under --classic (--no-panel), K opens the standalone shard SkillsWindow (or classic skills gump).
    if ui.page() is None:
        ui.key("K")
        ui.wait(30)
        if ui.page() is not None:
            raise Failure(f"the panel opened even with --no-panel: {ui.page()!r}")
        ui.shot("classico")
        ui.key("Escape")
        return

    # If the shard does not negotiate skills_ext, verify the clean fallback view and its button.
    if ui.sees("Este servidor usa as skills clássicas."):
        ui.find("Abrir janela de sempre")
        ui.shot("fallback")
        ui.key("Escape")
        ui.expect(None)
        ui.key("K")
        ui.expect("Skills")
        ui.shot("anel")
        ui.click("Abrir janela de sempre")
        ui.wait(25)
        ui.expect(None)
        ui.shot("classico-fallback")
        ui.key("Escape")
        return

    # Shard skills_ext mode: wait briefly for catalog and states to arrive.
    ui.wait(30)
    ui.find("Minhas skills")
    ui.find("Catálogo")
    ui.shot("minhas")

    # Switch to full catalog and inspect trunk/specialty hierarchy.
    ui.click("Catálogo")
    ui.wait(15)
    ui.find("Todos os domínios")
    ui.shot("catalogo")

    # Filter by layer (Troncos -> Especialidades -> Troncos e especialidades).
    ui.click("Troncos e especialidades")
    ui.find("Troncos")
    ui.click("Troncos")
    ui.find("Especialidades")
    ui.shot("filtro")
    ui.click("Especialidades")
    ui.find("Troncos e especialidades")

    # Search using Ctrl+F (accent-insensitive), verify match or empty state, then clear with Escape.
    ui.key("F", ctrl=True)
    ui.type("esp")
    ui.key("Enter")
    ui.wait(10)
    ui.shot("busca")
    ui.key("Escape")
    ui.wait(10)

    # Return to Minhas skills and reopen by key K to inspect keyboard focus ring.
    ui.click("Minhas skills")
    ui.wait(10)
    ui.key("Escape")
    ui.expect(None)
    ui.key("K")
    ui.expect("Skills")
    ui.key("Down")
    ui.wait(10)
    ui.shot("anel")
