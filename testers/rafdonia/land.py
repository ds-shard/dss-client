# SPDX-License-Identifier: AGPL-3.0-or-later
"""The land of the Labyrinth's floors in the client, for the testers in this folder: runs over it,
and whether anything of the client's own maps still stands on it (dss RFC-0009 §8)."""

import re
import struct
from pathlib import Path

FLOOR_ROWS = {1: 512, 2: 200}  # blocks from north to south of facet N, where floor N lies
SIDES = ((1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1))
LEG = 16  # tiles; a live shard sends the land 24 tiles ahead

CLIENT_ERROR = re.compile(
    r"Dropped packet|bad dynamic len|Unhandled 0x|Unknown packet|[Mm]alformed|socket error", re.I)
SHARD_ERROR = re.compile(r"\bERROR\b|\bWARN\s+uo_(net|protocol|crypto)\b|\bWARN\b.*\bpacket\b")


def protocol_errors(client_log, shard_log):
    """The lines of either log that report a packet dropped, refused or not understood."""
    return ([line.strip() for line in client_log.splitlines() if CLIENT_ERROR.search(line)]
            + [line.strip() for line in shard_log.splitlines() if SHARD_ERROR.search(line)])


def way(uo, x, y):
    """The steps of the client's planned way to (x, y), or None when it finds none all the way."""
    first = uo.call(f"path {x} {y}")[0]
    steps = re.match(r"(\d+) steps, ending at \((\d+), (\d+)", first.strip())
    ends = steps and (int(steps[2]), int(steps[3]))
    return int(steps[1]) if ends == (x, y) else None


def statics(folder, facet, bx, by):
    """The statics of a block of a floor's map in `folder`, as (x, y, graphic)."""
    if not (folder / f"staidx{facet}.mul").exists():
        return set()  # an install with no maps
    with open(folder / f"staidx{facet}.mul", "rb") as index:
        index.seek((bx * FLOOR_ROWS[facet] + by) * 12)
        at, size = struct.unpack("<II", index.read(8))
    if at == 0xFFFFFFFF:
        return set()
    with open(folder / f"statics{facet}.mul", "rb") as data:
        data.seek(at)
        return {(bx * 8 + x, by * 8 + y, f"0x{graphic:04X}")
                for graphic, x, y, _, _ in struct.iter_unpack("<HBBbH", data.read(size))}


def check_stock_land_gone(t, client):
    """Where the client's install has statics and the shard's floor has none, none is drawn."""
    (sent,) = client.path("data").glob("*-maps")
    here = [part // 8 for part in client.uo.xy]
    facet, checked = client.uo.map, 0
    for bx in range(here[0] - 1, here[0] + 2):
        for by in range(here[1] - 1, here[1] + 2):
            stock = statics(Path(client.uo_directory), facet, bx, by)
            if not stock or statics(sent, facet, bx, by):
                continue
            x, y, graphic = min(stock)
            drawn = [line.strip() for line in client.uo.call(f"tiles {x} {y}")]
            t.check(not any(line.startswith("static") for line in drawn),
                    f"{graphic} of the stock map still stands at {(x, y)}: {drawn}")
            checked += 1
    return checked


def check_starts_from_the_shards_land(t, client):
    """The client's copy of each map is the shard's own land, where nobody has been as well: its
    last block is the one tile the shard named, with nothing on it (dss RFC-0017 §3)."""
    (sent,) = client.path("data").glob("*-maps")
    for facet in FLOOR_ROWS:
        made = sent / f"map{facet}.base"
        t.check(made.exists(), f"map {facet} did not start from land the shard named")
        wide, high, land, z = map(int, made.read_text(encoding="utf-8").split())
        with open(sent / f"map{facet}.mul", "rb") as cells:
            cells.seek((wide * high - 1) * 196 + 4)
            last = cells.read(192)
        t.check(last == struct.pack("<Hb", land, z) * 64,
                f"the last block of map {facet} is not land 0x{land:04X} at {z}")
        t.check(not statics(sent, facet, wide - 1, high - 1),
                f"something stands on the last block of map {facet}")
        t.note(f"map {facet} starts as 0x{land:04X} at {z}")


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


def roam(t, client, runs):
    """Run `runs` legs from where the explorer arrived, on new ground while there is some."""
    uo = client.uo
    cleared = check_stock_land_gone(t, client)
    been = [tuple(uo.xy)]
    for _ in range(runs):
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
