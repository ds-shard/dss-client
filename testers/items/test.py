# SPDX-License-Identifier: AGPL-3.0-or-later
"""Pick up, drop and wear items, and check that the shard and a second client agree.

The mover drops the deed five tiles away, which the shard refuses: the deed comes back where it
lay, for the mover and for the watcher, and never shows up far away. Then the mover drops it on
its own tile, which lands, and the watcher sees it there. Last, the mover puts on the cap lying
next to it (the client picks the layer from its tile data, as the paperdoll does), and the
watcher sees it leave the ground. After the run, the saved world has the deed on the mover's tile
and the cap worn on the helm layer.
"""

DEED = 0x14EF
CAP = 0x1715
FAR = 5  # tiles; the shard's reach is 2


def on_ground(client, graphic):
    """The item with this graphic that the client sees on the ground, or None."""
    return next((i for i in client.uo.items(within=10) if i.graphic == graphic), None)


def at(client, serial, x, y) -> bool:
    """The client sees the item on the ground at (x, y)."""
    return any(i.serial == serial and (i.x, i.y) == (x, y) for i in client.uo.items(within=10))


def run(t):
    mover, watcher = t.client("mover"), t.client("watcher")
    uo = mover.uo
    for client in (mover, watcher):
        t.wait_until(lambda c=client: c.uo.name, 10, f"{client.account}: no character named")

    deed = t.wait_until(lambda: on_ground(mover, DEED), 15,
                        "the mover never saw the deed on the ground as an item to take")
    cap = t.wait_until(lambda: on_ground(mover, CAP), 15,
                       "the mover never saw the cap on the ground as an item to take")
    t.wait_until(lambda: on_ground(watcher, DEED) and on_ground(watcher, CAP), 15,
                 "the watcher never saw both items")
    origin = (deed.x, deed.y)
    px, py, _ = uo.pos

    # Too far: the shard refuses the drop and the deed goes back where it lay.
    far = (px + FAR, py)
    uo.call(f"dropground {deed.serial} 1 {far[0]} {far[1]}")
    for client in (mover, watcher):
        t.wait_until(lambda c=client: at(c, deed.serial, *origin), 10,
                     f"{client.account} never saw the deed back at {origin} after the far drop")
        t.check(not at(client, deed.serial, *far),
                f"{client.account} sees the deed {FAR} tiles away, past the shard's reach")

    # Within reach: the drop lands, and the cursor was freed by the refusal before it.
    uo.call(f"dropground {deed.serial} 1 {px} {py}")
    for client in (mover, watcher):
        t.wait_until(lambda c=client: at(c, deed.serial, px, py), 10,
                     f"{client.account} never saw the deed land on the mover's tile")
    t.deed = (int(deed.serial, 16), (px, py))
    t.note(f"deed {deed.serial}: refused at {far}, landed at {(px, py)}")

    # Wear the cap: lifted from the ground, worn with 0x13 on the layer its tile data names.
    uo.call(f"equip {cap.serial}")
    worn = t.wait_until(lambda: next((i for i in uo.equipped if i.serial == cap.serial), None),
                        10, "the cap never showed up among the mover's worn items")
    t.wait_until(lambda: on_ground(watcher, CAP) is None, 10,
                 "the watcher still sees the cap on the ground after the mover put it on")
    t.cap = int(cap.serial, 16)
    t.note(f"cap {cap.serial} worn on {worn.layer}")


def check_saved(t, world):
    entities = world.entities()
    serial, (x, y) = t.deed
    pos = entities.get(serial, {}).get("Position")
    t.check(pos is not None and (pos["x"], pos["y"]) == (x, y),
            f"the deed was saved at {pos}, not on the mover's tile {(x, y)}")
    slot = entities.get(t.cap, {}).get("EquipSlot")
    t.check(slot == {"layer": "Helm"}, f"the cap was saved with {slot}, not worn on the helm")
