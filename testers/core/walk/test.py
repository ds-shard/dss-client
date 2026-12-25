# SPDX-License-Identifier: AGPL-3.0-or-later
"""Walk a short route over the ground around the start, and check that client and shard agree.

The route is found near where the character enters, from what the client says is on each tile
(`tiles x y`), so the tester needs no coordinates of its own and works wherever the test shard
spawns its characters:

- flat: a tile at the start's height with nothing on it;
- slope: two neighbouring bare land tiles whose heights differ, walked from the lower to the
  higher;
- stairs: a static with the Bridge flag (stairs and ramps), walked onto.

The flat leg must be there. A slope or stairs are walked where the land has them: on the shard's
own land characters start on a plaza with neither near, and the notes say which legs were left
out.

Each leg is a `gotoexact` that must arrive, and the height must change where the ground does.
After the run, the shard must have saved the character exactly where the client last saw it,
height included: both resolved the same terrain the same way.

Set a leg in ROUTE to a tile `(x, y)` to walk there instead of searching.
"""

import re
import time

SEARCH_RADIUS = 12  # tiles around the start; inside the client's loaded view
CANDIDATES = 5  # tiles of a kind tried before the leg fails
LEG_TIMEOUT = 45
ROUTE = {"flat": None, "slope": None, "stairs": None}

_TILE = re.compile(r"^(land|static|item|mobile|multi)\s+0x[0-9A-Fa-f]+\s+z=(-?\d+)(.*)$")


def tile(uo, x, y):
    """(land z, land flags, [(static z, flags)]) of a tile, or None when nothing is loaded."""
    land = None
    statics = []
    for line in uo.call(f"tiles {x} {y}"):
        m = _TILE.match(line.strip())
        if not m:
            continue
        kind, z, rest = m.group(1), int(m.group(2)), m.group(3)
        flags = rest.split("h=", 1)[-1] if kind != "land" else rest
        flags = {f.strip() for f in re.sub(r"^\s*-?\d+\s*", "", flags).split(",") if f.strip()}
        if kind == "land":
            land = (z, flags)
        elif kind in ("static", "item", "multi"):
            statics.append((z, flags))
    if land is None:
        return None
    return land[0], land[1], statics


def ring(cx, cy, radius):
    """Tiles around (cx, cy), nearest first."""
    tiles = [(cx + dx, cy + dy) for dx in range(-radius, radius + 1)
             for dy in range(-radius, radius + 1) if (dx, dy) != (0, 0)]
    return sorted(tiles, key=lambda p: (max(abs(p[0] - cx), abs(p[1] - cy)), p))


def bare(info):
    return info is not None and not info[2] and not ({"Impassable", "Wet"} & info[1])


def survey(t, uo, start):
    """Find candidate tiles for each leg near the start."""
    found = {"flat": [], "slope": [], "stairs": []}
    seen = {}
    for x, y in ring(start[0], start[1], SEARCH_RADIUS):
        t.in_time("the survey of the tiles around the start")
        info = seen[(x, y)] = tile(uo, x, y)
        if info is None:
            continue
        if bare(info) and info[0] == start[2] and len(found["flat"]) < CANDIDATES:
            found["flat"].append(((x, y), info[0]))
        if any("Bridge" in flags for _, flags in info[2]) and len(found["stairs"]) < CANDIDATES:
            found["stairs"].append(((x, y), max(z for z, _ in info[2])))
        for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
            other = seen.get((nx, ny))
            if bare(info) and bare(other) and 2 <= abs(info[0] - other[0]) <= 10 \
                    and len(found["slope"]) < CANDIDATES:
                low, high = sorted([((x, y), info[0]), ((nx, ny), other[0])], key=lambda p: p[1])
                found["slope"].append((low, high))
        if all(len(v) >= CANDIDATES for v in found.values()):
            break
    t.note("survey: " + ", ".join(f"{k} {len(v)}" for k, v in found.items()))
    return found


def walk_to(t, uo, xy):
    status = uo.gotoexact(*xy).wait(timeout=LEG_TIMEOUT)
    return status == "arrived" and tuple(uo.xy) == tuple(xy)


def run(t):
    uo = t.client().uo
    t.wait_until(lambda: uo.name, 10, "the state file never named the character")
    start = tuple(uo.pos)
    t.note(f"start {start}")
    found = survey(t, uo, start) if None in ROUTE.values() else {}

    # Flat: arrive, height unchanged.
    flat = [(ROUTE["flat"], None)] if ROUTE["flat"] else found.get("flat", [])
    t.check(flat, f"no bare tile at height {start[2]} within {SEARCH_RADIUS} tiles of {start}")
    for xy, _ in flat:
        if walk_to(t, uo, xy):
            t.check(uo.z == start[2], f"flat: at {tuple(uo.pos)}, but the walk began at z {start[2]}")
            t.note(f"flat: {start} -> {tuple(uo.pos)}")
            break
    else:
        t.check(False, f"flat: no walk arrived; tried {[xy for xy, _ in flat]}")

    # Slope: lower tile, then the higher one; the height must rise.
    if ROUTE["slope"]:
        slopes = [((ROUTE["slope"][0], None), (ROUTE["slope"][1], None))]
    else:
        slopes = found.get("slope", [])
    if not slopes:
        t.note(f"slope: none of bare land within {SEARCH_RADIUS} tiles of {start}, left out")
    for (low, _), (high, _) in slopes:
        if walk_to(t, uo, low):
            before = tuple(uo.pos)
            if walk_to(t, uo, high):
                t.check(uo.z > before[2],
                        f"slope: walked {before} -> {tuple(uo.pos)} and the height did not rise")
                t.note(f"slope: {before} -> {tuple(uo.pos)}")
                break
    else:
        t.check(not slopes, f"slope: no walk arrived; tried {[(l, h) for (l, _), (h, _) in slopes]}")

    # Stairs: onto a Bridge static; the character stands above the land.
    stairs = [(ROUTE["stairs"], None)] if ROUTE["stairs"] else found.get("stairs", [])
    if not stairs:
        t.note(f"stairs: none within {SEARCH_RADIUS} tiles of {start}, left out")
    for xy, _ in stairs:
        land = tile(uo, *xy)
        if walk_to(t, uo, xy):
            t.check(land is None or uo.z > land[0],
                    f"stairs: at {tuple(uo.pos)}, not above the land at z {land and land[0]}")
            t.note(f"stairs: {tuple(uo.pos)}")
            break
    else:
        t.check(not stairs, f"stairs: no walk arrived; tried {[xy for xy, _ in stairs]}")

    # The walk is over; give the last step a moment to be confirmed before the shard stops.
    t.wait_until(lambda: not uo.nav.active, 10, "the walk never ended")
    time.sleep(1.0)
    t.last_pos = tuple(uo.pos)


def check_saved(t, world):
    saved = world.position("Walker")
    t.check(saved == t.last_pos,
            f"the shard saved the walker at {saved}, but the client last saw {t.last_pos}")
