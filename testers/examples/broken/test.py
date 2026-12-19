# SPDX-License-Identifier: AGPL-3.0-or-later
"""A broken copy of the sample tester (`examples/sample`): it expects a name the shard never
made, so it must fail and say why, and the run must still be replayed."""

EXPECTED_NAME = "Somebody Else"  # broken on purpose


def run(t):
    uo = t.client().uo
    name = t.wait_until(lambda: uo.name, 10, "the state file never named the character")
    t.check(name == EXPECTED_NAME, f"the client plays {name!r}, not {EXPECTED_NAME!r}")
    t.check(uo.max_hp > 0, f"the character has {uo.max_hp} maximum hit points")
    t.last_pos = uo.pos
    t.note(f"{name} entered at {uo.pos}")


def check_saved(t, world):
    saved = world.position(EXPECTED_NAME)
    t.check(saved is not None, f"the saved world has no {EXPECTED_NAME!r}")
    t.check(saved == tuple(t.last_pos),
            f"saved at {saved}, but the client last saw {tuple(t.last_pos)}")
