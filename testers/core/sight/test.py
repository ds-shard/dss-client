# SPDX-License-Identifier: AGPL-3.0-or-later
"""Who is behind one's back is not on the client, and is again once one turns (dss RFC-0066).

The other player walks away from the watcher, who looks the opposite way: past the few tiles one
notices all around, the watcher's client must lose them, and have them back after it turns.
"""

STEPS = {"east": (1, 0), "west": (-1, 0), "south": (0, 1), "north": (0, -1)}
OPPOSITE = {"east": "west", "west": "east", "south": "north", "north": "south"}
AWAY = 8


def run(t):
    watcher, other = t.client("watcher").uo, t.client("other").uo

    def shown():
        return any(m.name == "Other" for m in watcher.mobiles())

    def face(way):
        dx, dy = STEPS[way]
        back = watcher.xy
        watcher.walk(way)
        t.wait_until(lambda: watcher.direction.lower() == way or watcher.xy != back, 5,
                     f"the watcher never turned {way}: it faces {watcher.direction}")

    for uo in (watcher, other):
        t.wait_until(lambda c=uo: c.name, 10, "a client never named its character")
    t.wait_until(shown, 15, "the watcher never saw the other beside it")

    x, y = watcher.xy
    for way, (dx, dy) in STEPS.items():
        if other.gotoexact(x + dx * AWAY, y + dy * AWAY).wait(timeout=8) == "arrived":
            break
        other.cancel_walk()
    else:
        t.check(False, f"no open way of {AWAY} tiles from {(x, y)}")

    face(way)
    t.wait_until(shown, 5, f"the other, {AWAY} tiles {way}, is not seen by who looks there")
    face(OPPOSITE[way])
    t.wait_until(lambda: not shown(), 5, "who is behind the watcher's back is still shown")
    face(way)
    t.wait_until(shown, 5, "the other did not come back when the watcher turned")
    t.note(f"{AWAY} tiles {way}: seen, lost behind the back, seen again")
