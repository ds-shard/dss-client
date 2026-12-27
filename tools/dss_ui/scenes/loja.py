# SPDX-License-Identifier: AGPL-3.0-or-later
"""The shop: buying from a merchant of the shard with search, amounts and a total, being refused, and selling back."""

import re

PAGE = False

# A merchant beside the place where a character comes into the world, with enough to scroll.
_WARES = [
    ("Torch", "torch", 0x0F6B, 8, 20), ("Lantern", "lanterna de latão", 0x0A25, 35, 5), ("GreenApple", "maçã verde", 0x09D0, 3, 40),
    ("Belt", "cinto de couro trabalhado à mão", 0x153B, 60, 10), ("Dagger2", "adaga", 0x0F52, 21, 10), ("Rope2", "corda", 0x14F8, 12, 10),
    ("Jug", "jarro de sidra", 0x09C8, 13, 20), ("Cheese", "queijo", 0x097E, 9, 20), ("Crown", "coroa de ouro maciço", 0x2B6E, 48_500, 1),
    ("Scissors2", "tesoura", 0x0F9F, 11, 10), ("Kettle", "chaleira", 0x09ED, 25, 4), ("Book2", "livro em branco", 0x0FF1, 15, 10),
]
SHARD = "tester_box = true\n" + "".join(
    f'\n[[item_types]]\ntype = "{kind}"\nname = "{name}"\ngraphic = {graphic}\nweight = 1\n' for kind, name, graphic, _, _ in _WARES
) + """
[[npcs]]
key = "provisioner"
name = "Bram"
role = "vendor"
title = "the provisioner"
x = 3577
y = 2060
z = 0
range = 0
""" + "".join(f'\n[[npcs.sells]]\nitem_type = "{kind}"\nprice = {price}\nstock = {stock}\n' for kind, _, _, price, stock in _WARES) + """
[[npcs.buys]]
item_type = "Torch"
price = 4

[[npcs.buys]]
item_type = "GreenApple"
price = 1
"""


def _gold(ui):
    """Takes 500 gold of the tester's box."""
    out = ui.command("items 4")
    box = next(re.search(r"0x[0-9a-fA-F]+", line)[0] for line in out.splitlines() if "wooden box" in line.lower() or "0x0e7d" in line.lower())
    ui.command(f"use {box}")
    ui.wait(40)
    pile = next(re.search(r"0x[0-9a-fA-F]+", line)[0] for line in ui.command(f"container {box}").splitlines() if "gold coin" in line.lower())
    ui.command(f"get {pile} 500")
    ui.wait(30)
    ui.key("Escape")
    ui.wait(10)


def _button(ui, ware, sign):
    """The + or the - in the line of a ware."""
    row = ui.find(ware)
    beside = [t for t in ui.all(sign) if t.text == sign and abs(t.middle[1] - row.middle[1]) < 6 * ui.scale]
    if not beside:
        raise AssertionError(f"no {sign!r} beside {ware!r}")
    return beside[0]


def _shift(ui, down):
    """The key itself goes down before the other, as under a hand: the client keeps in mind that it is held."""
    ui.mcp.call("guo_input", kind="key", key="Shift", pressed=down, shift=down)
    ui.wait(4)


def _send(ui, word):
    """The button that sends the order: the window's name says the same word."""
    return next(t for t in ui.all(word) if t.kind == "Button")


def _carried(ui):
    return int(re.search(r"[\d.]+", ui.find("Você carrega:").text.split(":")[1])[0].replace(".", ""))


