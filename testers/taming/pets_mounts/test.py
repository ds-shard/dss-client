# SPDX-License-Identifier: AGPL-3.0-or-later
"""Tamed pet orders and mounts (#37).

A newly created explorer starts with a tamed horse. The rider orders it to stay, steps away,
orders it to follow, verifies it closes the distance, mounts it, and dismounts cleanly.
"""


def find_horse(uo):
    return (uo.nearest(within=12, named="horse")
            or uo.nearest(within=12, named="cavalo"))


def dist(a, b) -> int:
    return max(abs(a[0] - b[0]), abs(a[1] - b[1]))


def run(t):
    rider = t.client("rider")
    uo = rider.uo
    t.wait_until(lambda: uo.name, 10, "rider has no character named")

    horse = t.wait_until(lambda: find_horse(uo), 15, "starter horse not found near the rider")
    t.note(f"found horse {horse.serial} ({horse.name}) at {horse.pos}")

    # Order stay, then step 3 tiles away.
    uo.say("all stay")
    start = uo.xy
    away = (start[0] + 3, start[1])
    uo.goto(*away).wait(timeout=15)
    before_follow = t.wait_until(lambda: find_horse(uo), 10, "lost sight of horse after stepping away")
    d_before = dist(uo.xy, (before_follow.x, before_follow.y))

    # Order follow and wait for the horse to move closer.
    uo.say("all follow me")
    t.wait_until(lambda: (h := find_horse(uo)) is not None and dist(uo.xy, (h.x, h.y)) < d_before, 15,
                 "horse never moved closer after 'all follow me'")
    t.note("horse obeyed stay/follow orders")

    # Mount and dismount cleanly.
    current = find_horse(uo)
    uo.call(f"mount {current.serial}")
    t.wait_until(lambda: uo.mounted, 10, "rider never mounted the horse")
    t.note("rider mounted")

    uo.call("dismount")
    t.wait_until(lambda: not uo.mounted, 10, "rider never dismounted")
    t.wait_until(lambda: find_horse(uo) is not None, 10, "horse did not reappear after dismount")
    t.note("rider dismounted and horse reappeared")
