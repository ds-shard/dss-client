# SPDX-License-Identifier: AGPL-3.0-or-later
"""Combat knockout of an explorer (RFC-0033, #37).

The explorer enters the first floor, meets a lethal ogre near the landing, and verifies the shard
handles the knockout cleanly (either downed/ghost state, hp hitting 0, or cast back to the plaza on
Felucca) with zero protocol errors.
"""

from testers.rafdonia.explorer import FLOOR1, Explorer

OGRE = (144, 140)
FELUCCA = 0


def run(t):
    me = Explorer(t, t.client())
    uo = me.uo
    x, y = me.middle
    me.go_down([(x - 3, y), (x + 3, y)])
    t.check(uo.map == FLOOR1, f"the Blue portal led to map {uo.map}")

    me.run_to(OGRE, within=1, until=lambda: uo.nearest(within=3, named="ogre"))
    t.wait_until(lambda: uo.ghost or uo.hp <= 0 or uo.map == FELUCCA, 30,
                 "lethal ogre never knocked out the explorer")
    t.note(f"knockout observed: map={uo.map} hp={uo.hp} ghost={uo.ghost}")
