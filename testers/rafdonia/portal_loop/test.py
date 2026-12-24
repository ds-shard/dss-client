# SPDX-License-Identifier: AGPL-3.0-or-later
"""From Rafdonia's plaza to the Labyrinth's first floor (RFC-0033 §2-3).

The explorer enters on the plaza, sees the priest and the innkeeper at their posts and the two
portals, walks a few steps, then walks onto the Blue one: the western of the pair. The shard moves
it to a corner of the first floor, the Crystal Cavern, with no creature in sight. It runs across
that corner's chamber, which client and shard must read alike. Neither side may log a protocol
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
# Where explorers arrive on the first floor: four spots in each corner's chamber (RFC-0045 §3,
# `data/floors/floor1_crystal_cavern.toml`), as the x and the y each corner has.
CORNERS = (((100, 172), (106, 174)), ((1874, 1942), (100, 172)),
           ((98, 166), (1882, 1950)), ((1868, 1940), (1876, 1948)))
STOCK_STATICS = 1  # the corner where the stock map has statics the floor has none of, its north-east
ARRIVAL_SPREAD = 8  # tiles around a spot that arrivals fall on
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


def run_to(t, uo, spot):
    """Run to `spot` in legs short enough for the land a live shard sent ahead of the player."""
    t.in_time(f"the run to {spot}")
    while (left := max(abs(spot[0] - uo.x), abs(spot[1] - uo.y))) > LEG:
        x = uo.x + round((spot[0] - uo.x) * LEG / left)
        y = uo.y + round((spot[1] - uo.y) * LEG / left)
        status = uo.goto(x, y).wait(timeout=20)
        t.check(status == "arrived",
                f"on the way to {spot} the run to {(x, y)} ended {status!r} at {tuple(uo.pos)}")
    status = uo.gotoexact(*spot).wait(timeout=20)
    t.check(status == "arrived" and tuple(uo.xy) == spot,
            f"the run to {spot} ended {status!r} at {tuple(uo.pos)}")
    t.note(f"ran to {tuple(uo.pos)}")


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


def cross_the_chamber(t, client):
    """Run around the four spots of the corner the explorer arrived in."""
    uo = client.uo
    here = tuple(uo.xy)
    spots = [[(west, north), (east, north), (east, south), (west, south)]
             for (west, east), (north, south) in CORNERS]
    near = [(corner, at) for corner in spots for at, spot in enumerate(corner)
            if max(abs(spot[0] - here[0]), abs(spot[1] - here[1])) <= ARRIVAL_SPREAD]
    t.check(near, f"arrived at {here}, which is by no corner of the floor")
    corner, at = near[0]
    # Plan every run while the far land is still the stock map's: what the planner copies now
    # must be forgotten when the shard sends the land.
    for spot in corner:
        uo.call(f"path {spot[0]} {spot[1]}")
    cleared = 0
    for spot in corner[at + 1:] + corner[:at + 1]:
        run_to(t, uo, spot)
        cleared += check_stock_land_gone(t, client)
    t.note(f"{cleared} blocks lost every static of the stock map")
    t.check(cleared or corner is not spots[STOCK_STATICS],
            "no block of the north-east corner lost its statics: is the stock map still map 1?")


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
    cross_the_chamber(t, client)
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
