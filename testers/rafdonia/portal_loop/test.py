# SPDX-License-Identifier: AGPL-3.0-or-later
"""From Rafdonia's plaza to the Labyrinth's first floor (RFC-0033 §2-3).

The explorer enters on the plaza, sees the priest and the innkeeper at their posts and the two
portals, walks a few steps, then walks onto the Blue one: the western of the pair. The shard moves
it to some place of the first floor, the Crystal Cavern, with no creature in sight. It runs a few
legs from there, over land that client and shard must read alike. Neither side may log a protocol
error, and the shard must have saved the explorer where the client stands, with its entry through
the Blue portal.
"""

import time

from testers.rafdonia.land import check_starts_from_the_shards_land, protocol_errors, roam

CHARACTER = "Explorer"
NPCS = ("Ilda the priest", "Tobias the innkeeper")
PORTAL = "0x0F6C"  # uo_ecsr::PORTAL_GRAPHIC
PLAZA_MAP, FLOOR_MAP = 0, 1  # floor N of the Labyrinth is facet N
SIGHT = 6  # tiles east and west of the start that are searched for portals
RUNS = 4  # legs run on the floor


def portals(uo):
    """The tiles with a portal in the row of the start, west to east."""
    x, y, _ = uo.pos
    return [(px, y) for px in range(x - SIGHT, x + SIGHT + 1)
            if any(line.split()[:2] == ["item", PORTAL] for line in uo.call(f"tiles {px} {y}"))]


def step_away(t, uo, where):
    """Walk to a tile two steps away, whichever side is open."""
    x, y, _ = uo.pos
    tried = []
    for dx, dy in ((0, -2), (0, 2), (2, 0), (-2, 0), (2, 2), (-2, -2), (2, -2), (-2, 2)):
        t.in_time(f"walking on {where}")
        goal = (x + dx, y + dy)
        tried.append(goal)
        if uo.gotoexact(*goal).wait(timeout=6) == "arrived" and tuple(uo.xy) == goal:
            t.note(f"{where}: walked {(x, y)} -> {goal}")
            return
        uo.cancel_walk()
    t.check(False, f"{where}: no walk from {(x, y)} arrived; tried {tried}")


def run(t):
    client = t.client()
    uo = client.uo
    name = t.wait_until(lambda: uo.name, 10, "the state file never named the character")
    t.check(name == CHARACTER, f"the client plays {name!r}, not {CHARACTER!r}")
    t.check(uo.map == PLAZA_MAP, f"the explorer entered on map {uo.map}, not Rafdonia's")
    start = tuple(uo.pos)
    for npc in NPCS:
        t.wait_until(lambda n=npc: any(m.name == n for m in uo.mobiles()), 10,
                     f"{npc} is not on the plaza")
    found = t.wait_until(lambda: len(both := portals(uo)) == 2 and both, 10,
                         f"the two portals never stood within {SIGHT} tiles of {start[:2]}")
    t.note(f"plaza {start}, portals at {found}")
    step_away(t, uo, "the plaza")

    uo.gotoexact(*found[0])
    t.wait_until(lambda: uo.map == FLOOR_MAP, 20,
                 f"the Blue portal at {found[0]} never led to the first floor")
    t.wait_until(lambda: not uo.nav.active, 2, "the walk to the portal goes on past it")
    t.note(f"arrived on the first floor at {tuple(uo.pos)}")

    others = [m.name for m in uo.mobiles() if m.name and m.name != CHARACTER]
    t.check(not others, f"{others} wait where explorers arrive")
    check_starts_from_the_shards_land(t, client)
    roam(t, client, RUNS)
    t.check(uo.map == FLOOR_MAP, f"the explorer left the first floor for map {uo.map}")
    time.sleep(1)  # the last step's answer
    t.stands = tuple(uo.pos)
    t.client_log = client.path("stdout.log")


def check_saved(t, world):
    errors = protocol_errors(t.client_log.read_text(encoding="utf-8", errors="replace"),
                             t.shard.log_text())
    t.check(not errors, "protocol errors:\n    " + "\n    ".join(errors[:5]))
    saved = world.mobile(CHARACTER)
    t.check(saved is not None, f"the saved world has no {CHARACTER!r}")
    pos = saved.get("Position", {})
    saved_at = (pos.get("x"), pos.get("y"), pos.get("z"))
    t.check(saved_at == t.stands, f"the shard saved {saved_at}, the client stood at {t.stands}")
    entry = saved.get("CycleEntry", {})
    t.check(entry.get("portal") == "Blue", f"the saved entry is {entry}, not by the Blue portal")
