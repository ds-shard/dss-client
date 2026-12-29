# SPDX-License-Identifier: AGPL-3.0-or-later
"""Verify capability-gated extended skills (0xBF 0x4E57, dss RFC-0046)."""


def run(t):
    uo = t.client("skills1").uo
    t.wait_until(lambda: uo.name, 15, "client never entered the world")

    lines = t.wait_until(
        lambda: (res := uo.call("skills", timeout=10.0))
        if not any("not told the skills yet" in line for line in (res := uo.call("skills", timeout=10.0)))
        else None,
        20,
        "shard never delivered extended skills (0xBF 0x4E57)",
    )
    t.check(
        any("[SKILL]" in line or "No skills practised yet" in line for line in lines),
        f"unexpected skills output: {lines!r}",
    )
    t.note(f"skills_ext negotiated and answered with {len(lines)} line(s)")
