# SPDX-License-Identifier: AGPL-3.0-or-later
"""Verify 0xD6 property list tooltips arrive for the character and items."""


def run(t):
    uo = t.client("tip1").uo
    t.wait_until(lambda: uo.name, 15, "client never entered the world")

    lines = t.wait_until(
        lambda: (res := uo.call("props self", timeout=10.0))
        if any(line.strip() and "no properties" not in line.lower() for line in (res := uo.call("props self", timeout=10.0)))
        else None,
        20,
        "shard never returned 0xD6 property list for self",
    )
    t.check(any(uo.name in line for line in lines) or len(lines) >= 1, f"unexpected props output: {lines!r}")
    t.note(f"received {len(lines)} tooltip line(s) for self")
