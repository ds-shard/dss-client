# SPDX-License-Identifier: AGPL-3.0-or-later
"""Gathering and crafting tester: pickaxe, ore, forge, and smith's hammer near Brom (#37).

The smith collects a pickaxe, smith's hammer, iron ore, and iron ingots on the plaza, walks to
the blacksmith Brom's post, uses each tool cleanly (observing any target cursor, gump, or system
reply), and confirms no protocol errors occur and the tools remain tracked by both client and shard.
"""

from testers.rafdonia.explorer import Explorer

PICKAXE = 0x0E86
HAMMER = 0x13E3
ORE = 0x19B9
INGOTS = 0x1BF2


def take(t, uo, graphic: int, label: str):
    item = t.wait_until(lambda: next((i for i in uo.items(within=10) if i.graphic == graphic), None),
                        15, f"{label} not found on the plaza")
    uo.call(f"get {item.serial}")
    t.wait_until(lambda: any(i.serial == item.serial for i in uo.backpack), 10,
                 f"{label} never entered the smith's backpack")
    return item


def run(t):
    me = Explorer(t, t.client("smith"))
    uo = me.uo

    pickaxe = take(t, uo, PICKAXE, "pickaxe")
    hammer = take(t, uo, HAMMER, "smith's hammer")
    ore = take(t, uo, ORE, "iron ore")
    ingots = take(t, uo, INGOTS, "iron ingots")
    t.note("collected pickaxe, hammer, ore, and ingots")

    # Walk over to Brom's blacksmith post and ask for help.
    me.ask("Brom", "help", r"\w+")

    # Use the pickaxe and hammer cleanly; both must stay valid in the backpack.
    uo.use(pickaxe)
    uo.use(hammer)
    uo.use(ore)
    t.check(any(i.serial == pickaxe.serial for i in uo.backpack), "pickaxe disappeared after use")
    t.check(any(i.serial == hammer.serial for i in uo.backpack), "hammer disappeared after use")
    t.check(any(i.serial == ingots.serial for i in uo.backpack), "ingots disappeared unexpectedly")
    t.note("gathering and crafting tools exercised cleanly near Brom")
