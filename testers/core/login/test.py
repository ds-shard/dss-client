# SPDX-License-Identifier: AGPL-3.0-or-later
"""Log in and enter the world: the client plays the character the shard made for its account,
alive, on Felucca, and after the run the shard saved it offline where the client last saw it."""

CHARACTER = "Login One"


def run(t):
    uo = t.client().uo
    name = t.wait_until(lambda: uo.name, 10, "the state file never named the character")
    t.check(name == CHARACTER, f"the client plays {name!r}, not {CHARACTER!r}")
    t.check(uo.map == 0, f"the character is on map {uo.map}, not Felucca (0)")
    t.wait_until(lambda: uo.max_hp > 0, 10, "the client never got the character's hit points")
    t.check(not uo.ghost, "the character entered the world dead")
    t.last_pos = tuple(uo.pos)
    t.note(f"{name} entered at {t.last_pos}")


def check_saved(t, world):
    mobile = world.mobile(CHARACTER)
    t.check(mobile is not None, f"the saved world has no {CHARACTER!r}")
    t.check(mobile.get("PlayerCharacter", {}).get("online") is False,
            "the character is still online after the shard stopped")
    saved = world.position(CHARACTER)
    t.check(saved == t.last_pos, f"saved at {saved}, but the client last saw {t.last_pos}")
