# SPDX-License-Identifier: AGPL-3.0-or-later
"""What the plaza is for between two expeditions (RFC-0033 §2.2, §3.1, §6).

The ten who keep a post there stand at it, and each answers "help" with what they do. Then the
explorer takes the magic stones of two corpses to the broker, puts part of the gold in the bank,
and buys armor, a sword and bandages with the rest, and wears them. After each step the client
must show what the shard made of it, to the coin, and the shard must save the same.
"""

from testers.rafdonia.explorer import BANDAGE, GOLD, STONE, Explorer

# Who keeps a post and where from the middle of the plaza, in the order in which they are asked:
# once round it. By first name, and by numbers in what they say: the shard's words change language.
RESIDENTS = {
    "Odo": (0, -4),  # the Crown's collector
    "Ilda": (-2, -4),  # the priest
    "Hugo": (-4, -4),  # the stablemaster
    "Petra": (-6, 5),  # the armorer
    "Livia": (-2, 4),  # the exchange broker
    "Goran": (0, 6),  # the weaponsmith
    "Nadia": (6, 5),  # the apothecary
    "Ruy": (2, 4),  # the banker
    "Brom": (4, -4),  # the blacksmith
    "Tobias": (2, -4),  # the innkeeper
}
A_WORD_TO_SAY = r"[\"“'‘]\w+"
RATE = 20  # gold for a stone of a corpse (RFC-0033 §3.1)
SAVINGS = 100
COIF, TUNIC, KATANA = (0x13BB, 0x13C0), (0x13EC, 0x13ED), (0x13FE, 0x13FF)


def meet_everybody(t, me, middle):
    """Everybody is at their post, and says what they do when asked."""
    uo = me.uo
    for name, (dx, dy) in RESIDENTS.items():
        who = t.wait_until(
            lambda n=name: next((m for m in uo.mobiles() if m.name.startswith(n)), None), 10,
            f"{name} is not on the plaza")
        post = (middle[0] + dx, middle[1] + dy)
        t.check((who.x, who.y) == post, f"{name} stands at {who.pos}, not at {post}")
    for name in RESIDENTS:
        me.ask(name, "help", A_WORD_TO_SAY)
    t.note(f"{len(RESIDENTS)} people at their posts, and each said what to ask them for")


def run(t):
    me = Explorer(t, t.client())
    uo = me.uo
    middle = uo.xy
    meet_everybody(t, me, middle)

    # Two corpses' stones.
    for n in (1, 2):
        rabbit = t.wait_until(lambda: uo.nearest(named="rabbit"), 10, "no rabbit by the plaza")
        corpse = me.slay(rabbit)
        t.check(corpse, "the rabbit left no corpse")
        t.check(me.loot(corpse) == 20, "the corpse did not hold the 20 stones of its rule")
    uo.war(False)
    stones = me.carried(STONE)
    t.check(stones == 40, f"{stones} stones in the pack after two corpses of 20")

    # Stones into gold.
    me.ask("Livia", "exchange", rf"\b{stones}\b.*\b{stones * RATE}\b")
    t.wait_until(lambda: (me.carried(STONE), me.carried(GOLD)) == (0, stones * RATE), 5,
                 "the pack does not hold the broker's gold in place of the stones")
    t.wait_until(lambda: uo.gold == stones * RATE, 5, "the status bar does not count the gold")

    # Some of it into the bank.
    me.ask("Ruy", "balance", r"\b0\b")
    me.uo.say("bank")
    box = me.hears(r"\[CONTAINER\] Opened (0x\w+)", 8, "the bank box")[1]
    coins = next(i for i in uo.backpack if i.graphic == GOLD)
    uo.drop(coins, box, SAVINGS)
    t.wait_until(lambda: [i.amount for i in uo.container(box)] == [SAVINGS], 8,
                 f"the bank box does not show the {SAVINGS} gold put in")
    me.ask("Ruy", "balance", rf"\b{SAVINGS}\b")
    left = stones * RATE - SAVINGS
    t.check(me.carried(GOLD) == left, f"{me.carried(GOLD)} gold in the pack, not {left}")

    # The rest into gear, worn.
    before = uo.state["physicalResistance"]
    spent = me.buy("Petra", {"chainmail coif": 1, "ringmail tunic": 1})
    me.wear(COIF, "Helmet")
    me.wear(TUNIC, "Torso")
    t.wait_until(lambda: uo.state["physicalResistance"] > before, 5,
                 "the status bar shows no more armor than without any")
    spent += me.buy("Goran", {"katana": 1})
    me.wear(KATANA, "OneHanded")
    spent += me.buy("Nadia", {"clean bandage": 10})
    t.wait_until(lambda: me.carried(BANDAGE) == 10, 5, "the ten bandages are not in the pack")
    t.check(me.carried(GOLD) == left - spent, f"{me.carried(GOLD)} gold after spending {spent}")
    t.note(f"{stones} stones, {stones * RATE} gold, {SAVINGS} in the bank, {spent} on gear")
    t.left = left - spent


def check_saved(t, world):
    entities = world.entities()
    worn = {e["EquipSlot"]["layer"] for e in entities.values() if "EquipSlot" in e}
    t.check({"Helm", "InnerTorso", "OneHanded"} <= worn, f"the shard saved only {worn} as worn")
