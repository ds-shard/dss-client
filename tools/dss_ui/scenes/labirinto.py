# SPDX-License-Identifier: AGPL-3.0-or-later
"""The page of the Labyrinth: embedded sub-tabs, empty states, history, keyboard shortcuts, and --classic."""

import time


def _wait_for_text(ui, text, timeout=8.0):
    end = time.time() + timeout
    while time.time() < end:
        if ui.sees(text):
            return
        ui.wait(10)
    ui.find(text, within=1)


def play(ui):
    # Classic fallback (--no-panel): standalone ShardWindows still open cleanly.
    if ui.page() is None:
        ui.key("L")
        _wait_for_text(ui, "portal")
        ui.shot("classico-hora")
        ui.key("Escape")
        ui.wait(15)
        ui.key("U")
        _wait_for_text(ui, "Nível")
        ui.shot("classico-progresso")
        ui.key("Escape")
        ui.wait(15)
        return

    # Panel mode starts on Labirinto -> Progresso (opened by key V in ui.manners).
    _wait_for_text(ui, "Nível")
    ui.shot("progresso")

    # Click Hora sub-tab by mouse and verify live server UiTree content.
    ui.click("Hora")
    _wait_for_text(ui, "portal")
    ui.shot("hora")

    # Click Bestiário sub-tab: fresh explorer gets text instead of a window, so it settles to empty state.
    ui.click("Bestiário")
    _wait_for_text(ui, "Seu bestiário está vazio.")
    ui.shot("bestiario-vazio")

    # Escape steps back to the previous sub-tab (Hora) before closing the panel.
    ui.key("Escape")
    ui.expect("Labirinto")
    _wait_for_text(ui, "portal")
    ui.shot("voltar-hora")

    # Pressing a different Labyrinth key switches tabs instead of closing the panel.
    ui.key("N")
    ui.expect("Labirinto")
    _wait_for_text(ui, "Nenhum boato ouvido.")
    ui.shot("boatos-vazio")

    # Epitáfios empty state by mouse click.
    ui.click("Epitáfios")
    _wait_for_text(ui, "Nenhum epitáfio ainda.")
    ui.shot("epitafios-vazio")

    # Pressing L switches to Hora; pressing L again while Hora is active closes the panel.
    ui.key("L")
    ui.expect("Labirinto")
    _wait_for_text(ui, "portal")
    ui.key("L")
    ui.expect(None)

    # Re-open directly on Progresso with U, then unwind with Escape.
    ui.key("U")
    ui.expect("Labirinto")
    _wait_for_text(ui, "Nível")
    ui.key("Escape")
    ui.expect(None)
