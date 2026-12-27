# SPDX-License-Identifier: AGPL-3.0-or-later
"""The bar of keys: filled by drag and by key, used by key and by click, moved, emptied, and kept after a relog."""

import re
import time

from ui import Failure

PAGE = False
SHARD = "tester_box = true\n"


def place(ui, number, *said):
    """The place of a key, waiting until it says all that is asked of it."""
    text = ""
    for _ in range(25):
        for thing in ui.things():
            if thing.ours and thing.text.startswith(f"{number} | "):
                text = thing.text
                if all(word in text for word in said):
                    return thing
        ui.wait(6)
    raise Failure(f"place {number} does not say {said}: {text!r}")


def amount(ui, number):
    return int(re.search(r"\| (\d+)", place(ui, number).text[3:])[1])


def journal(ui):
    return [str(line) for line in ui.state()["journal"]]


def tells(ui, words):
    for _ in range(20):
        if any(words in line for line in journal(ui)):
            return
        ui.wait(6)
    raise Failure(f"the journal does not say {words!r}: {journal(ui)[-6:]}")


def targets(ui, wanted):
    for _ in range(20):
        if ui.state()["targeting"] == wanted:
            return
        ui.wait(6)
    raise Failure(f"target cursor: {not wanted}, and it should be {wanted}")


def hold(ui, start, to):
    """Takes a thing and brings it over another, with the button still down."""
    (x, y), (tx, ty) = ui._at(start), ui._at(to)
    ui.mcp.call("guo_input", kind="motion", x=x, y=y)
    ui.mcp.call("guo_input", kind="button", x=x, y=y, button="Left", pressed=True)
    for part in (0.1, 0.5, 1.0):
        ui.mcp.call("guo_input", kind="motion", x=int(x + (tx - x) * part), y=int(y + (ty - y) * part))
        ui.wait(6)
    return tx, ty


def let_go(ui, at):
    ui.mcp.call("guo_input", kind="button", x=at[0], y=at[1], button="Left", pressed=False)
    ui.wait(14)


def healing_bag(ui):
    """Brings the bag with bandages, potions and food from the tester's box to the backpack."""
    box = next(re.search(r"0x[0-9a-fA-F]+", line)[0] for line in ui.command("items 4").splitlines() if "wooden box" in line.lower())
    ui.command(f"use {box}")
    ui.wait(20)
    bag = next(re.search(r"0x[0-9a-fA-F]+", line)[0] for line in ui.command(f"container {box}").splitlines() if "0x0044" in line.lower())
    ui.command(f"get {bag}")
    ui.wait(20)
    while ui.sees("Ordem: Padrão"):  # the window of the box
        ui.key("Escape")
    return bag


MACRO = """<macro name="{name}" key="{key}" mousebutton="0" wheelscroll="False" wheelup="False" alt="False" ctrl="False" shift="False">
<actions><action code="{code}" subcode="0" submenutype="0"{text} /></actions></macro>"""


def again(ui):
    """Out and in again. On the way the player gets two macros more: one that speaks, and one on the key 5."""
    path = next(ui.home.rglob("macros.xml"))
    before = path.stat().st_mtime_ns
    ui.command("relog")
    for _ in range(200):
        if path.stat().st_mtime_ns != before:
            break
        time.sleep(0.02)
    time.sleep(0.1)
    more = MACRO.format(name="Cumprimento", key=0, code=1, text=' text="Bom dia"') + MACRO.format(name="Guerra", key=ord("5"), code=6, text="")
    path.write_text(path.read_text(encoding="utf-8-sig").replace("</macros>", more + "</macros>"), encoding="utf-8")
    for _ in range(60):
        ui.wait(30)
        if ui.state()["player"] and any(thing.ours and thing.text.startswith("1 | ") for thing in ui.things()):
            return
    raise Failure("no bar after the relog")


