# SPDX-License-Identifier: AGPL-3.0-or-later
"""The journal and talking page: filters, search, copying a line, replying, and classic fallback."""

from ui import Failure


def play(ui):
    # With --no-panel (--classic), the panel is absent and J opens the classic journal gump.
    if ui.page() is None:
        ui.key("J")
        ui.wait(20)
        ui.shot("classico")
        gumps = {thing.raw.get("gump") for thing in ui.things() if not thing.ours}
        if not (gumps & {"JournalGump", "ResizableJournal"}):
            raise Failure(f"classic journal did not open; saw gumps {sorted(g for g in gumps if g)}")
        ui.key("Escape")
        return

    # Send a message from the talking bar using keyboard shortcut Y.
    ui.key("Y")
    ui.type("Olá do diário em Rafdônia!")
    ui.key("Enter")
    ui.wait(30)
    ui.find("Olá do diário em Rafdônia!")
    ui.shot("fala")

    # Cycle the talk channel button and verify it updates.
    ui.click("Canal: Falar")
    ui.find("Canal: Grupo")

    # Filter by kind: Sistema hides our spoken line, Fala shows it again.
    ui.click("Sistema")
    ui.gone("Olá do diário em Rafdônia!")
    ui.shot("sistema")
    ui.click("Fala")
    ui.find("Olá do diário em Rafdônia!")

    # Select the spoken line and copy it.
    ui.click("Olá do diário em Rafdônia!")
    ui.click("Copiar")
    ui.find("Copiado!")
    ui.shot("copiado")

    # Search without accents using Ctrl+F.
    ui.click("Tudo")
    ui.key("F", ctrl=True)
    ui.type("rafdonia")
    ui.key("Enter")
    ui.find("Olá do diário em Rafdônia!")
    ui.shot("busca")

    # Escape clears the search, staying on the page; keyboard navigation shows the focus ring.
    ui.key("Escape")
    ui.key("Up")
    ui.shot("anel")
