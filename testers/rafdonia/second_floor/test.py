# SPDX-License-Identifier: AGPL-3.0-or-later
"""Down to the Labyrinth's second floor, a fight there, and back with the loot (RFC-0033 §2.2,
RFC-0045 §2).

The explorer waits by a way down until it opens, is told so, and steps onto it. It must arrive in
the desert, the gnomes' side of the open lands, with no creature in sight, on land the client is
sent as it walks. It runs a few legs, then to a kobold it slays and loots. When the floor's hour
has come it must stand on the plaza again, with the stones.
"""

import time

from testers.rafdonia.explorer import FLOOR1, FLOOR2, PLAZA_MAP, STONE, Explorer
from testers.rafdonia.land import protocol_errors, roam

WAY = (580, 1032)  # in the middle of the gnomes' nest
# Where explorers arrive in the desert, and a tile between the four of each side: the tester's
# kobold is on both.
LANDINGS = {(1748, 140), (1812, 140), (1748, 204), (1812, 204)}, \
    {(2000, 1332), (2064, 1332), (2000, 1396), (2064, 1396)}
LAIRS = (1780, 172), (2032, 1364)
KOBOLD = 0x2A
SPREAD = 8  # tiles around a landing that arrivals fall on
RUNS = 2
EACH = 10  # stones a kobold carries


def near(uo, spot):
    return max(abs(uo.x - spot[0]), abs(uo.y - spot[1])) <= SPREAD


def run(t):
    client = t.client()
    me = Explorer(t, client)
    uo = me.uo
    x, y = me.middle
    blue = (x - 3, y)
    me.go_down([blue, (x + 3, y)])
    t.check(uo.map == FLOOR1, f"the portal led to map {uo.map}")
    me.run_to((WAY[0], WAY[1] + 2), within=1)

    me.hears("The ways down to the second floor open", 90, "the hour of the ways down")
    me.go_down([WAY], timeout=15)
    t.check(uo.map == FLOOR2, f"the way down led to map {uo.map}")
    side = next((i for i, spots in enumerate(LANDINGS) if any(near(uo, s) for s in spots)), None)
    t.check(side is not None, f"it arrived at {uo.xy}, by no landing of the desert")
    others = [m.name for m in uo.mobiles() if m.name and m.name != uo.name]
    t.check(not others, f"{others} wait where explorers arrive")
    t.note(f"arrived in the desert at {uo.pos}")

    roam(t, client, RUNS)

    me.run_to(LAIRS[side], within=3, until=lambda: uo.nearest(within=6, named="kobold"))
    t.check(uo.map == FLOOR2, "the floor closed before the explorer met anyone")
    kobold = t.wait_until(lambda: uo.nearest(named="kobold"), 5, f"no kobold by {LAIRS[side]}")
    t.check(kobold.graphic == KOBOLD, f"the kobold has the body {kobold.graphic:#x}")
    corpse = me.slay(kobold)
    t.check(corpse, f"{kobold} left no corpse")
    t.check(me.loot(corpse) == EACH, f"no {EACH} stones in {corpse.name}")
    uo.war(False)
    t.note(f"slew and looted a kobold by {tuple(uo.pos)}")

    me.hears("The second floor closes", 120, "the floor's end")
    t.wait_until(lambda: uo.map == PLAZA_MAP, 10, "the floor closed and the client did not leave")
    t.check(uo.xy == blue, f"it came back at {uo.xy}, not on the Blue portal's tile")
    t.check(me.carried(STONE) == EACH, "the stones did not come back with it")
    time.sleep(1)
    t.stands = tuple(uo.pos)
    t.client_log = client.path("stdout.log")


def check_saved(t, world):
    errors = protocol_errors(t.client_log.read_text(encoding="utf-8", errors="replace"),
                             t.shard.log_text())
    t.check(not errors, "protocol errors:\n    " + "\n    ".join(errors[:5]))
    saved = world.position("Explorer")
    t.check(saved == t.stands, f"the shard saved {saved}, the client stood at {t.stands}")
