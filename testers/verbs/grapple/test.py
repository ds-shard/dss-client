# SPDX-License-Identifier: AGPL-3.0-or-later
"""Take hold of someone, and let go (RFC-0041 §3).

The holder says `grapple` and picks the other player, whose client must know that it cannot walk
and must not move while it is held. After `let go` it walks again. The holder's breath pays for it.
"""

import time

from uo import Event


def step(uo, dx):
    """Ask for a walk to the tile `dx` away; returns whether the character got there."""
    x, y, _ = uo.pos
    arrived = uo.gotoexact(x + dx, y).wait(timeout=4) == "arrived"
    uo.cancel_walk()
    return arrived and tuple(uo.xy) == (x + dx, y)


def run(t):
    holder, held = t.client("holder").uo, t.client("held").uo
    for uo in (holder, held):
        t.wait_until(lambda c=uo: c.name, 10, "a client never named its character")
    them = t.wait_until(lambda: next((m for m in holder.mobiles() if m.name == "Held"), None), 10,
                        "the holder never saw the other")
    t.check(not held.paralyzed, "held before anyone took hold")
    breath = holder.stamina

    holder.events.drain()
    holder.say("grapple")
    t.check(holder.wait_for(Event.TARGET_REQUEST, timeout=5), "the shard never asked whom to grapple")
    holder.target(them.serial)
    t.wait_until(lambda: held.paralyzed, 5, "the held one's client was never told it cannot walk")
    t.wait_until(lambda: holder.stamina < breath, 5, "the hold cost the holder nothing")
    stood = tuple(held.pos)
    t.check(not step(held, 1), "the held one walked away")
    t.check(tuple(held.pos) == stood, f"held at {stood}, now at {tuple(held.pos)}")
    t.note(f"held at {stood}; the holder's breath went from {breath} to {holder.stamina}")

    holder.say("let go")
    t.wait_until(lambda: not held.paralyzed, 5, "the held one's client was never told it is free")
    t.check(any(step(held, dx) for dx in (1, -1)), "it cannot walk after it was let go")
    t.note(f"free, and walked to {tuple(held.pos)}")
    time.sleep(1)  # the last step's answer
    t.stands = tuple(held.pos)


def check_saved(t, world):
    saved = world.position("Held")
    t.check(saved == t.stands, f"the shard saved it at {saved}, its client stood at {t.stands}")
