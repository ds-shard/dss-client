# SPDX-License-Identifier: AGPL-3.0-or-later
"""The Map page: zoom, drag/keyboard panning, centering, markers, tabs, focus ring and --classic."""

from ui import Failure


def play(ui):
    # With --classic (--no-panel), verify M opens the classic world map without opening our panel.
    if ui.page() is None:
        ui.key("M")
        ui.wait(60)
        if ui.page() is not None:
            raise Failure("the panel opened under --no-panel")
        ui.shot("classico")
        ui.key("Escape")
        return

    # Wait briefly for the map terrain picture to finish generating on first open.
    ui.wait(70)
    ui.shot("mapa")

    # Zoom in with button and drag-pan on the map canvas with the mouse.
    ui.click("+")
    ui.find("150%")
    mapa = ui.find(" · 150%")
    cx, cy = mapa.middle
    ui.drag((cx, cy), (cx + 80, cy + 50))
    ui.shot("zoom-pan")

    # Center button snaps back to the player.
    ui.click("Centralizar")
    ui.wait(10)

    # Create a personal marker with Portuguese accents via the inline form.
    ui.click("Marcar aqui")
    ui.type("Poção do Pântano")
    ui.shot("novo-marcador")
    ui.click("Salvar")
    ui.find("Poção do Pântano")
    ui.shot("com-marcador")

    # Focus search with Ctrl+F, match without accents, then clear search with Escape.
    ui.key("F", ctrl=True)
    ui.type("pocao")
    ui.find("Poção do Pântano")
    ui.key("Escape")
    ui.key("Escape")
    ui.expect("Mapa")

    # Switch to Aliados and Camadas tabs and toggle rotation.
    ui.click("Aliados")
    ui.shot("aliados")
    ui.click("Camadas")
    ui.click("Girar mapa (45°)")
    ui.shot("camadas")
    ui.click("Girar mapa (45°)")

    # Remove the test marker and restore default zoom before exiting.
    ui.click("Marcadores")
    ui.click("Poção do Pântano")
    ui.click("Remover")
    ui.gone("Poção do Pântano")
    ui.click("-")

    # Open by key M (keyboard mode): zoom with +, pan with Shift+Arrow, center with Home, move ring.
    ui.key("Escape")
    ui.expect(None)
    ui.key("M")
    ui.expect("Mapa")
    ui.key("Equal")
    ui.find("150%")
    ui.key("Right", shift=True)
    ui.key("Down", shift=True)
    ui.key("Home")
    ui.key("Minus")
    ui.find("100%")
    ui.key("Down")
    ui.shot("anel")
