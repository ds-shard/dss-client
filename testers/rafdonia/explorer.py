# SPDX-License-Identifier: AGPL-3.0-or-later
"""What an explorer of Rafdonia does over and over, for the testers in this folder: walk to
somebody and talk, trade, fight, loot and go down a portal (RFC-0033). Every step is what a player
does in the client, and is over when the client shows what came of it."""

import re
import time

from testers.rafdonia.land import LEG

PLAZA_MAP, FLOOR1, FLOOR2 = 0, 1, 2  # floor N of the Labyrinth is facet N
STONE, GOLD, BANDAGE = 0x0F10, 0x0EED, 0x0E21
REACH = 1


class Explorer:
    def __init__(self, t, client):
        self.t, self.client, self.uo = t, client, client.uo
        self.middle = client.uo.xy  # of the plaza, where characters enter
        self.read = 0  # how much of the client's log was looked at
        t.wait_until(lambda: self.uo.name, 30, "the state file never named the character")
        t.check(self.uo.open_backpack(15), "the backpack never opened")

    # -- what it hears --------------------------------------------------------------------

    def look_back(self):
        """Forget what its client logged until now, so `hears` listens to what comes next."""
        self.read = len(self.client.log_text())

    def hears(self, pattern, timeout, what):
        """The first line that matches `pattern`, of those its client logs after the last one
        heard."""
        def found():
            text = self.client.log_text()
            while (end := text.find("\n", self.read)) >= 0:
                line, self.read = text[self.read:end], end + 1
                if m := re.search(pattern, line):
                    return m
            return None

        return self.t.wait_until(found, timeout, f"{what}: no line like {pattern!r}")

    # -- walking --------------------------------------------------------------------------

    def far(self, spot):
        return max(abs(self.uo.x - spot[0]), abs(self.uo.y - spot[1]))

    def run_to(self, spot, within=2, until=lambda: False):
        """Run to `spot`, in legs short enough for the land sent ahead. Whether it got there
        before `until` held or a portal or the floor's end took it to another map."""
        facet, tries = self.uo.map, 0
        while self.far(spot) > within:
            self.t.in_time(f"the way to {spot}")
            left = self.far(spot)
            part = min(1, LEG / left)
            goal = [round(at + (to - at) * part) for at, to in zip(self.uo.xy, spot)]
            walk = self.uo.goto(*goal)
            while not walk.over and not until() and self.uo.map == facet:
                self.t.in_time(f"the way to {spot}")
                time.sleep(0.05)
            if until() or self.uo.map != facet:
                self.halt()
                return False
            tries = tries + 1 if self.far(spot) >= left else 0
            self.t.check(tries < 6, f"no way to {spot} from {tuple(self.uo.pos)}: the last walk "
                         f"ended {walk.wait(timeout=1)!r}")
        return True

    def halt(self):
        self.uo.cancel_walk()
        self.t.wait_until(lambda: not self.uo.nav.active, 10, "a walk never ended")

    def go_down(self, portals, timeout=45):
        """Step onto the portals in turn until one of them leads to another map."""
        facet = self.uo.map

        def down():
            for x, y in portals:
                for goal in ((x, y + 2), (x, y)):
                    if self.uo.map == facet:
                        self.uo.gotoexact(*goal).wait(timeout=5)
                time.sleep(0.3)
                if self.uo.map != facet:
                    return True
            return False

        self.t.wait_until(down, timeout, f"no portal of {portals} ever led anywhere")
        self.halt()  # the walk's goal is on the other map

    # -- people ---------------------------------------------------------------------------

    def look_for(self, name):
        """The one called `name`, once in sight: who stands behind one is not on the client (dss
        RFC-0066), so it turns until it sees them."""
        def there():
            return next((m for m in self.uo.mobiles() if m.name.startswith(name)), None)

        def looks():
            for way in ("north", "east", "south", "west"):
                if who := there():
                    return who
                if self.uo.direction.lower() != way:
                    self.uo.call(f"walk {way}")  # turns, for it looks elsewhere
                    time.sleep(0.2)  # whom it sees now
            return there()

        return self.t.wait_until(looks, 20, f"{name} is not in sight")

    def go_to(self, name):
        """Walk up to the one called `name`, on the side of the plaza's middle: they stand two
        tiles apart, and only the nearest one answers."""
        who = self.look_for(name)
        before = (who.x, who.y + (1 if who.y < self.middle[1] else -1))
        if tuple(self.uo.xy) != before:
            self.uo.gotoexact(*before).wait(timeout=10)
            self.t.check(tuple(self.uo.xy) == before,
                         f"no way to {before}, before {who.name}; stopped at {self.uo.pos}")
        return who

    def ask(self, name, text, answer, timeout=8):
        """Say `text` by the one called `name`, and return the match of their `answer`."""
        self.go_to(name)
        self.look_back()
        self.uo.say(text)
        return self.hears(rf"{name}[^:]*: .*{answer}", timeout, f"{name}, asked {text!r}")

    # -- things ---------------------------------------------------------------------------

    def carried(self, graphic):
        """Units of `graphic` in the pack."""
        return sum(i.amount for i in self.uo.backpack if i.graphic == graphic)

    def shop(self, name):
        """The wares of the vendor called `name`, as the client lists them: {ware: (serial,
        price)}."""
        self.go_to(name)
        self.look_back()
        self.uo.say("buy")

        def wares():
            lines = (re.match(r"(0x\w+)\s+(\d+)gp\s+x\d+\s+(.+)", line.strip())
                     for line in self.uo.call("shop"))
            return {m[3]: (m[1], int(m[2])) for m in lines if m}

        self.hears(r"\[SHOP\]", 8, f"{name}'s shop")
        return self.t.wait_until(wares, 5, f"{name}'s shop shows no wares")

    def buy(self, name, order):
        """Buy `order`, {ware: units}, from the vendor called `name`; the gold it cost."""
        wares, before = self.shop(name), self.carried(GOLD)
        missing = set(order) - set(wares)
        self.t.check(not missing, f"{name} does not sell {missing}, but {sorted(wares)}")
        cost = sum(wares[ware][1] * units for ware, units in order.items())
        self.t.check(cost <= before, f"{order} costs {cost} gold of {before}")
        self.uo.call("buy " + " ".join(f"{wares[w][0]} {units}" for w, units in order.items()))
        self.t.wait_until(lambda: self.carried(GOLD) == before - cost, 8,
                          f"{before} gold did not go down by {cost} for {order}")
        return cost

    def wear(self, graphics, layer):
        """Put on the thing in the pack with one of `graphics`; it must show up on `layer`."""
        def inside():
            return next((i for i in self.uo.backpack if i.graphic in graphics), None)

        thing = self.t.wait_until(inside, 5, f"none of {[hex(g) for g in graphics]} in the pack")
        self.uo.call(f"equip {thing.serial}")
        worn = self.t.wait_until(
            lambda: next((i for i in self.uo.equipped if i.serial == thing.serial), None), 8,
            f"{thing.name or hex(thing.graphic)} never showed up among what is worn")
        self.t.check(worn.layer == layer, f"{thing} is worn on {worn.layer}, not {layer}")

    # -- fights ---------------------------------------------------------------------------

    def foe(self, serial):
        return next((m for m in self.uo.mobiles() if m.serial == serial), None)

    def corpses(self):
        return {c.serial: c for c in self.uo.containers(within=20) if c.is_corpse}

    def slay(self, foe, timeout=90, meanwhile=lambda: None):
        """Fight `foe` until it is gone from sight; the corpse it left, or None when somebody
        else's blow, a knockout or the end of the floor ended the fight."""
        before, facet = set(self.corpses()), self.uo.map
        self.uo.war(True)
        self.uo.attack(foe)
        end = time.monotonic() + timeout
        struck = time.monotonic()
        while (there := self.foe(foe.serial)) and self.uo.map == facet:
            self.t.check(time.monotonic() < end, f"the fight with {foe.name} took {timeout} s")
            meanwhile()
            if there.distance > REACH and not self.uo.nav.active:
                self.uo.goto(there.x, there.y)
            if time.monotonic() - struck > 3:
                self.uo.attack(foe)
                struck = time.monotonic()
            time.sleep(0.1)
        deadline = time.monotonic() + 2
        while time.monotonic() < deadline:
            left = [c for serial, c in self.corpses().items() if serial not in before]
            if left:
                return min(left, key=lambda c: c.distance)
            time.sleep(0.1)
        return None

    def loot(self, corpse, graphic=STONE):
        """Open `corpse` and put all it holds in the pack; the units of `graphic` among it."""
        self.halt()  # the last steps of the fight may lead away from it
        self.run_to((corpse.x, corpse.y), within=1)
        before = self.carried(graphic)
        self.look_back()
        self.uo.use(corpse)
        self.hears(rf"\[CONTAINER\] Opened {corpse.serial}", 5, f"{corpse.name}")
        time.sleep(0.2)  # its contents come in the next packet
        inside = self.t.wait_until(lambda: self.uo.container(corpse), 5,
                                   f"{corpse.name} is empty")

        def units():
            return sum(i.amount for i in self.uo.backpack)

        for item in inside:
            want = units() + item.amount
            self.uo.get_item(item)
            self.t.wait_until(lambda: units() >= want, 5,
                              f"{item.amount} {item.name} never got into the pack")
        return self.carried(graphic) - before
