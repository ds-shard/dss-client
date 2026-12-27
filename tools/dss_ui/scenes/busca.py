# SPDX-License-Identifier: AGPL-3.0-or-later
"""The quick search (Ctrl+K): pages, actions, items and skills by name, by key and by mouse, and where the keyboard goes after it."""

import re

from ui import Failure

PAGE = False
SHARD = "tester_box = true\n"


def _open(ui, text=""):
    ui.key("K", ctrl=True)
    ui.find("Busca")
    if text:
        ui.type(text)
        ui.wait(12)


def _is_open(ui):
    return any(thing.text == "Busca" for thing in ui.things() if thing.ours)


def _shut(ui):
    for _ in range(30):
        if not _is_open(ui):
            return
        ui.wait(6)
    raise Failure("the quick search is still on the screen")


def _picked(ui):
    """The line that Enter would do."""
    return next(ui.all("escolhido"), None)


def _expect_pick(ui, *words):
    line = _picked(ui)
    if line is None or any(word not in line.text for word in words):
        raise Failure(f"picked is {line and line.text!r} and not {words}")
    return line


def _serials(text):
    return [(m.group(0), line.lower()) for line in text.splitlines() if (m := re.search(r"0x[0-9a-fA-F]{6,}", line))]


def _fill_the_pack(ui):
    """Two bags of the tester's box go into the backpack, both still shut."""
    box = next(serial for serial, line in _serials(ui.command("items 4")) if "wooden box" in line or "0x0e7d" in line)
    ui.command(f"use {box}")
    ui.wait(25)
    for hue in ("0x0044", "0x0058"):
        bag = next(serial for serial, line in _serials(ui.command(f"container {box}")) if hue in line)
        ui.command(f"get {bag}")
        ui.wait(20)
    while ui.page() is not None or ui.sees("Fechar"):
        ui.key("Escape")
        ui.wait(10)
    return box


def _where(ui):
    player = ui.state()["player"]
    return player["x"], player["y"]


