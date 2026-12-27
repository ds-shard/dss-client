# SPDX-License-Identifier: AGPL-3.0-or-later
"""The Character page: equipment slots, attributes, stat locks, war mode, buffs and classic fallback."""

from ui import Failure


def play(ui):
    # Under --classic (--no-panel), ui.manners() did not run and the panel stays off.
    # The classic paperdoll auto-opens on login, so C closes it and a second C re-opens it.
    if ui.page() != "Personagem":
        ui.key("C")
        ui.wait(25)
        ui.key("C")
        ui.wait(25)
        if ui.page() is not None:
            raise Failure(f"the panel opened even with --no-panel: {ui.page()!r}")
        ui.shot("classico")
        ui.key("Escape")
        return

    # Verify core sections are visible on the page.
    ui.find("Equipamento")
    ui.find("Atributos e combate")
    ui.find("Efeitos ativos")
    ui.find("Força")
    ui.find("Destreza")
    ui.find("Inteligência")
    ui.find("Abrir mochila")
    ui.shot("padrao")

    # Open by key so keyboard navigation lands on the equipment grid with the gold ring.
    ui.key("Escape")
    ui.expect(None)
    ui.key("C")
    ui.expect("Personagem")
    ui.shot("anel")

    # Move across equipment slots and step right into the stat-lock button.
    ui.key("Right")
    ui.wait(10)
    ui.key("Right")
    ui.wait(10)
    ui.shot("foco-slot")

    # Cycle the Strength stat lock by clicking it: + Subir -> - Descer -> = Travado -> + Subir.
    lock_btn = ui.find("+ Subir")
    ui.click(lock_btn)
    ui.wait(15)
    ui.find("- Descer")
    ui.shot("trava-descer")
    ui.click(ui.find("- Descer"))
    ui.wait(15)
    ui.find("= Travado")
    ui.click(ui.find("= Travado"))
    ui.wait(15)
    ui.find("+ Subir")

    # Toggle peace/war mode button in the header and switch back.
    war_btn = ui.find("Entrar em guerra")
    ui.click(war_btn)
    ui.wait(15)
    ui.find("Entrar em paz")
    ui.shot("guerra")
    ui.click(ui.find("Entrar em paz"))
    ui.wait(15)
    ui.find("Entrar em guerra")

    # Follow the backpack shortcut to the Bag page and return with Escape.
    ui.click("Abrir mochila")
    ui.expect("Bolsa")
    ui.key("Escape")
    ui.expect("Personagem")
