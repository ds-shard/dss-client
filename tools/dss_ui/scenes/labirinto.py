# SPDX-License-Identifier: AGPL-3.0-or-later
"""The page of the Labyrinth: a window of the shard's from it by the pointer, and one by the keyboard."""


def play(ui):
    ui.click("A hora do Labirinto")
    ui.wait(30)
    ui.shot("hora")
    ui.key("Escape")
    # The keyboard: down to the second line, and Enter.
    ui.open("labirinto")
    ui.key("Escape")
    ui.key("V")
    ui.key("Down")
    ui.shot("anel")
    ui.key("Enter")
    ui.wait(30)
    ui.shot("progresso")
