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

PLAZA_MAP, FLOOR_MAP = 0, 1
FLOOR_ROWS = 512  # blocks from north to south
BLUE, RED = (3592, 2066), (3598, 2066)
LANDING = (1874, 172)  # `labyrinth_landing` of tester.toml: where each cycle puts the explorer
ARRIVAL_SPREAD = 8  # tiles around a spot that arrivals fall on
LEG = 16  # tiles; the shard sends the land 24 tiles ahead
WALLS = (1858, 190)  # by the chamber's west and south walls
SEEN = 3  # blocks around the explorer whose land the shard sends


def go_down(t, uo):
    """Step onto the two portals in turn until one of them is open."""
    def down():
        for portal in (BLUE, RED):
            if uo.map == PLAZA_MAP:
                uo.gotoexact(portal[0], portal[1] + 2).wait(timeout=5)
            if uo.map == PLAZA_MAP:
                uo.gotoexact(*portal).wait(timeout=5)
            time.sleep(0.3)
            if uo.map == FLOOR_MAP:
                return True
        return False

    t.wait_until(down, 45, "neither portal ever led down")
    uo.cancel_walk()  # its goal is on the other map
    t.wait_until(lambda: not uo.nav.active, 10, "the walk to the portal never ended")


def near(uo, spot):
    return max(abs(uo.x - spot[0]), abs(uo.y - spot[1])) <= ARRIVAL_SPREAD


def run_to(t, uo, spot):
    """Run to `spot` in legs short enough for the land sent ahead of the explorer."""
    while (left := max(abs(spot[0] - uo.x), abs(spot[1] - uo.y))) > 2:
        part = min(1, LEG / left)
        goal = (uo.x + round((spot[0] - uo.x) * part), uo.y + round((spot[1] - uo.y) * part))
        status = uo.goto(*goal).wait(timeout=15)
        t.check(status == "arrived",
                f"on the way to {spot} the run to {goal} ended {status!r} at {tuple(uo.pos)}")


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
    t.wait_until(lambda: uo.name, 10, "the state file never named the character")
    go_down(t, uo)
    t.check(near(uo, LANDING),
            f"the first cycle put the explorer at {tuple(uo.pos)}, not by {LANDING}")
    run_to(t, uo, WALLS)
    time.sleep(2)  # the last of the land around it
    t.check(uo.map == FLOOR_MAP, "the floor closed before the explorer got there")
    before = blocks(client, WALLS)
    t.note(f"first cycle: down by {LANDING}, ran to {tuple(uo.pos)}")

    t.wait_until(lambda: uo.map == PLAZA_MAP, 60, "the floor never cast the explorer out")
    uo.cancel_walk()
    go_down(t, uo)
    t.check(near(uo, LANDING), f"the second cycle put it at {tuple(uo.pos)}, not by {LANDING}")
    run_to(t, uo, WALLS)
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
