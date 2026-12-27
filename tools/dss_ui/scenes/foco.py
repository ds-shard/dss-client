# SPDX-License-Identifier: AGPL-3.0-or-later
"""The thing in focus: its card, the list of its deeds and the tips of items (#80). To be played against a shard
that says in words what can be done with a thing (dss#451) and against one that does not."""

import re

from ui import Failure

PAGE = False
LONG = "Espada longa do capitão da guarda real, forjada em aço de Damasco"
SHARD = f"""tester_box = true

[[item_types]]
type = "LongSword"
name = "{LONG}"
graphic = 0x0F5E
weight = 7

[[items]]
type = "LongSword"
x = 3580
y = 2061

[[items]]
type = "LongSword"
x = 3578
y = 2061
"""


def must(is_so, otherwise):
    if not is_so:
        raise Failure(otherwise)


def card(ui):
    """The words on the card over the world, from top to bottom."""
    return [t for t in ui.things() if not t.ours and t.raw["system"] == "godot" and t.kind == "Label" and t.text and not t.text.isdigit()]


def told(ui):
    return " / ".join(t.text for t in card(ui))


def rows(ui):
    """The lines of the open list: number, name, note and key."""
    return [t for t in ui.things() if t.ours and t.kind == "Button" and re.match(r"\d \| ", t.text)]


def row(ui, name):
    ui.find(name)
    return next(t for t in rows(ui) if f"| {name}" in t.text)


def listed(ui, what):
    """The open list, which has to be whole on the screen."""
    ui.find("fechar")
    ui.wait(20)
    found = rows(ui)
    ui.log(what, [t.text for t in found])
    whole(ui, [ui.find("fechar"), *found], what)
    must(found, f"{what}: no lines")
    return found


def whole(ui, things, what):
    state = ui.state()
    for t in things:
        must(t.x >= 0 and t.y >= 0 and t.x + t.width <= state["width"] and t.y + t.height <= state["height"], f"{what}: {t.text!r} is off the screen")


def shut(ui, what):
    ui.key("Escape")
    ui.wait(10)
    must(not rows(ui) and not ui.sees("fechar"), f"Escape did not shut {what}")


def of(ui, listed, *words):
    """The serial on the line of a listing that has all the words."""
    for line in listed.splitlines():
        if all(word.lower() in line.lower() for word in words):
            return re.search(r"0x[0-9a-fA-F]{8}", line).group(0)
    raise Failure(f"no {words} in {listed!r}")


def body(ui, name):
    """The middle of somebody on the screen."""
    at = next(m for m in ui.state()["mobiles"] if name in m["name"])["screen"]
    return at["x"], at["y"] - int(30 * ui.scale)


def in_bag(ui):
    return next(t for t in ui.things() if t.ours and t.kind == "Button" and ("Espada" in t.text or "broadsword" in t.text))


