# SPDX-License-Identifier: AGPL-3.0-or-later
"""Who may loot whom is the shard's to say, so the client must tell it (RFC-0043 §3).

Ann forms a party with Bob and enters `/loot` in the chat box. Each time the shard must answer with
the choice she made. It keeps the choice from one party to the next, and forgets it when she logs
out, and so must her client: the first `/loot` after that lets her party loot again.
"""

from uo import Event

MAY = "allow your party to loot your corpse"
MAY_NOT = "prevent your party from looting your corpse"


def after(t, uo, command, seen, by, what):
    """Sends `command` to `uo`'s client and waits until the log of `by` has what `seen` picks."""
    by.events.drain()
    uo.commands.send(command)
    t.wait_until(lambda: any(seen(event) for event in by.events.poll()), 5, what)


def told(text):
    return lambda event: text in event.text


def party(t, ann, bob):
    """Ann invites Bob, who accepts."""
    them = t.wait_until(lambda: next((m for m in ann.mobiles() if m.name == "Bob"), None), 20,
                        "Ann never saw Bob")
    after(t, ann, "partybox add", lambda event: event.kind == Event.TARGET_REQUEST, ann,
          "Ann was never asked whom to invite")
    after(t, ann, f"target {them.serial}", told("You are invited to join the party"), bob,
          "Bob was never invited")
    after(t, bob, "partybox accept", told("Bob has joined the party"), ann, "Bob never joined")


def loot(t, ann, answer, when):
    after(t, ann, "partybox loot", told(answer), ann,
          f"{when}, the shard did not answer /loot with {answer!r}")


def run(t):
    ann, bob = t.client("ann").uo, t.client("bob").uo
    party(t, ann, bob)
    loot(t, ann, MAY, "the first time")
    loot(t, ann, MAY_NOT, "the second time")
    loot(t, ann, MAY, "the third time")

    after(t, bob, "partybox quit", told("The last person has left the party"), ann,
          "the party never ended")
    party(t, ann, bob)
    loot(t, ann, MAY_NOT, "in the next party")
    loot(t, ann, MAY, "and once more")
    t.note("the shard followed each /loot, from one party to the next")

    ann.commands.send("relog")
    t.wait_until(lambda: not ann.in_game, 20, "Ann never logged out")
    t.wait_until(lambda: ann.in_game and ann.name == "Ann", 60, "Ann never came back")
    party(t, ann, bob)
    loot(t, ann, MAY, "after logging out")
    t.note("and both forgot the choice at the logout")
