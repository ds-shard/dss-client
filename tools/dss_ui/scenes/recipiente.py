# SPDX-License-Identifier: AGPL-3.0-or-later
"""The dual-pane container window: real chest, nested bag, click/key transfers, split, search and Escape."""

import re

PAGE = False
SHARD = "tester_box = true\n"


def _find_box(ui):
    out = ui.command("items 4")
    for line in out.splitlines():
        if "wooden box" in line.lower() or "0x0e7d" in line.lower():
            m = re.search(r"0x[0-9a-fA-F]+", line)
            if m:
                return m.group(0)
    raise AssertionError(f"tester's wooden box not found near spawn: {out!r}")


def _cells_named(ui, word):
    return [t for t in ui.all(word) if t.kind == "Button" and word in t.text.lower()]


def _search_box(ui):
    boxes = [t for t in ui.things() if t.ours and t.kind == "LineEdit"]
    if not boxes:
        raise AssertionError("search LineEdit not found in container window")
    return boxes[0]


def _split_x(ui):
    """Horizontal midpoint of our container window, separating left (source) and right (backpack)."""
    order = ui.find("Ordem: Padrão") if ui.sees("Ordem: Padrão") else ui.find("Ordem: Nome")
    close = ui.find("Fechar")
    search = _search_box(ui)
    left = min(t.x for t in ui.things() if t.ours)
    right = max(t.x + t.width for t in (close, order, search))
    return (left + right) / 2.0


def play(ui):
    box = _find_box(ui)
    ui.command(f"use {box}")
    ui.wait(35)

    # Classic fallback (--no-panel): confirm our container pane did not open and the box is available classically.
    if ui.out.name == "play-classico":
        if ui.sees("Pegar →", ours=True) or ui.sees("Ordem: Padrão", ours=True):
            raise AssertionError("container pane opened in --classic mode")
        contents = ui.command(f"container {box}")
        if "gold coin" not in contents.lower():
            raise AssertionError(f"expected tester box contents in classic mode, got: {contents!r}")
        ui.shot("classico")
        return

    # Panel mode: verify the dual-pane container window opened in place of the classic gump,
    # and that the backpack panel did NOT pop open over it.
    ui.find("Ordem: Padrão")
    ui.find("Mochila")
    ui.find("Pegar →")
    ui.wait(20)
    if ui.page() is not None:
        raise AssertionError(f"GamePanel ({ui.page()!r}) popped open on top of container window")
    ui.shot("aberta")

    mid_x = _split_x(ui)

    # Open the healing bag (first colored bag on the left side) to exercise nested containers & breadcrumbs.
    bags = [t for t in _cells_named(ui, "bag") if t.middle[0] < mid_x]
    if len(bags) < 4:
        raise AssertionError(f"expected 4 bags in tester box, found {len(bags)}: {[b.text for b in bags]}")
    # Tester box bags: tool (0x0058), resource (0x0030), combat (0x0021), healing (0x0044) — open any bag that holds bandages/potions.
    healing = None
    for idx in range(len(bags)):
        bags = [t for t in _cells_named(ui, "bag") if t.middle[0] < mid_x]
        ui.click(bags[idx])
        ui.wait(30)
        if ui.sees("bandage"):
            healing = True
            break
        if ui.sees("↑"):
            ui.click("↑")
            ui.wait(20)
    if not healing:
        raise AssertionError("could not find healing bag containing bandages in tester box")
    ui.shot("subbolsa")

    # Hover a stack to show TipView.
    bandages = ui.find("bandage")
    ui.point(bandages, wait=25)
    ui.shot("dica")

    # One click transfers bandages from the nested bag (left) to the backpack (right).
    if bandages.middle[0] >= mid_x:
        raise AssertionError("expected bandages on the left (source) side before transfer")
    ui.click(bandages)
    ui.wait(30)
    moved_bandages = [t for t in _cells_named(ui, "bandage") if t.middle[0] > mid_x]
    if not moved_bandages:
        raise AssertionError("bandages did not move to the backpack after one click")
    ui.shot("transferido-mouse")

    # Transfer bandages back to the source bag using the keyboard (Enter).
    # First move focus to the right side cell via Tab or clicking another item? Let's use arrows from the breadcrumb/grid:
    # Step with Right until the key ring lands on the backpack bandage, or use search to put it as the sole item on the right!
    ui.click(_search_box(ui))
    ui.type("bandage")
    ui.key("Enter")
    ui.wait(15)
    ui.shot("busca")
    # Enter from the focused bandage cell on the right transfers it back to the left.
    ui.key("Enter")
    ui.wait(30)
    back_left = [t for t in _cells_named(ui, "bandage") if t.middle[0] < mid_x]
    if not back_left:
        raise AssertionError("bandages did not move back to the source bag with Enter")
    ui.shot("transferido-teclado")

    # Escape first clears the search without closing the window.
    ui.key("Escape")
    ui.wait(15)
    ui.find("Ordem: Padrão")

    # Cycle sort order button.
    ui.click("Ordem: Padrão")
    ui.find("Ordem: Nome")

    # Escape closes the container window cleanly.
    ui.key("Escape")
    ui.wait(15)
    ui.gone("Ordem: Nome")
    ui.shot("fechada")