def play(ui):
    if ui.out.name == "play-classico":
        ui.key("K", ctrl=True)
        ui.wait(20)
        if _is_open(ui):
            raise Failure("the quick search opened with --no-panel")
        ui.shot("classico")
        return

    # Before the backpack was ever opened, the search does not open it, and says what may be missing.
    _open(ui)
    ui.find("Personagem | Página")
    ui.shot("vazia")
    ui.type("zzz")
    ui.find("Nada com esse nome.")
    ui.shot("nada")
    ui.key("Enter")
    ui.find("Busca")
    ui.key("Escape")
    _shut(ui)

    box = _fill_the_pack(ui)
    ui.key("I")
    ui.expect("Bolsa")
    ui.wait(20)
    ui.key("Escape")
    ui.expect(None)

    # From the world: a page by a part of its name, with the arrows.
    _open(ui, "op")
    _expect_pick(ui, "Opções")
    ui.key("Escape")
    _shut(ui)
    _open(ui, "MAP")
    _expect_pick(ui, "Mapa", "Página", "M")
    ui.key("Enter")
    ui.expect("Mapa")
    _shut(ui)
    ui.shot("pagina")

    # Over the panel, and two things of one name.
    _open(ui, "bag")
    ui.find("1 de 2 com este nome")
    ui.find("bolsas ainda fechadas")
    ui.shot("iguais")
    ui.key("Down")
    _expect_pick(ui, "2 de 2 com este nome")
    ui.key("Up")
    _expect_pick(ui, "1 de 2 com este nome")
    ui.key("Enter")
    ui.expect("Bolsa")
    ui.wait(30)
    _shut(ui)
    ui.shot("bolsa-aberta")
    _open(ui, "bag")
    ui.key("Down")
    ui.key("Enter")
    _shut(ui)
    ui.wait(40)

    # An item is used while the panel stays on the page it was, and the ring goes back to where it stood.
    ui.key("Escape")
    ui.key("Escape")
    while ui.page() is not None:
        ui.key("Escape")
    ui.key("J")
    ui.expect("Diário")
    _open(ui, "apple")
    _expect_pick(ui, "apple", "Item", "Em: ")
    ui.shot("item")
    ui.key("Enter")
    _shut(ui)
    ui.wait(40)
    ui.expect("Diário")
    # The shard's own answer: a new character is not hungry.
    if not any("too full to eat" in line for line in ui.state()["journal"]):
        raise Failure("the shard did not hear that the apple was used")
    ui.shot("item-usado")

    # It goes away while the search is open: the line stays and says so, and Enter does nothing.
    _open(ui, "pickaxe")
    _expect_pick(ui, "Item")
    pickaxe = next(serial for serial, line in _serials(ui.command("allitems")) if "pickaxe" in line)
    ui.command(f"drop {pickaxe} {box}")
    ui.find("Não está mais na mochila", within=8)
    ui.key("Enter")
    ui.find("não está mais na sua mochila")
    ui.shot("sumiu")
    ui.key("Escape")
    _shut(ui)
    ui.expect("Diário")

    # What was written in a search of the panel is still there, and the keyboard with it.
    ui.open("bolsa")
    ui.key("F", ctrl=True)
    ui.type("ba")
    _open(ui, "mapa")
    ui.key("Escape")
    _shut(ui)
    ui.type("gzz")
    ui.find("Nenhum item encontrado.")
    ui.shot("volta-ao-campo")
    ui.key("Escape")
    ui.key("Escape")
    ui.gone("Nenhum item encontrado.")

    # The same on the chat line, and nothing of it is said.
    while ui.page() is not None:
        ui.key("Escape")
    ui.key("Y")
    ui.type("oi gen")
    _open(ui, "conversar")
    ui.key("Enter")
    _shut(ui)
    ui.type("te")
    ui.wait(10)
    ui.shot("volta-a-conversa")
    # A line shut with words in it keeps them, unseen, and nobody walks until it is opened again and shut empty.
    for key in ("Escape", "Y", "Escape"):
        ui.key(key)
    ui.wait(30)
    if any("oi gen" in line for line in ui.state()["journal"]):
        raise Failure("the search made the character speak")

    # By mouse only: a press beside the lines keeps the keyboard in the field, one on a line does it, one outside closes.
    _open(ui)
    ui.click("Busca")
    ui.type("combate")
    ui.shot("mouse")
    war = ui.state()["player"]["warMode"]
    ui.click("Modo de combate")
    _shut(ui)
    ui.wait(30)
    if ui.state()["player"]["warMode"] == war:
        raise Failure("the action did nothing")
    _open(ui, "modo de")
    ui.key("Enter")
    ui.wait(30)
    if ui.state()["player"]["warMode"] != war:
        raise Failure("the action did nothing by key")
    _open(ui)
    ui.click((4, 300))
    _shut(ui)
    _open(ui)
    ui.click("Fechar")
    _shut(ui)
    _open(ui)
    ui.click("Personagem | Página", button="Right")
    _shut(ui)
    _open(ui, "todas as teclas")
    ui.key("Enter")
    ui.find("Teclas")
    _shut(ui)
    ui.key("Escape")
    ui.gone("Teclas")

    # A skill that is used, and one that is only read about.
    _open(ui, "a")
    ui.key("Pagedown")
    ui.key("Pagedown")
    ui.shot("lista-longa")
    ui.key("Escape")
    _open(ui, "forja")
    line = _picked(ui)
    if line is None or "Habilidade" not in line.text:
        raise Failure(f"no skill was found: {line and line.text!r}")
    ui.shot("skill")
    ui.key("Enter")
    _shut(ui)
    ui.wait(20)
    ui.expect("Skills")
    ui.shot("skill-na-pagina")
    _open(ui, "sobreviv")
    ui.click(_picked(ui))
    _shut(ui)
    ui.wait(20)
    ui.shot("skill-por-clique")
    # The shard asks which animal to tame: that is how the use is seen.
    _open(ui, "doma de mont")
    ui.find("Usar")
    ui.shot("skill-de-usar")
    ui.key("Enter")
    _shut(ui)
    ui.wait(40)
    if not ui.state()["targeting"]:
        raise Failure("the skill was not used")
    ui.expect("Skills")

    # With a target cursor an item is what is aimed at; Escape closes the search and leaves the cursor.
    while ui.page() is not None:
        ui.key("Escape")
        ui.wait(10)
    if ui.state()["targeting"]:
        ui.key("Escape")
        ui.wait(20)
    if ui.state()["targeting"]:
        raise Failure("the target cursor of the skill did not go away")
    _open(ui, "bandage")
    ui.key("Enter")
    ui.wait(40)
    if not ui.state()["targeting"]:
        raise Failure("the bandage did not ask for a target")
    _open(ui, "apple")
    ui.find("Escolher como alvo")
    ui.shot("alvo")
    ui.key("Escape")
    _shut(ui)
    if not ui.state()["targeting"]:
        raise Failure("the target cursor went away with the search")
    _open(ui, "apple")
    ui.key("Enter")
    ui.wait(20)
    if ui.state()["targeting"]:
        raise Failure("the item was not aimed at")

    # Ctrl+K again closes it, and so does going to another page. Then the keys are the world's: W walks.
    _open(ui)
    ui.key("K", ctrl=True)
    _shut(ui)
    _open(ui)
    ui.key("Tab", ctrl=True)
    _shut(ui)
    ui.wait(10)
    while ui.page() is not None:
        ui.key("Escape")
    _open(ui)
    ui.key("Escape")
    _shut(ui)
    before = _where(ui)
    for step in ("W", "S", "A", "D"):
        ui.mcp.call("guo_input", kind="key", key=step, pressed=True)
        ui.wait(40)
        ui.mcp.call("guo_input", kind="key", key=step, pressed=False)
        ui.wait(20)
        if _where(ui) != before:
            break
    else:
        raise Failure("the character does not walk after the search")
    ui.shot("de-volta-ao-mundo")
