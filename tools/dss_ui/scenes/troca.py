# SPDX-License-Identifier: AGPL-3.0-or-later
"""The trade: a second player offers, the offer changes, both say ready, and the ways in which a trade ends."""

import re

PAGE = False
PARTNER = "Pedro"
SHARD = "tester_box = true\n"

_SERIAL = re.compile(r"0x[0-9a-fA-F]+")


def _box(says):
    """The tester's box, open, through a function that runs an agent's command and gives back its words."""
    line = next(line for line in says("items 6").splitlines() if "wooden box" in line.lower() or "0x0e7d" in line.lower())
    box = _SERIAL.search(line)[0]
    says(f"use {box}")
    return box


def _things(says, box):
    """What is in a container: (serial, the line that tells it)."""
    return [(_SERIAL.search(line)[0], line.lower()) for line in says(f"container {box}").splitlines() if _SERIAL.search(line) and ("[item]" in line or "[container]" in line)]


def _until(ui, what, holds, tries=60):
    for _ in range(tries):
        if holds():
            return
        ui.wait(6)
    raise AssertionError(f"it did not happen: {what}")


def _button(ui, word):
    return next(t for t in ui.all(word) if t.kind == "Button" and t.text == word)


def _cells(ui, name):
    """The cells of a thing's name, from the top of the screen down: what is offered is above the backpack."""
    return sorted((t for t in ui.all(name) if t.kind == "Button"), key=lambda t: t.middle[1])


def play(ui):
    def theirs(line):
        return "\n".join(ui.partner.call(line))

    for says in (ui.command, theirs):
        box = _box(says)
        ui.wait(40)
        gold = next(serial for serial, line in _things(says, box) if "gold coin" in line)
        says(f"get {gold} 300")
        ui.wait(40)
    ui.key("Escape")
    ui.wait(10)
    _until(ui, "both carry gold", lambda: ui.partner.gold == 300)

    ui.partner.open_backpack()
    _until(ui, "Pedro sees the gold", lambda: ui.partner.find("gold"))
    me = next(m for m in ui.partner.mobiles() if m.name and m.name.strip() in ("Joana", "Marta")).serial

    def offer(amount):
        """The other one begins a trade."""
        theirs(f"drop {ui.partner.find('gold').serial} {me} {amount}")

    offer(50)
    if ui.out.name == "play-classico":
        _until(ui, "the client's own trade", lambda: "[TRADE]" in ui.command("trades"))
        if ui.sees("Você oferece"):
            raise AssertionError("our trade opened with --no-panel")
        ui.shot("classico")
        return

    # It opens by itself, over nothing of the panel's, and the agent's commands still find it.
    ui.find("Pedro oferece")
    ui.find("com Pedro")
    _until(ui, "their offer is seen", lambda: ui.sees("1 item"))
    if ui.page() is not None:
        raise AssertionError("the panel opened over the trade")
    if "[TRADE]" not in ui.command("trades"):
        raise AssertionError("the agent's command does not see the trade")
    ui.wait(20)
    ui.shot("aberta")
    if ui.sees("Platina"):
        raise AssertionError("the bank's gold is shown, and this shard has sent none")

    # By mouse: a click offers the whole pile.
    ui.click(_cells(ui, "gold")[-1])
    _until(ui, "the whole pile is offered", lambda: not ui.sees("Nada ainda."))
    ui.shot("ofereci")

    # The other one is ready; what I offer changes, and the shard takes it back.
    theirs("accepttrade")
    ui.find("Pedro já marcou pronto. Falta você.")
    ui.shot("pedro-pronto")
    ui.click(_cells(ui, "gold")[0])  # mine: the left one of the two above
    ui.find("Sua oferta mudou")
    _until(ui, "Pedro is no longer ready", lambda: not any(t.text == "Pronto" for t in ui.all("Pronto")))
    ui.shot("mudei")

    # And I offer it again, by dragging it to my side.
    ui.wait(40)
    ui.drag(_cells(ui, "gold")[-1], "Clique num item da mochila")
    _until(ui, "offered again", lambda: not ui.sees("Nada ainda."))

    # I am ready first; they change the offer, and that is told.
    ui.click(_button(ui, "Marcar pronto"))
    ui.find("Você marcou pronto. Falta Pedro.")
    ui.find("Tirar o pronto")
    ui.shot("eu-pronto")
    other = next((i for i in ui.partner.backpack if "gold" not in i.name.lower()), None)
    if other is None:
        raise AssertionError(f"Pedro has nothing else to offer: {ui.partner.backpack}")
    their_box = re.search(r"my box (0x[0-9A-Fa-f]+)", theirs("trades"))[1]
    theirs(f"drop {other.serial} {their_box} 1")
    ui.find("A oferta de Pedro mudou")
    ui.find("Marcar pronto")
    ui.shot("pedro-mudou")

    # Both ready: the shard does it and closes the window.
    ui.wait(100)
    ui.click(_button(ui, "Marcar pronto"))
    ui.find("Tirar o pronto")
    theirs("accepttrade")
    ui.gone("Pedro oferece", within=6)
    ui.shot("feita")
    _until(ui, "the gold changed hands", lambda: ui.partner.gold == 550)
    bag = ui.command("inv").lower()
    if "gold coin x50" not in bag:
        raise AssertionError(f"I should carry Pedro's 50 and no more: {bag!r}")

    # The other one calls it off.
    offer(10)
    ui.find("Pedro oferece")
    theirs("canceltrade")
    ui.gone("Pedro oferece", within=6)

    # By keyboard alone: Space goes to the window, the arrows to the gold and to what can be done with it.
    offer(10)
    ui.find("Pedro oferece")
    ui.wait(30)
    ui.key("Space")
    ui.shot("anel")
    for _ in range(4):
        if ui.sees("Na mochila: gold coin"):
            break
        ui.key("Right")
    ui.find("Na mochila: gold coin (50)")
    ui.key("Down")
    ui.key("Left")
    ui.shot("anel-dividir")
    ui.key("Enter")
    ui.find("Oferecer gold coin")
    ui.shot("quantos")
    ui.key("Enter")
    _until(ui, "a part is offered", lambda: not ui.sees("Nada ainda."))
    ui.wait(20)
    ui.shot("teclado")

    # Escape calls it off for both, and everybody has their own again.
    ui.key("Escape")
    ui.gone("Pedro oferece")
    _until(ui, "the other's window closed too", lambda: "[TRADE]" not in theirs("trades"))
    _until(ui, "Pedro has the gold back", lambda: ui.partner.gold == 550)

    # And one who walks off ends it.
    offer(10)
    ui.find("Pedro oferece")
    for _ in range(6):
        theirs("walk s")
    ui.gone("Pedro oferece", within=10)
    ui.shot("longe")