def play(ui):
    _gold(ui)
    ui.command("say Bram buy")
    ui.wait(40)
    if ui.out.name == "play-classico":
        if ui.sees("Você carrega:"):
            raise AssertionError("our shop opened with --no-panel")
        ui.shot("classico")
        return

    ui.find("12 mercadorias")
    ui.shot("aberta")
    if ui.page() is not None:
        raise AssertionError("the panel opened over the shop")
    if _carried(ui) != 500:
        raise AssertionError(f"{_carried(ui)} gold carried, not 500")

    # By mouse: three torches, a search without accents, all the apples at once.
    for _ in range(3):
        ui.click(_button(ui, "Torch", "+"))
    ui.click(_button(ui, "Torch", "-"))
    ui.find("Total: 16 de ouro")
    ui.click(next(t for t in ui.things() if t.ours and t.kind == "LineEdit"))
    ui.type("maca")
    ui.find("1 encontrado de 12")
    ui.shot("busca")
    ui.key("Enter")
    ui.wait(10)
    # The keyboard is on the apples now: Enter asks how many, and Enter again says so.
    ui.key("Enter")
    ui.find("Escolher")
    ui.shot("quantos")
    ui.click("Tudo")
    ui.click("Escolher")
    ui.find("40 à venda · leva 40")
    ui.find("Total: 136 de ouro")
    ui.key("Escape")
    ui.find("12 mercadorias")
    ui.shot("pedido")

    # More than there is gold for: it is told, and so is what the merchant says to it.
    for _ in range(8):
        ui.click(_button(ui, "Cinto", "+"))
    ui.find("Total: 616 de ouro")
    ui.find("Ouro insuficiente: faltam 116")
    ui.shot("falta-ouro")
    ui.click(_send(ui, "Comprar"))
    ui.find("O comerciante disse:")
    ui.shot("recusado")
    if _carried(ui) != 500:
        raise AssertionError("gold went without a purchase")

    # Without the belts it is a purchase, and the shard closes the shop.
    for _ in range(8):
        ui.click(_button(ui, "Cinto", "-"))
    ui.find("Total: 136 de ouro")
    ui.click(_send(ui, "Comprar"))
    ui.gone("Você carrega:")
    ui.shot("comprado")
    bag = ui.command("inv")
    if "torch" not in bag.lower():
        raise AssertionError(f"no torches in the backpack: {bag!r}")

    # Selling them back, by keyboard alone.
    ui.command("say Bram sell")
    ui.find("Você vende")
    if _carried(ui) != 364:
        raise AssertionError(f"{_carried(ui)} gold after paying 136 of 500")
    ui.find("verde | 1 de ouro")  # the shard writes "Ma?? verde" here: its sell list (0x9E) has no accents
    ui.shot("vender")
    for name in ("Right", "Right", "Enter"):  # past the minus, which is off: the number, the plus
        ui.key(name)
    ui.shot("vender-anel")
    if not ui.sees("vende 1"):
        raise AssertionError("the plus was not reached with two arrows")
    for name in ("Right", "Right", "Down"):
        ui.key(name)
    for _ in range(4):
        ui.key("Down")
    ui.shot("vender-botao")
    ui.key("Enter")
    ui.gone("Você vende", within=6)
    ui.shot("vendido")

    # The apples were bought, all of them, so there is one ware less.
    # Escape puts a shop away, and so does walking off.
    ui.command("say Bram buy")
    ui.find("11 mercadorias")
    gold = _carried(ui)
    if gold not in (365, 368):
        raise AssertionError(f"{gold} gold after selling one thing")
    # Shift with the plus takes all there are, and with the minus none: one by keyboard, one by mouse.
    for name in ("Right", "Right"):
        ui.key(name)
    _shift(ui, True)
    ui.key("Enter", shift=True)
    _shift(ui, False)
    ui.find("18 à venda · leva 18")
    ui.shot("tudo")
    _shift(ui, True)
    ui.click(_button(ui, "Torch", "-"))
    _shift(ui, False)
    ui.gone("leva 18")
    ui.key("Escape")
    ui.gone("11 mercadorias")

    ui.command("say Bram buy")
    ui.find("11 mercadorias")
    if "torch" not in ui.command("shop").lower():
        raise AssertionError("the agent's command does not see the shop")
    ui.command("goto 3579 2070")  # around the box, and farther than the client leaves a shop open
    ui.gone("11 mercadorias", within=20)
    ui.shot("longe")
