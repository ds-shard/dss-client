# SPDX-License-Identifier: AGPL-3.0-or-later
"""Creatures strike with the essence of their kind (RFC-0033 §3.3), and the player sees it coming.

The explorer meets a goblin, a gnome and a ghoul in turn. Each must show, on the client: the glow
of its color around the caster while it winds up; then what it casts, a bolt that flies from the
caster or one that falls on the explorer; then what it did. The goblin's poisons, the gnome's
hurts, and the ghoul's gives it back some of the hits it lost.
"""

import time

from testers.rafdonia.explorer import FLOOR1, Explorer

GLOW = 0x373A  # around whoever winds up a cast
GREEN, YELLOW, BLACK = 0x44, 0x35, 0x455  # hues of the essences
GREEN_BOLT, BLACK_BOLT = 0x36E4, 0x36D4
CAST = 25  # seconds the longest wait for a cast takes: a ghoul's comes back after ten
GOBLIN, GNOME, GHOUL = (158, 140), (136, 162), (114, 140)


def find(t, me, spot, name):
    """Run to where the one called `name` lives, and return it once in sight."""
    me.run_to(spot, within=3, until=lambda: me.uo.nearest(within=6, named=name))
    return t.wait_until(lambda: me.uo.nearest(named=name), 10, f"{name} is not at {spot}")


def hears_effect(me, kind, graphic, hue, source, timeout, what):
    """Wait for the next effect of that make that starts from the serial `source`."""
    me.hears(rf"\[EFFECT\] {kind} 0x{graphic:04X} hue 0x{hue:04X}: {source} ", timeout, what)


def sees_cast(t, me, caster, hue, bolt):
    """Wait until `caster` winds up in `hue` and its `bolt` follows, a (kind, graphic, hue, the
    serial it starts from); the hits the explorer had as the glow began."""
    hears_effect(me, "FixedFrom", GLOW, hue, caster.serial, CAST, f"the glow of {caster.name}")
    hits, began = me.uo.hp, time.monotonic()
    hears_effect(me, *bolt, 4, f"the bolt of {caster.name}, which glowed")
    t.note(f"{caster.name}: {time.monotonic() - began:.1f} s of glow before the strike")
    return hits


def share(me, mobile):
    """The part of its hits that `mobile` has left, as its bar shows it."""
    there = me.foe(mobile.serial)
    return there["hits"] / max(1, there["maxHits"]) if there else 0


def run(t):
    me = Explorer(t, t.client())
    uo = me.uo
    x, y = me.middle
    me.go_down([(x - 3, y), (x + 3, y)])
    t.check(uo.map == FLOOR1, f"the Blue portal led to map {uo.map}")

    goblin = find(t, me, GOBLIN, "goblin")
    hits = sees_cast(t, me, goblin, GREEN, ("Moving", GREEN_BOLT, GREEN, goblin.serial))
    t.wait_until(lambda: uo.poisoned, 3, "the goblin's bolt landed, and the bar shows no poison")
    t.wait_until(lambda: uo.hp < hits, 5, f"still {hits} hits after the goblin's bolt")
    me.slay(goblin)
    uo.war(False)

    # A gnome leaves alone who leaves it alone.
    gnome = find(t, me, GNOME, "gnome")
    at = len(me.client.log_text())
    time.sleep(3)
    cast = [line for line in me.client.log_text()[at:].splitlines() if gnome.serial in line]
    t.check(not cast, f"a gnome nobody touched did {cast}")
    me.run_to((gnome.x, gnome.y), within=1)
    uo.war(True)
    uo.attack(gnome)
    hits = sees_cast(t, me, gnome, YELLOW, ("Lightning", 0, YELLOW, uo.state["charID"]))
    t.wait_until(lambda: uo.hp < hits, 3, f"still {hits} hits after the gnome's bolt")
    me.slay(gnome)
    uo.war(False)

    # A ghoul drains once it has lost enough of its own.
    ghoul = find(t, me, GHOUL, "ghoul")
    uo.request_hp(ghoul)
    uo.war(True)
    uo.attack(ghoul)
    hears_effect(me, "FixedFrom", GLOW, BLACK, ghoul.serial, 60, "the glow of the ghoul")
    uo.war(False)  # a blow would break the cast
    low = share(me, ghoul)
    hears_effect(me, "Moving", BLACK_BOLT, BLACK, ghoul.serial, 4, "the bolt of the ghoul")
    t.wait_until(lambda: share(me, ghoul) > low, 3, f"the ghoul gained nothing over {low:.0%}")
    t.check(uo.map == FLOOR1 and not uo.ghost, "the explorer did not live to tell of it")
