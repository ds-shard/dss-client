# SPDX-License-Identifier: AGPL-3.0-or-later
"""Poison and its cure (#37).

The explorer picks up a cure potion on the plaza, steps through the Blue portal, lets a goblin's
poison land until `uo.poisoned` flips true, drinks the potion, and checks that poison clears while
the explorer stays alive.
"""

from testers.rafdonia.explorer import FLOOR1, Explorer

CURE_POTION = 0x0F07
GOBLIN = (148, 140)


def run(t):
    me = Explorer(t, t.client())
    uo = me.uo

    potion = t.wait_until(lambda: next((i for i in uo.items(within=12) if i.graphic == CURE_POTION), None),
                          15, "no cure potion on the plaza")
    me.run_to((potion.x, potion.y), within=1)
    uo.call(f"get {potion.serial}")
    t.wait_until(lambda: any(i.serial == potion.serial for i in uo.backpack), 10,
                 "cure potion never entered the explorer's backpack")

    x, y = me.middle
    me.go_down([(x - 3, y), (x + 3, y)])
    t.check(uo.map == FLOOR1, f"the Blue portal led to map {uo.map}")

    me.run_to(GOBLIN, within=3, until=lambda: uo.nearest(within=6, named="goblin"))
    t.wait_until(lambda: uo.nearest(within=8, named="goblin") is not None, 10, "goblin not found near landing")
    t.wait_until(lambda: uo.poisoned, 30, "the goblin never poisoned the explorer")
    t.note("explorer poisoned by goblin")

    held = next(i for i in uo.backpack if i.graphic == CURE_POTION)
    uo.use(held)
    t.wait_until(lambda: not uo.poisoned, 10, "drinking the cure potion did not clear poison")
    t.check(not uo.ghost and uo.hp > 0, "the explorer did not survive poison and cure")
    t.note("poison cleared with cure potion")
