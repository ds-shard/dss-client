# SPDX-License-Identifier: AGPL-3.0-or-later
"""From Rafdonia's plaza to the Labyrinth's first floor (RFC-0033 §2-3).

The explorer enters on the plaza, sees the priest and the innkeeper at their posts and the two
portals, walks a few steps, then walks onto the Blue one: the western of the pair. The shard moves
it to the first floor, where it walks again and trades blows with a creature. Neither side may log
a protocol error, and the shard must have saved the explorer on that floor with its entry through
the Blue portal.
"""

import re
import time

CHARACTER = "Explorer"
NPCS = ("Ilda the priest", "Tobias the innkeeper")
PORTAL = "0x0F6C"  # uo_ecsr::PORTAL_GRAPHIC
PLAZA_MAP, FLOOR_MAP = 0, 1  # floor N of the Labyrinth is facet N
SIGHT = 6  # tiles east and west of the start that are searched for portals
GUARDIAN = "the Deathfiend"  # the floor's guardian: fought only when nothing else is around

CLIENT_ERROR = re.compile(
    r"Dropped packet|bad dynamic len|Unhandled 0x|Unknown packet|[Mm]alformed|socket error", re.I)
SHARD_ERROR = re.compile(r"\bERROR\b|\bWARN\s+uo_(net|protocol|crypto)\b|\bWARN\b.*\bpacket\b")


def portals(uo):
    """The tiles with a portal in the row of the start, west to east."""
    x, y, _ = uo.pos
    return [(px, y) for px in range(x - SIGHT, x + SIGHT + 1)
            if any(line.split()[:2] == ["item", PORTAL] for line in uo.call(f"tiles {px} {y}"))]


def protocol_errors(client_log, shard_log):
    """The lines of either log that report a packet dropped, refused or not understood."""
    return ([line.strip() for line in client_log.splitlines() if CLIENT_ERROR.search(line)]
            + [line.strip() for line in shard_log.splitlines() if SHARD_ERROR.search(line)])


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


def foes(uo):
    """The creatures in view, nearest first, the guardian last."""
    seen = [m for m in uo.mobiles() if m.name and m.name != CHARACTER]
    return sorted(seen, key=lambda m: (m.name == GUARDIAN, m.distance))


def find_foe(t, uo):
    """A creature in view, walking around for one if none is."""
    x, y, _ = uo.pos
    for dx, dy in ((0, 0), (10, 0), (0, 10), (-10, 0), (0, -10)):
        t.in_time("looking for a creature")
        if (dx, dy) != (0, 0):
            uo.goto(x + dx, y + dy).wait(timeout=10)
        if uo.wait(lambda: foes(uo), timeout=4):
            return foes(uo)[0]
    t.check(False, f"no creature within sight of {(x, y)} on the first floor")


def fight(t, uo):
    """Close with a creature and fight until a blow lands on either side."""
    foe = find_foe(t, uo)
    before = uo.hp
    uo.war(True)
    uo.attack(foe.serial)
    end = time.monotonic() + 60
    while time.monotonic() < end:
        t.in_time("the fight")
        now = next((m for m in uo.mobiles() if m.serial == foe.serial), None)
        if now is None:  # killed, or out of sight
            foe = find_foe(t, uo)
            uo.attack(foe.serial)
            continue
        if uo.hp < before or (now.max_hits and now.hp_pct < 100):  # 0 hits: not told yet
            t.note(f"fought {now.name}: it is at {now.hp_pct:.0f}%, the explorer at "
                   f"{uo.hp}/{uo.max_hp}")
            uo.cancel_walk()
            return
        if now.distance > 1 and not uo.nav.active:
            uo.goto(now.x, now.y)
        time.sleep(0.2)
    t.check(False, f"no blow landed in 60 s against {foe.name}")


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
    uo.cancel_walk()  # its goal is on the other map
    t.wait_until(lambda: not uo.nav.active, 10, "the walk to the portal never ended")
    t.note(f"arrived on the first floor at {tuple(uo.pos)}")

    step_away(t, uo, "the first floor")
    fight(t, uo)
    t.check(uo.map == FLOOR_MAP, f"the explorer left the first floor for map {uo.map}")
    t.client_log = client.path("stdout.log")


def check_saved(t, world):
    errors = protocol_errors(t.client_log.read_text(encoding="utf-8", errors="replace"),
                             t.shard.log_text())
    t.check(not errors, "protocol errors:\n    " + "\n    ".join(errors[:5]))
    saved = world.mobile(CHARACTER)
    t.check(saved is not None, f"the saved world has no {CHARACTER!r}")
    entry = saved.get("CycleEntry", {})
    t.check(entry.get("portal") == "Blue", f"the saved entry is {entry}, not by the Blue portal")
