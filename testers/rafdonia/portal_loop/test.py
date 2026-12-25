# SPDX-License-Identifier: AGPL-3.0-or-later
"""From Rafdonia's plaza to the Labyrinth's first floor (RFC-0033 §2-3).

The explorer enters on the plaza, sees the priest and the innkeeper at their posts and the two
portals, walks a few steps, then walks onto the Blue one: the western of the pair. The shard moves
it to some place of the first floor, the Crystal Cavern, with no creature in sight. It runs a few
legs from there, over land that client and shard must read alike. Neither side may log a protocol
error, and the shard must have saved the explorer where the client stands, with its entry through
the Blue portal.
"""

import re
import struct
import time
from pathlib import Path

CHARACTER = "Explorer"
NPCS = ("Ilda the priest", "Tobias the innkeeper")
PORTAL = "0x0F6C"  # uo_ecsr::PORTAL_GRAPHIC
PLAZA_MAP, FLOOR_MAP = 0, 1  # floor N of the Labyrinth is facet N
FLOOR_ROWS = 512  # blocks from north to south
SIGHT = 6  # tiles east and west of the start that are searched for portals
RUNS = 4  # legs run on the floor
SIDES = ((1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1))
LEG = 16  # tiles; a live shard sends the land 24 tiles ahead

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


def way(uo, x, y):
    """The steps of the client's planned way to (x, y), or None when it finds none all the way."""
    first = uo.call(f"path {x} {y}")[0]
    steps = re.match(r"(\d+) steps, ending at \((\d+), (\d+)", first.strip())
    ends = steps and (int(steps[2]), int(steps[3]))
    return int(steps[1]) if ends == (x, y) else None


def statics(folder, bx, by):
    """The statics of a block of the first floor's map in `folder`, as (x, y, graphic)."""
    with open(folder / f"staidx{FLOOR_MAP}.mul", "rb") as index:
        index.seek((bx * FLOOR_ROWS + by) * 12)
        at, size = struct.unpack("<II", index.read(8))
    if at == 0xFFFFFFFF:
        return set()
    with open(folder / f"statics{FLOOR_MAP}.mul", "rb") as data:
        data.seek(at)
        return {(bx * 8 + x, by * 8 + y, f"0x{graphic:04X}")
                for graphic, x, y, _, _ in struct.iter_unpack("<HBBbH", data.read(size))}


def check_stock_land_gone(t, client):
    """Where the client's install has statics and the shard's floor has none, none is drawn."""
    (sent,) = client.path("data").glob("*-maps")
    here = [part // 8 for part in client.uo.xy]
    checked = 0
    for bx in range(here[0] - 1, here[0] + 2):
        for by in range(here[1] - 1, here[1] + 2):
            stock = statics(Path(client.uo_directory), bx, by)
            if not stock or statics(sent, bx, by):
                continue
            x, y, graphic = min(stock)
            drawn = [line.strip() for line in client.uo.call(f"tiles {x} {y}")]
            t.check(not any(line.startswith("static") for line in drawn),
                    f"{graphic} of the stock map still stands at {(x, y)}: {drawn}")
            checked += 1
    return checked


def next_goal(uo, been):
    """A tile the client finds a short way to, away from where it has `been` if there is one."""
    x, y = uo.xy
    goals = [(x + dx * far, y + dy * far) for far in (LEG, LEG * 3 // 4, LEG // 2)
             for dx, dy in SIDES]

    def old(goal):
        return any(max(abs(goal[0] - bx), abs(goal[1] - by)) < LEG // 2 for bx, by in been)

    for goal in sorted(goals, key=old):
        if 0 < (way(uo, *goal) or 0) <= LEG * 2:
            return goal
    return None


def roam(t, client):
    """Run a few legs from where the explorer arrived, on new ground while there is some."""
    uo = client.uo
    cleared = check_stock_land_gone(t, client)
    been = [tuple(uo.xy)]
    for _ in range(RUNS):
        t.in_time("the runs across the floor")
        here = tuple(uo.xy)
        goal = next_goal(uo, been)
        t.check(goal, f"the client finds no way of {LEG // 2} tiles or more from {here}")
        status = uo.gotoexact(*goal).wait(timeout=20)
        t.check(status == "arrived" and tuple(uo.xy) == goal,
                f"the run from {here} to {goal} ended {status!r} at {tuple(uo.pos)}")
        cleared += check_stock_land_gone(t, client)
        been.append(goal)
    t.note(f"ran {' -> '.join(map(str, been))}")
    t.note(f"{cleared} blocks lost every static of the stock map")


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

    others = [m.name for m in uo.mobiles() if m.name and m.name != CHARACTER]
    t.check(not others, f"{others} wait where explorers arrive")
    roam(t, client)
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
