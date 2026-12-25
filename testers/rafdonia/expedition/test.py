# SPDX-License-Identifier: AGPL-3.0-or-later
"""One turn of the game's loop, played in the client, and the start of the next (RFC-0033).

The explorer goes down, slays two goblins and takes their magic stones, and stays until the floor
casts it back to the plaza. There it turns the stones into gold at the Exchange House and the gold
into a coif and a tunic, puts them on, and goes down again: with its armor on, less what it
spent, and with goblins risen anew where it slew the first.
"""

from testers.rafdonia.explorer import FLOOR1, GOLD, PLAZA_MAP, STONE, Explorer
from testers.rafdonia.land import protocol_errors

LAIR = (156, 140)
EACH, RATE = 10, 20  # stones a goblin of the tester's leaves, and gold for one
SUIT = {"chainmail coif": ((0x13BB, 0x13C0), "Helmet"), "ringmail tunic": ((0x13EC, 0x13ED), "Torso")}


def run(t):
    client = t.client()
    me = Explorer(t, client)
    uo = me.uo
    x, y = me.middle
    portals = [(x - 3, y), (x + 3, y)]
    bare = uo.state["physicalResistance"]

    me.go_down(portals)
    t.check(uo.map == FLOOR1, f"the portal led to map {uo.map}")
    slain = set()
    while len(slain) < 2:
        me.run_to(LAIR, within=3, until=lambda: uo.nearest(within=6, named="goblin"))
        goblin = t.wait_until(lambda: uo.nearest(named="goblin"), 10, "no goblin at its lair")
        corpse = me.slay(goblin)
        t.check(corpse, f"{goblin} left no corpse")
        slain.add(goblin.serial)
        t.check(me.loot(corpse) == EACH, f"no {EACH} stones in {corpse.name}")
    uo.war(False)
    t.check(me.carried(STONE) == 2 * EACH, f"{me.carried(STONE)} stones after two goblins")
    t.note(f"two goblins slain and looted, {uo.hp} hits left")

    t.wait_until(lambda: uo.map == PLAZA_MAP, 120, "the floor never cast the explorer back")
    t.check(uo.xy == portals[0], f"it came back at {uo.xy}, not on the Blue portal's tile")
    t.check(me.carried(STONE) == 2 * EACH, "the stones did not come back with it")

    gold = 2 * EACH * RATE
    me.ask("Livia", "exchange", f"for {gold} gold")
    t.wait_until(lambda: me.carried(GOLD) == gold, 5, f"no {gold} gold for the stones")
    spent = me.buy("Petra", {ware: 1 for ware in SUIT})
    for graphics, layer in SUIT.values():
        me.wear(graphics, layer)
    armor = t.wait_until(lambda: (now := uo.state["physicalResistance"]) > bare and now, 5,
                         "the armor put on does not count")

    me.go_down(portals, timeout=90)
    t.check(uo.map == FLOOR1, f"the second way down led to map {uo.map}")
    t.wait_until(lambda: uo.state["physicalResistance"] == armor, 5, "it went down without armor")
    t.check(me.carried(GOLD) == gold - spent, f"{me.carried(GOLD)} gold, not {gold - spent}")
    me.run_to(LAIR, within=6, until=lambda: uo.nearest(named="goblin"))
    risen = t.wait_until(lambda: uo.nearest(named="goblin"), 10, "no goblins the second time")
    t.check(risen.serial not in slain, "a slain goblin stands there again")
    t.note(f"{gold} gold for the stones, {spent} on armor {armor}, and down again")
    t.client_log = client.path("stdout.log")


def check_saved(t, world):
    errors = protocol_errors(t.client_log.read_text(encoding="utf-8", errors="replace"),
                             t.shard.log_text())
    t.check(not errors, "protocol errors:\n    " + "\n    ".join(errors[:5]))
    saved = world.mobile("Explorer")
    t.check(saved is not None, "the saved world has no Explorer")
    cycles = saved.get("ExplorerProgress", {}).get("cycles_entered")
    t.check(cycles == 2, f"the shard counts {cycles} expeditions, not 2")
