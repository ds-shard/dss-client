# SPDX-License-Identifier: AGPL-3.0-or-later
"""Speak, and a second client hears it: each sees the other, the speaker says a line, and the
listener's log narrates it with the speaker's name."""

PHRASE = "the quick brown fox tests the shard"


def heard(listener, speaker_name: str) -> bool:
    """The listener's log has a [SAY] line of the speaker saying the phrase."""
    said = f"{speaker_name}: {PHRASE}"
    return any("[SAY]" in line and said in line for line in listener.log_text().splitlines())


def run(t):
    speaker, listener = t.client("speaker"), t.client("listener")
    names = {}
    for client in (speaker, listener):
        names[client.account] = t.wait_until(
            lambda c=client: c.uo.name, 10, f"{client.account}: the state file named no character"
        )
    t.check(names["speaker"] == "Speaker", f"the speaker plays {names['speaker']!r}")
    t.check(names["listener"] == "Listener", f"the listener plays {names['listener']!r}")

    # Each must see the other before speech can reach it (RFC-0014).
    t.wait_until(
        lambda: any(m.name == "Speaker" for m in listener.uo.mobiles()),
        15, "the listener never saw the speaker",
    )
    t.wait_until(
        lambda: any(m.name == "Listener" for m in speaker.uo.mobiles()),
        15, "the speaker never saw the listener",
    )

    t.check(f"{names['speaker']}: {PHRASE}" not in listener.log_text(),
            "the listener's log had the phrase before it was said")
    speaker.uo.say(PHRASE)
    t.wait_until(lambda: heard(listener, names["speaker"]), 10,
                 f"the listener never heard {names['speaker']} say {PHRASE!r}")
    t.note(f"{names['listener']} heard {names['speaker']}")