def play(ui):
    ui.command("closepaperdolls")
    ui.wait(40)
    sword = of(ui, ui.command("items 3"), "d=1")

    # What one stands beside: a short card with its name and its keys.
    ui.log("card", told(ui))
    whole(ui, card(ui), "card")
    ui.shot("perto")
    words = "Pegar" in told(ui)  # the shard's own deeds; else the client's three
    must(words or "Usar" in told(ui), "the card does not say what E does")

    # By keyboard alone: F lists, the ring goes down the list, Escape shuts it and nothing else.
    ui.key("F", wait=40)
    listed(ui, "sword")
    ui.key("Down")
    ui.shot("lista-teclado")
    shut(ui, "the list")
    must("Usar" in told(ui) or "Pegar" in told(ui), "the thing went out of focus with its list")
    if not words:
        ui.key("F", wait=40)
        listed(ui, "sword, for Enter")
        ui.key("Down")
        ui.key("Enter", wait=40)
        must(not rows(ui), "Enter on a line did not do its deed")

    # The mouse on somebody: the long card. At the top of the screen it stands beside them.
    ui.point(body(ui, "Ilda"), wait=80)
    ui.log("card", told(ui))
    must("Ilda" in told(ui) and "inocente" in told(ui), "the card does not say who it is")
    whole(ui, card(ui), "card")
    ui.shot("mouse-pessoa")
    ui.click(body(ui, "Ilda"), wait=90)
    if words:
        listed(ui, "click")
        ui.shot("clique-lista")
        # Nobody but the list takes this Escape, and a press beside it shuts it too.
        shut(ui, "the list of a click")
        ui.click(body(ui, "Ilda"), wait=90)
        listed(ui, "click")
        ui.click((ui.state()["width"] // 2, int(ui.state()["height"] * 0.8)))
        must(not rows(ui), "a press elsewhere did not shut the list")
        # A click on a line does its deed: the priest answers.
        ui.click(body(ui, "Ilda"), wait=90)
        listed(ui, "click")
        ui.click(row(ui, "Perguntar quanto custa"), wait=90)
        must(not rows(ui), "the list stays open when its deed is done")
        must("soul" in " ".join(map(str, ui.state()["journal"][-5:])), "a click on a line did not do its deed")
    if ui.out.name == "play-classico":
        return

    # Somebody by the right edge: the list goes to their left.
    steps = 0
    while steps < 5 and body(ui, "Brom")[0] < ui.state()["width"] - 200 * ui.scale:
        ui.command("walk sw")
        ui.wait(40)
        steps += 1
    ui.point(body(ui, "Brom"), wait=80)
    whole(ui, card(ui), "card at the edge")
    ui.shot("borda")
    ui.key("F", wait=40)
    found = listed(ui, "at the edge")
    must(found[0].x + found[0].width < body(ui, "Brom")[0], "the list lies over who it is about")
    ui.shot("borda-lista")
    shut(ui, "the list at the edge")
    for _ in range(steps):
        ui.command("walk ne")
        ui.wait(40)

    # A thing that goes away takes its list with it. Escape first lets go of who was picked: the nearest thing is back.
    ui.key("Escape", wait=60)
    ui.key("F", wait=40)
    listed(ui, "sword again")
    ui.command(f"get {sword}")
    ui.wait(40)
    must(not rows(ui), "the list is still there when the thing is gone")
    ui.shot("sumiu")

    # In the bag: the shard's words on a tip, the list by the mouse, and Escape for the list alone.
    ui.key("I")
    ui.expect("Bolsa")
    ui.wait(30)
    ui.point(in_bag(ui), wait=60)
    ui.log("tip", told(ui))
    must(not words or "Weight: 7 stones" in told(ui), "the tip does not say what the shard says")
    ui.shot("dica")
    ui.click(in_bag(ui), button="Right", wait=60)
    listed(ui, "in the bag")
    ui.shot("lista-bolsa")
    shut(ui, "the list in the bag")
    ui.expect("Bolsa")

    # The same by keyboard: F on the item, and a number does the deed. On the way out Escape shuts one thing at a time.
    ui.key("Escape")
    ui.key("I")
    ui.expect("Bolsa")
    ui.wait(20)
    ui.key("F", wait=40)
    listed(ui, "by keyboard in the bag")
    ui.shot("lista-bolsa-teclado")
    if words:
        ui.key("Key1", wait=80)
        must(not ui.sees("fechar"), "the list stays open when its deed is done")
    ui.key("Escape")
    ui.key("Escape")
    must(ui.page() is None, "the panel is still open")
    if not words:
        return

    # With a sword in the hand the other one cannot be wielded: the list says so in words, and stays when it is asked for.
    ui.point((5, ui.state()["height"] // 2))
    ui.key("Tab", wait=60)
    ui.key("F", wait=40)
    found = listed(ui, "a second sword")
    must("agora não" in found[1].text, "a deed that cannot be done says nothing of it")
    ui.shot("agora-nao")
    ui.key("Key2", wait=20)
    must(rows(ui), "the list went away with a deed that was not done")
    # What asks for a target: the card says what the keys do meanwhile.
    ui.key("Key3", wait=60)
    must("Escolher" in told(ui), "the card does not say how to choose a target")
    ui.shot("alvo")
    ui.key("Escape", wait=40)
