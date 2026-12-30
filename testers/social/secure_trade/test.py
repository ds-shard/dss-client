# SPDX-License-Identifier: AGPL-3.0-or-later
"""Secure trade between two players: cancel leaves ownership unchanged, dual accept transfers it (#37).

Ann picks up a deed lying on the plaza, drops it onto Bob to open a secure trade, cancels once
(verifying the deed stays with Ann), then opens the trade again and both accept (verifying the deed
moves to Bob and is saved with Bob).
"""

DEED = 0x14EF


def in_pack(client, serial: str) -> bool:
    return any(i.serial == serial for i in client.uo.backpack)


def has_trade(client) -> bool:
    return any(line.startswith("[TRADE]") for line in client.uo.call("trades"))


def run(t):
    ann, bob = t.client("ann"), t.client("bob")
    for client in (ann, bob):
        t.wait_until(lambda c=client: c.uo.name, 10, f"{client.account}: no character named")
        # The client lists what is in a backpack only once it was opened.
        t.check(client.uo.open_backpack(15), f"{client.account}: the backpack never opened")

    bob_mob = t.wait_until(lambda: next((m for m in ann.uo.mobiles() if m.name == "Bob"), None),
                          20, "Ann never saw Bob")
    deed = t.wait_until(lambda: next((i for i in ann.uo.items(within=10) if i.graphic == DEED), None),
                        15, "Ann never saw the trade deed")

    ann.uo.call(f"get {deed.serial}")
    t.wait_until(lambda: in_pack(ann, deed.serial), 10, "deed never entered Ann's backpack")

    # First trade: cancel keeps the deed with Ann.
    ann.uo.call(f"drop {deed.serial} {bob_mob.serial}")
    t.wait_until(lambda: has_trade(ann) and has_trade(bob), 10,
                 "secure trade window never opened for both players")
    ann.uo.call("canceltrade")
    t.wait_until(lambda: not has_trade(ann) and not has_trade(bob), 10,
                 "secure trade never closed after cancel")
    t.wait_until(lambda: in_pack(ann, deed.serial), 10,
                 "deed did not remain in Ann's backpack after cancel")
    t.note("cancelled trade kept the deed with Ann")

    # Second trade: dual accept transfers the deed to Bob.
    ann.uo.call(f"drop {deed.serial} {bob_mob.serial}")
    t.wait_until(lambda: has_trade(ann) and has_trade(bob), 10,
                 "second secure trade window never opened for both players")
    ann.uo.call("accepttrade")
    bob.uo.call("accepttrade")
    t.wait_until(lambda: not has_trade(ann) and not has_trade(bob), 10,
                 "secure trade never closed after dual accept")
    t.wait_until(lambda: in_pack(bob, deed.serial), 10,
                 "deed never arrived in Bob's backpack after accept")
    t.check(not in_pack(ann, deed.serial), "deed stayed in Ann's backpack after accept")

    t.deed = int(deed.serial, 16)
    t.bob_serial = int(bob_mob.serial, 16)
    t.note(f"completed trade moved deed {deed.serial} to Bob")


def check_saved(t, world):
    pack = world.related(t.deed, "ContainedIn")
    t.check(pack is not None, f"deed {hex(t.deed)} is in no container after the trade")
    t.check(world.related(pack, "EquippedBy") == t.bob_serial,
            f"deed {hex(t.deed)} is in {hex(pack)}, which is not Bob's backpack")
