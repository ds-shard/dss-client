# SPDX-License-Identifier: AGPL-3.0-or-later
"""The options and keys page: curated toggles/sliders, live search across options and keys, rebinding, Esc cancel, restore, and classic fallback."""


def play(ui):
    # Classic mode (--no-panel): verify the classic OptionsGump opens and our panel stays off.
    if ui.page() != "Opções":
        ui.key("O")
        ui.wait(30)
        if ui.page() is not None:
            raise AssertionError(f"panel opened in --classic mode: {ui.page()!r}")
        ui.shot("classico")
        return

    # Capture the General tab as opened.
    ui.find("Tela e fonte")
    ui.find("Áudio")
    ui.find("Jogo")
    ui.shot("geral")

    # Toggle an option visible above the fold at both scale 1 and scale 2.
    ui.click("Reduzir FPS em segundo plano")
    ui.wait(10)

    # Search for a music option via Ctrl+F.
    ui.key("F", ctrl=True)
    ui.type("musica")
    ui.key("Enter")
    ui.wait(15)
    ui.find("Volume da música")
    ui.find("opções")
    ui.shot("busca-opcao")

    # Search across keybindings from the same search box.
    ui.key("F", ctrl=True)
    ui.type("atacar")
    ui.key("Enter")
    ui.wait(15)
    ui.find("Atacar")
    ui.find("1 tecla")
    ui.shot("busca-tecla")

    # Clear the search with Escape (first step of Back()).
    ui.key("Escape")
    ui.wait(15)
    ui.gone("1 tecla")

    # Switch to the Teclas sub-tab.
    ui.click("Teclas")
    ui.wait(15)
    ui.find("Andar")
    ui.find("Abrir e fechar")
    ui.find("Voltar ao começo")
    ui.shot("teclas")

    # Mouse-click rebind: click Q (Attack), confirm prompt appears, press Esc to cancel.
    # Note: ui.page() cannot distinguish Opções while the Teclas tab lists "Personagem" as a key row.
    ui.click("Q")
    ui.wait(10)
    ui.find("aperte a tecla nova")
    ui.shot("trocar-tecla")
    ui.key("Escape")
    ui.wait(10)
    ui.find("Nada mudou.")
    ui.find("Voltar ao começo")

    # Mouse-click rebind: bind Q (Attack) to H (leaving Help with only F1), then try stealing F1 (refused).
    ui.click("Q")
    ui.wait(10)
    ui.find("aperte a tecla nova")
    ui.key("H")
    ui.wait(10)
    ui.find("Atacar: H.")

    ui.click("H")
    ui.wait(10)
    ui.find("aperte a tecla nova")
    ui.key("F1")
    ui.wait(10)
    ui.find("única tecla de outra ação")
    ui.shot("recusado")

    # Restore keys back to defaults via button.
    ui.click("Voltar ao começo")
    ui.wait(10)
    ui.find("As teclas voltaram a ser as do começo.")
    ui.find("Q")

    # Return to Geral, close with Esc, reopen by key, and move the gold focus ring with Down arrow.
    ui.click("Geral")
    ui.wait(10)
    ui.key("Escape")
    ui.expect(None)
    ui.key("O")
    ui.expect("Opções")
    ui.key("Down")
    ui.wait(12)
    ui.shot("anel")

    # Final Escape closes the panel cleanly.
    ui.key("Escape")
    ui.expect(None)