def play(ui):
    if ui.out.name == "play-classico":
        if any(thing.ours and " | vazio" in thing.text for thing in ui.things()):
            raise Failure("the bar is there with --no-panel")
        ui.key("Key1")
        ui.key("I")
        ui.wait(20)
        ui.expect(None)
        ui.shot("classico")
        return

    place(ui, 1, "vazio")
    place(ui, 0, "vazio")
    ui.shot("vazia")
    bag = healing_bag(ui)

    # --- by mouse: an item from the bag, which goes back to it ----------------------------------------------
    ui.key("I")
    ui.expect("Bolsa")
    ui.wait(20)
    into_the_bag(ui)
    at = hold(ui, cell(ui, "bandage"), place(ui, 1))
    ui.shot("arrastando-item")
    let_go(ui, at)
    cell(ui, "bandage")
    place(ui, 1, "bandage", "50")
    ui.shot("item-posto")

    # --- by keyboard: the item the ring is on -----------------------------------------------------------------
    ui.key("Escape")
    ui.key("Escape")
    ui.expect(None)
    ui.key("I")
    ui.expect("Bolsa")
    ui.wait(20)
    walk_to(ui, "Bolsa — ")
    ui.key("Enter")
    ui.wait(30)
    walk_to(ui, "apple")
    ui.key("Key2", shift=True)
    place(ui, 2, "apple", "10")
    ui.shot("item-por-tecla")

    # --- skills: by mouse, by keyboard, and one that is none to be used -----------------------------------------
    ui.open("skills")
    ui.click("Catálogo")
    look_for(ui, "Furtividade nas")
    line = row(ui, "Furtividade nas")
    at = hold(ui, line, place(ui, 3))
    ui.shot("arrastando-skill")
    let_go(ui, at)
    place(ui, 3, "Furtividade nas Sombras")
    ui.click(line)
    ui.find("Pôr na barra")  # and so it does, with the pointer still on the line
    ui.key("Key4", shift=True)
    place(ui, 4, "Furtividade nas Sombras")
    ui.shot("skill-por-tecla")
    look_for(ui, "Espadas")
    ui.drag(row(ui, "Espadas"), place(ui, 5))
    place(ui, 5, "vazio")
    tells(ui, "não se usa por uma tecla")
    while ui.page() is not None:
        ui.key("Escape")

    # --- using: by key, by click, and an empty place that takes no key --------------------------------------------
    ui.wait(150)
    ui.shot("cheia")
    ui.key("Key1")
    targets(ui, True)
    ui.click(place(ui, 2))  # with a target cursor the click points at the apples, which are no patient
    targets(ui, False)
    ui.click(place(ui, 1))
    targets(ui, True)
    ui.key("Escape")
    ui.command("canceltarget")
    targets(ui, False)
    ui.key("Key3")
    ui.wait(40)
    ui.shot("skill-usada")
    ui.log("said", journal(ui)[-4:])
    ui.key("Key9")
    ui.expect(None)

    # --- the item is used up, and comes back -----------------------------------------------------------------------
    apples = serial(ui, bag, "apple")
    ui.command(f"dropground {apples} 10")
    place(ui, 2, "acabou")
    ui.key("Key2")
    tells(ui, "Acabou")
    ui.point(place(ui, 2), wait=40)
    ui.shot("acabou")
    ui.command(f"get {apples} 10")
    place(ui, 2, "10")

    # --- moving and emptying by mouse -------------------------------------------------------------------------------
    ui.drag(place(ui, 4), place(ui, 0))
    place(ui, 0, "Furtividade nas Sombras")
    place(ui, 4, "vazio")
    ui.drag(place(ui, 0), place(ui, 1))
    place(ui, 0, "bandage")
    place(ui, 1, "Furtividade nas Sombras")
    ui.drag(place(ui, 1), (int(300 * ui.scale), int(200 * ui.scale)))
    place(ui, 1, "vazio")

    # --- a macro, from the menu of a place ----------------------------------------------------------------------------
    ui.click(place(ui, 6))
    ui.find("Lugar 6: vazio")
    ui.shot("menu-vazio")
    macro = next(thing for thing in ui.things() if thing.ours and thing.kind == "Button" and thing.text in ("Mochila", "Backpack", "Bow", "Arco", "Reverência"))
    ui.log("macro", macro.text)
    ui.click(macro)
    place(ui, 6, macro.text)

    # --- by keyboard, in the bar itself -------------------------------------------------------------------------------
    ui.key("Space")
    ui.wait(10)
    ui.shot("teclado")
    ui.key("Right")
    ui.key("Key7", shift=True)
    place(ui, 7, "Furtividade nas Sombras")
    place(ui, 3, "vazio")
    ui.shot("mudado")
    for _ in range(9):
        ui.key("Right", wait=4)  # to the last place, and no further
    ui.key("Enter")
    targets(ui, True)
    ui.command("canceltarget")
    for _ in range(8):
        ui.key("Left", wait=4)
    ui.key("Delete")
    place(ui, 2, "vazio")
    ui.key("Escape")
    ui.expect(None)

    # --- out and in again -------------------------------------------------------------------------------------------------
    kept = {number: place(ui, number).text.split(" | ")[1] for number in range(10)}
    again(ui)
    ui.wait(60)
    now = {number: place(ui, number).text.split(" | ")[1] for number in range(10)}
    if now != kept:
        raise Failure(f"the bar was {kept} and is {now} after the relog")
    ui.shot("de-novo")
    place(ui, 0, "?")
    ui.key("Key0")
    targets(ui, True)
    ui.command("canceltarget")
    ui.click(place(ui, 6), button="Right")
    ui.find("Lugar 6: ")
    to_the_end(ui)
    ui.find("fala: não vai")
    ui.shot("menu-cheio")
    ui.click("Cumprimento")
    tells(ui, "Cumprimento")
    place(ui, 6, macro.text)
    war = ui.state()["player"]["warMode"]
    ui.click(place(ui, 5))
    ui.find("Lugar 5: vazio")
    to_the_end(ui)
    ui.click("Guerra")
    place(ui, 5, "Guerra")
    ui.wait(10)
    ui.click(place(ui, 5))
    ui.wait(30)
    if ui.state()["player"]["warMode"] == war:
        raise Failure("the macro did not play")
    ui.key("Key5")  # the player's own key: it plays the macro, and once
    ui.wait(30)
    if ui.state()["player"]["warMode"] != war:
        raise Failure("the key 5 did not keep its meaning")
    ui.shot("fim")
    if any("Bom dia" in line for line in journal(ui)):
        raise Failure("the character spoke")


