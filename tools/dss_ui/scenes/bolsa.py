# SPDX-License-Identifier: AGPL-3.0-or-later
"""The bag page: nested bags, search, sort order, weight, tips, splitting a pile and drag & drop."""

import re

SHARD = "tester_box = true\n"


def _setup_bags(ui):
    """Puts the healing bag, tool bag and 200 gold from the tester box into the backpack."""
    out = ui.command("items 4")
    box = None
    for line in out.splitlines():
        if "wooden box" in line.lower() or "0x0e7d" in line.lower():
            m = re.search(r"0x[0-9a-fA-F]+", line)
            if m:
                box = m.group(0)
                break
    if not box:
        return
    ui.command(f"use {box}")
    ui.wait(20)
    contents = ui.command(f"container {box}")
    healing, tools, gold = None, None, None
    for line in contents.splitlines():
        low = line.lower()
        m = re.search(r"0x[0-9a-fA-F]+", line)
        if not m:
            continue
        serial = m.group(0)
        if "0x0044" in low:
            healing = serial
        elif "0x0058" in low:
            tools = serial
        elif "gold coin" in low:
            gold = serial
    if healing:
        ui.command(f"get {healing}")
        ui.wait(15)
    if tools:
        ui.command(f"get {tools}")
        ui.wait(15)
    if gold:
        ui.command(f"get {gold} 200")
        ui.wait(15)
    # Close the classic tester box gump before opening the panel.
    ui.key("Escape")
    ui.wait(10)


def _bag_cells(ui):
    """All visible ItemCell buttons named 'bag' (excluding the detail panel preview or headings)."""
    return [t for t in ui.all("bag") if t.kind == "Button" and t.text == "bag"]


def play(ui):
    # Classic mode (--no-panel): verify the classic backpack gump opens and our panel stays off.
    if ui.page() != "Bolsa":
        ui.key("I")
        ui.wait(30)
        if ui.page() is not None:
            raise AssertionError(f"panel opened in --classic mode: {ui.page()!r}")
        ui.shot("classico")
        return

    ui.key("Escape")
    ui.wait(10)
    _setup_bags(ui)

    # Open by key so keyboard navigation is active and the gold ring lands on the first item.
    ui.key("I")
    ui.expect("Bolsa")
    ui.wait(30)
    ui.shot("cheia")

    # Keyboard ring on a grid cell.
    ui.key("Right")
    ui.wait(15)
    ui.shot("anel")

    # Sort order button cycles through Padrão -> Nome -> Tipo (puts bags first, hue 0x0044 healing bag before 0x0058 tool bag).
    ui.click("Ordem: Padrão")
    ui.find("Ordem: Nome")
    ui.shot("ordem")
    ui.click("Ordem: Nome")
    ui.find("Ordem: Tipo")

    # Hover the healing bag cell long enough for TipView to appear.
    bags = _bag_cells(ui)
    if len(bags) < 2:
        raise AssertionError(f"expected 2 nested bags, found {len(bags)}")
    healing_cell = bags[0]
    ui.point(healing_cell, wait=25)
    ui.shot("dica")

    # Open the nested healing bag by clicking it and pressing Abrir.
    ui.click(healing_cell)
    ui.click("Abrir")
    ui.wait(30)
    ui.find("bandage")
    ui.shot("subbolsa")

    # Split the bandage stack using AmountPane, then drop the split pile onto the Mochila breadcrumb.
    bandages = ui.find("bandage")
    ui.click(bandages)
    ui.click("Dividir")
    ui.wait(15)
    ui.find("Pegar")
    ui.shot("dividir")
    ui.click("Pegar")
    ui.wait(15)
    ui.find("Segurando:")
    ui.click("Mochila")
    ui.wait(25)

    # Go back to Mochila via the breadcrumb and verify the split stack arrived there.
    ui.click("Mochila")
    ui.wait(20)
    ui.find("bandage")

    # Drag the split bandage stack from the backpack into the second nested bag (tool bag).
    bags = _bag_cells(ui)
    tool_bag = bags[1]
    moved = ui.find("bandage")
    ui.drag(moved, tool_bag)
    ui.wait(25)

    # Search with Ctrl+F across the backpack and opened nested bags, then clear with Escape.
    ui.key("F", ctrl=True)
    ui.type("bandage")
    ui.key("Enter")
    ui.wait(15)
    ui.find("encontrado")
    ui.shot("busca")
    ui.key("Escape")
    ui.wait(15)
    ui.gone("encontrado")
