# SPDX-License-Identifier: AGPL-3.0-or-later
"""The Labyrinth's first floor changes shape from one cycle to the next (RFC-0040 §3).

The explorer goes down in the first cycle and runs to a corner of the chamber it arrived in, where
two walls are in sight. The floor casts it out, it goes down again, into the same chamber (an
arrival is drawn over the whole floor, so the shard is asked for this one: `labyrinth_landing`),
and runs to the same place. There the client must hold and draw the new land and walls, and nothing
of the old.
"""

import struct
import time

from testers.rafdonia.explorer import Explorer

PLAZA_MAP, FLOOR_MAP = 0, 1
FLOOR_ROWS = 512  # blocks from north to south
LANDING = (1874, 172)  # `labyrinth_landing` of tester.toml: where each cycle puts the explorer
ARRIVAL_SPREAD = 8  # tiles around a spot that arrivals fall on
WALLS = (1858, 190)  # by the chamber's west and south walls
SEEN = 3  # blocks around the explorer whose land the shard sends


def near(uo, spot):
    return max(abs(uo.x - spot[0]), abs(uo.y - spot[1])) <= ARRIVAL_SPREAD


def blocks(client, middle):
    """The blocks around `middle` in the client's copy of the floor: {block: (land, statics)}."""
    (folder,) = client.path("data").glob("*-maps")
    found = {}
    with open(folder / f"map{FLOOR_MAP}.mul", "rb") as land, \
            open(folder / f"staidx{FLOOR_MAP}.mul", "rb") as index, \
            open(folder / f"statics{FLOOR_MAP}.mul", "rb") as data:
        for bx in range(middle[0] // 8 - SEEN, middle[0] // 8 + SEEN + 1):
            for by in range(middle[1] // 8 - SEEN, middle[1] // 8 + SEEN + 1):
                block = bx * FLOOR_ROWS + by
                land.seek(block * 196 + 4)
                index.seek(block * 12)
                at, size = struct.unpack("<II", index.read(8))
                statics = set()
                if at != 0xFFFFFFFF:
                    data.seek(at)
                    statics = {(bx * 8 + x, by * 8 + y, f"0x{graphic:04X}") for graphic, x, y, _, _
                               in struct.iter_unpack("<HBBbH", data.read(size))}
                found[bx, by] = (land.read(192), statics)
    return found


def drawn(uo, x, y):
    """The graphics of the statics the client draws on a tile."""
    lines = [line.split() for line in uo.call(f"tiles {x} {y}")]
    return {words[1] for words in lines if words[:1] == ["static"]}


def run(t):
    client = t.client()
    uo = client.uo
    me = Explorer(t, client)
    x, y = me.middle
    portals = [(x - 3, y), (x + 3, y)]
    me.go_down(portals)
    t.check(near(uo, LANDING),
            f"the first cycle put the explorer at {tuple(uo.pos)}, not by {LANDING}")
    me.run_to(WALLS)
    time.sleep(2)  # the last of the land around it
    t.check(uo.map == FLOOR_MAP, "the floor closed before the explorer got there")
    before = blocks(client, WALLS)
    t.note(f"first cycle: down by {LANDING}, ran to {tuple(uo.pos)}")

    t.wait_until(lambda: uo.map == PLAZA_MAP, 60, "the floor never cast the explorer out")
    uo.cancel_walk()
    me.go_down(portals)
    t.check(near(uo, LANDING), f"the second cycle put it at {tuple(uo.pos)}, not by {LANDING}")
    me.run_to(WALLS)
    time.sleep(2)
    after = blocks(client, WALLS)
    changed = [block for block in after if after[block] != before[block]]
    t.check(changed, "the client holds the first cycle's land in the second")

    came = sorted(set().union(*(after[b][1] - before[b][1] for b in changed)))
    gone = sorted(set().union(*(before[b][1] - after[b][1] for b in changed)))
    t.note(f"second cycle: {len(changed)} of {len(after)} blocks are new, "
           f"{len(came)} statics came and {len(gone)} went")
    t.check(came and gone, "no wall of the chamber is new")
    for x, y, graphic in came[::max(1, len(came) // 8)]:
        t.check(graphic in drawn(uo, x, y), f"{graphic} of the new floor is not drawn at {(x, y)}")
    for x, y, graphic in gone[::max(1, len(gone) // 8)]:
        t.check(graphic not in drawn(uo, x, y), f"{graphic} of the old floor still stands at {(x, y)}")