def look_for(ui, words):
    ui.key("F", ctrl=True)
    ui.key("A", ctrl=True)
    ui.type(words)
    ui.key("Enter")
    ui.wait(20)


def to_the_end(ui):
    """Turns the list of macros to its last ones."""
    ui.point("Radar")
    x, y = ui.find("Radar").middle
    for _ in range(6):
        for pressed in (True, False):
            ui.mcp.call("guo_input", kind="button", x=x, y=y, button="WheelDown", pressed=pressed)
        ui.wait(3)


def row(ui, words):
    for _ in range(20):
        for thing in ui.things():
            if thing.ours and thing.kind == "Button" and thing.text.startswith(words):
                return thing
        ui.wait(6)
    raise Failure(f"no line {words}: {sorted({thing.text for thing in ui.things() if thing.ours})}")


def cell(ui, word):
    """An item in the bag page: not a place of the bar, whose words begin with its key."""
    for _ in range(25):
        for thing in ui.things():
            if thing.ours and thing.kind == "Button" and word in thing.text and not re.match(r"\d \| ", thing.text):
                return thing
        ui.wait(6)
    raise Failure(f"no {word} in the bag: {sorted({thing.text for thing in ui.things() if thing.ours})}")


def serial(ui, bag, word):
    """The number of an item in a bag, for the commands that set the scene."""
    return next(re.search(r"0x[0-9a-fA-F]+", line)[0] for line in ui.command(f"container {bag}").splitlines() if word in line.lower())


def into_the_bag(ui):
    ui.click(cell(ui, "bag"))
    ui.click("Abrir")
    ui.wait(30)


def walk_to(ui, *words):
    """Goes along the cells with the arrow until the page tells of one of them."""
    for _ in range(12):
        ui.wait(4)
        shown = [thing.text for thing in ui.things() if thing.ours and thing.kind == "Label"]
        if any(word in text for word in words for text in shown):
            return
        ui.key("Right")
    raise Failure(f"the ring did not come to {words}")
