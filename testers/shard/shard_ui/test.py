# SPDX-License-Identifier: AGPL-3.0-or-later
"""Verify ShardUi (0xBF 0x4E58/0x4E59) open, inspect, and close roundtrip."""

import re

HEADER = re.compile(r"^\[SHARDUI\] window=(0x[0-9A-Fa-f]+)")


def run(t):
    uo = t.client("sui1").uo
    t.wait_until(lambda: uo.name, 15, "client never entered the world")

    uo.say("[labirinto")
    match = t.wait_until(
        lambda: next(
            (m.group(1) for line in uo.shardui(timeout=5.0) if (m := HEADER.match(line))),
            None,
        ),
        20,
        "ShardUi window never opened for [labirinto",
    )
    uo.shardui_close(match)
    t.wait_until(
        lambda: all(not HEADER.match(line) for line in uo.shardui(timeout=5.0)),
        10,
        f"ShardUi window {match} did not close",
    )
    t.note(f"opened, inspected, and closed ShardUi window {match}")
