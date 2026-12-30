# SPDX-License-Identifier: AGPL-3.0-or-later
"""Client data made of nothing of EA's, for running testers where nobody has the game's files.

    python3 -m testers.stand_in DIR      # make it, then pass --uo-directory DIR
    python3 -m testers --stand-in        # or let the runner make it for its run

What a tester checks is what the shard and the client agree on: where one can walk, what lies
where, who stands there and what was said. For that the files only have to say, of each tile the
shard uses, what the real ones say of it (in the way or not, how high, worn on which layer, piled
or not). So this writes them with those facts, taken from what dss's own sources say of the
tiles they paint and hand out, and with plain diamonds and boxes for art. The stock maps are open
sea with a boulder in every block, so a client that still shows any of them is caught.

A client with a window shows its own windows on it too, all plain plates and blank letters. It has
no pictures of the game: how anything looks is for a client on a real install to show.
"""

from __future__ import annotations

import argparse
import struct
from pathlib import Path
from typing import Dict, Iterable, Iterator, List, NamedTuple, Tuple

# Tile flags (`TileFlags` of dss's uo-data, `TileFlag` of the client).
WEAPON, WALL, IMPASSABLE, WET, SURFACE = 0x02, 0x10, 0x40, 0x80, 0x200
STACKS, CONTAINER, WORN, LIGHT = 0x800, 0x20_0000, 0x40_0000, 0x80_0000
ARMOR = 0x800_0000

ONE_HAND, TWO_HANDS, SHOES, PANTS, SHIRT, HELM, GLOVES = 1, 2, 3, 4, 5, 6, 7
NECK, HAIR, TORSO, BEARD, ARMS, BACKPACK, OUTER_LEGS = 10, 11, 13, 16, 19, 21, 23

LAND_TILES, STATIC_TILES = 0x4000, 0x4000
SEA = 0x00A8  # land of the stock maps
STOCK_STATIC = 0x1363  # the boulder in each of their blocks
# Width and height in tiles of the facets the client knows (`MapLoader.MapsDefaultSize`).
FACETS = ((7168, 4096), (7168, 4096), (2304, 1600))

PLATE, WINDOW = 24, 256  # sides of the two gumps there are, in pixels
# Gumps that are a whole window: a corpse, containers, the paperdolls, the status bar, shops.
WINDOWS = (0x0009, *range(0x003C, 0x0052), *range(0x07D0, 0x07D4), 0x0802, *range(0x0870, 0x0874),
           0x2A6C)


class Tile(NamedTuple):
    flags: int = 0
    height: int = 0
    name: str = ""
    layer: int = 0


def tiles(ids: Iterable[int], *tile) -> Dict[int, Tile]:
    return {i: Tile(*tile) for i in ids}


# Land nobody walks on: the sea, what is not dug (void), the rock of the second floor.
LAND: Dict[int, Tile] = {
    **tiles((0x0002,), IMPASSABLE, 0, "void"),
    **tiles(range(0x00A8, 0x00AC), IMPASSABLE | WET, 0, "water"),
    **tiles(range(0x00DC, 0x00E0), IMPASSABLE, 0, "rock"),
}


def worn(name: str, layer: int, *ids: int, flags: int = 0) -> Dict[int, Tile]:
    return tiles(ids, WORN | flags, 1, name, layer)


STATICS: Dict[int, Tile] = {
    # What the land is made of (`palette.rs` of uo-data's rafdonia and dungeon, `open.rs`).
    **tiles(range(0x0080, 0x0083), IMPASSABLE | WALL, 22, "stone wall"),
    **tiles(range(0x0277, 0x027B), IMPASSABLE | WALL, 4, "ruined wall"),
    **tiles(range(0x04A9, 0x04AD), SURFACE, 0, "wooden planks"),
    **tiles(range(0x0CCA, 0x0CCE), IMPASSABLE, 20, "tree"),
    **tiles(range(0x0D25, 0x0D29), IMPASSABLE, 10, "cactus"),
    **tiles(range(0x1165, 0x1185), IMPASSABLE, 6, "gravestone"),
    **tiles(range(0x1363, 0x136E), IMPASSABLE, 3, "rock"),
    **tiles(range(0x1771, 0x177D), IMPASSABLE, 3, "rock"),
    **tiles((0x18DF, 0x18E1, 0x18E5, 0x18E9), 0, 1, "herb"),
    # What stands on the plaza and the floors.
    **tiles((0x0F6C, 0x0DDA), LIGHT, 20, "moongate"),
    **tiles((0x0FAF, 0x0FB0), IMPASSABLE, 7, "anvil"),
    **tiles((0x0FB1,), IMPASSABLE | LIGHT, 8, "forge"),
    # Containers.
    **tiles((0x2006,), CONTAINER, 0, "corpse"),
    **tiles((0x0E75,), CONTAINER | WORN, 2, "backpack", BACKPACK),
    **tiles((0x0E76,), CONTAINER, 2, "bag"),
    **tiles((0x0E7C, 0x0E7D, 0x09AB, 0x1E5E), CONTAINER, 4, "box"),
    # Piles.
    **tiles((0x0EED, 0x0EEE, 0x0EEF), STACKS, 0, "gold coin"),
    **tiles((0x0F10,), STACKS, 0, "magic stone"),
    **tiles((0x0E21,), STACKS, 0, "clean bandage"),
    **tiles((0x0F7E,), STACKS, 0, "bone"),
    **tiles((0x19B7, 0x19B8, 0x19B9, 0x19BA), STACKS, 1, "ore"),
    **tiles((0x1BF2, 0x1BEF, 0x1BF5), STACKS, 1, "ingot"),
    **tiles((0x1BDD, 0x1BE0), STACKS, 1, "log"),
    **tiles((0x0F06, 0x0F07, 0x0F09, 0x0F0B, 0x0F0C, 0x0F0E), 0, 1, "bottle"),
    **tiles((0x103B, 0x09B7), STACKS, 1, "food"),
    # Loose things.
    **tiles((0x14EF, 0x14F0), 0, 1, "deed"),
    **tiles((0x1F1C,), 0, 1, "essence"),
    **tiles((0x0E9B, 0x1034, 0x13E3, 0x0FBB, 0x0FBC, 0x0FB4, 0x0FB5), 0, 1, "tool"),
    # Clothes, hair and beards.
    **worn("shirt", SHIRT, 0x1517, 0x1518, 0x1EFD, 0x1EFE),
    **worn("pants", PANTS, 0x1539, 0x153A, 0x152E, 0x152F),
    **worn("skirt", OUTER_LEGS, 0x1516, 0x1531, 0x1537, 0x1538),
    **worn("shoes", SHOES, 0x170B, 0x170C, 0x170D, 0x170E, 0x170F, 0x1710, 0x1711, 0x1712),
    **worn("cap", HELM, 0x1715, 0x1713, 0x1714, 0x1716, 0x1717, 0x1718),
    **worn("hair", HAIR, 0x203B, 0x203C, 0x203D, *range(0x2044, 0x204B)),
    **worn("beard", BEARD, 0x203E, 0x203F, 0x2040, 0x2041, 0x204B, 0x204C, 0x204D),
    # Armor.
    **worn("ringmail gloves", GLOVES, 0x13EB, 0x13F2, flags=ARMOR),
    **worn("ringmail tunic", TORSO, 0x13EC, 0x13ED, flags=ARMOR),
    **worn("ringmail sleeves", ARMS, 0x13EE, 0x13EF, flags=ARMOR),
    **worn("ringmail leggings", PANTS, 0x13F0, 0x13F1, flags=ARMOR),
    **worn("chainmail coif", HELM, 0x13BB, 0x13C0, flags=ARMOR),
    **worn("chainmail leggings", PANTS, 0x13BE, 0x13C3, flags=ARMOR),
    **worn("chainmail tunic", TORSO, 0x13BF, 0x13C4, flags=ARMOR),
    **worn("helmet", HELM, 0x1408, 0x1409, 0x140A, 0x140B, 0x140C, 0x140D, 0x140E, 0x140F,
           0x1412, 0x1419, flags=ARMOR),
    **worn("platemail gorget", NECK, 0x1413, flags=ARMOR),
    **worn("platemail arms", ARMS, 0x1410, 0x1417, flags=ARMOR),
    **worn("platemail gloves", GLOVES, 0x1414, 0x1418, flags=ARMOR),
    **worn("platemail legs", PANTS, 0x1411, 0x141A, flags=ARMOR),
    **worn("platemail tunic", TORSO, 0x1415, 0x1416, flags=ARMOR),
    # Weapons (`weapons.rs`).
    **worn("dagger", ONE_HAND, 0x0F51, 0x0F52, flags=WEAPON),
    **worn("mace", ONE_HAND, 0x0F5C, 0x0F5D, flags=WEAPON),
    **worn("longsword", ONE_HAND, 0x0F5E, 0x0F5F, 0x0F60, 0x0F61, flags=WEAPON),
    **worn("club", ONE_HAND, 0x13B3, 0x13B4, flags=WEAPON),
    **worn("viking sword", ONE_HAND, 0x13B9, 0x13BA, flags=WEAPON),
    **worn("katana", ONE_HAND, 0x13FE, 0x13FF, flags=WEAPON),
    **worn("kryss", ONE_HAND, 0x1400, 0x1401, flags=WEAPON),
    **worn("quarter staff", TWO_HANDS, 0x0E89, 0x0E8A, flags=WEAPON),
    **worn("pickaxe", ONE_HAND, 0x0E85, 0x0E86, flags=WEAPON),
    **worn("axe", TWO_HANDS, *range(0x0F43, 0x0F4F), flags=WEAPON),
    **worn("spear", TWO_HANDS, 0x0F62, 0x0F63, flags=WEAPON),
    **worn("war hammer", TWO_HANDS, 0x1438, 0x1439, flags=WEAPON),
}

SKILLS = (
    "Alchemy", "Anatomy", "Animal Lore", "Item Identification", "Arms Lore", "Parrying",
    "Begging", "Blacksmithy", "Bowcraft", "Peacemaking", "Camping", "Carpentry", "Cartography",
    "Cooking", "Detecting Hidden", "Discordance", "Evaluating Intelligence", "Healing", "Fishing",
    "Forensic Evaluation", "Herding", "Hiding", "Provocation", "Inscription", "Lockpicking",
    "Magery", "Resisting Spells", "Tactics", "Snooping", "Musicianship", "Poisoning", "Archery",
    "Spirit Speak", "Stealing", "Tailoring", "Animal Taming", "Taste Identification", "Tinkering",
    "Tracking", "Veterinary", "Swordsmanship", "Mace Fighting", "Fencing", "Wrestling",
    "Lumberjacking", "Mining", "Meditation", "Stealth", "Remove Trap", "Necromancy", "Focus",
    "Chivalry", "Bushido", "Ninjitsu", "Spellweaving", "Mysticism", "Imbuing", "Throwing",
)  # fmt: skip


def color(tile_id: int) -> int:
    """A 15-bit color of the tile's own, never the transparent 0, so neighbours tell apart."""
    mixed = (tile_id * 0x9E37 + 0x1234) & 0xFFFF
    return 0x4210 | (mixed & 0x3DEF)


def tiledata() -> bytes:
    """`tiledata.mul` as clients from 7.0.9.0 on have it: 32 tiles after each 4-byte header."""
    out = bytearray()
    for i in range(LAND_TILES):
        if i % 32 == 0:
            out += bytes(4)
        tile = LAND.get(i, Tile(name="ground"))
        out += struct.pack("<QH20s", tile.flags, 0, tile.name.encode())
    for i in range(STATIC_TILES):
        if i % 32 == 0:
            out += bytes(4)
        tile = STATICS.get(i, Tile())
        out += struct.pack("<QBBiHHHB20s", tile.flags, 1, tile.layer, 0, 0, 0, 0, tile.height,
                           tile.name.encode())
    return bytes(out)


def land_art(tile_id: int) -> bytes:
    """The 1,012 pixels of a land tile's diamond."""
    return struct.pack("<H", color(tile_id)) * 1012


def static_art(tile_id: int, tile: Tile) -> bytes:
    """A plain box as tall as the tile, in the run-length form of static art."""
    wide, high = (30, 12 + 4 * tile.height) if tile.height else (16, 10)
    row = struct.pack("<HH", 0, wide) + struct.pack("<H", color(tile_id)) * wide + bytes(4)
    starts = b"".join(struct.pack("<H", y * (len(row) // 2)) for y in range(high))
    return struct.pack("<IHH", 0, wide, high) + starts + row * high


def write_indexed(folder: Path, data: str, index: str, count: int,
                  entries: Iterator[Tuple[int, bytes]]) -> None:
    """A `.mul` and the index that says where each of `count` numbers lies in it, or that none
    does. `entries` come in ascending order."""
    rows = [struct.pack("<IIi", 0xFFFFFFFF, 0xFFFFFFFF, 0)] * count
    with open(folder / data, "wb") as out:
        for number, blob in entries:
            rows[number] = struct.pack("<IIi", out.tell(), len(blob), 0)
            out.write(blob)
        if out.tell() == 0:
            out.write(bytes(16))  # an empty file cannot be mapped into memory
    (folder / index).write_bytes(b"".join(rows))


def art_entries() -> Iterator[Tuple[int, bytes]]:
    for i in range(LAND_TILES):
        if i < 0x0400 or i in LAND:
            yield i, land_art(i)
    for i, tile in sorted(STATICS.items()):
        yield LAND_TILES + i, static_art(i, tile)


def plate(side: int) -> bytes:
    """A plain square with a rim, in the run-length form of gump art."""
    rim, inside = 0x6318, 0x2D6B
    ends = struct.pack("<HH", rim, side)
    middle = struct.pack("<HHHHHH", rim, 1, inside, side - 2, rim, 1)
    rows = [ends] + [middle] * (side - 2) + [ends]
    starts, at = b"", side  # counted in words of four bytes from the start of this table
    for row in rows:
        starts, at = starts + struct.pack("<I", at), at + len(row) // 4
    return starts + b"".join(rows)


def write_gumps(folder: Path) -> None:
    """Every number of `gumpart.mul` is a plate. A client with a window tiles backgrounds, rims and
    the middle of a shop with them, and never ends on one that has no size."""
    small, large = plate(PLATE), plate(WINDOW)
    (folder / "gumpart.mul").write_bytes(small + large)
    index = bytearray(struct.pack("<IIi", 0, len(small), PLATE << 16 | PLATE) * 0x10000)
    for number in WINDOWS:
        index[number * 12:number * 12 + 12] = struct.pack(
            "<IIi", len(small), len(large), WINDOW << 16 | WINDOW)
    (folder / "gumpidx.mul").write_bytes(index)


def write_map(folder: Path, facet: int, width: int, height: int) -> None:
    """A facet of open sea with one boulder in the corner of every block."""
    blocks = (width // 8) * (height // 8)
    block = bytes(4) + struct.pack("<Hb", SEA, 0) * 64
    with open(folder / f"map{facet}.mul", "wb") as out:
        column = block * (height // 8)
        for _ in range(width // 8):
            out.write(column)
    (folder / f"statics{facet}.mul").write_bytes(
        struct.pack("<HBBbH", STOCK_STATIC, 0, 0, 0, 0) * blocks)
    (folder / f"staidx{facet}.mul").write_bytes(
        b"".join(struct.pack("<IIi", i * 7, 7, 0) for i in range(blocks)))


def fonts() -> bytes:
    """`fonts.mul`: ten fonts of blank letters, wide enough that a line of text has a width."""
    letter = struct.pack("<BBB", 6, 10, 0) + bytes(6 * 10 * 2)
    return (bytes(1) + letter * 224) * 10


def cliloc() -> bytes:
    """`Cliloc.enu` with a single line; the client says which number it misses for the rest."""
    text = b"Welcome"
    return struct.pack("<iH", 2, 1) + struct.pack("<iBH", 500000, 0, len(text)) + text


def make(folder: Path, maps: bool = True) -> Path:
    """Write the files into `folder`, a new or empty one, and return it. Without `maps` it is an
    install that has none."""
    folder = Path(folder)
    folder.mkdir(parents=True, exist_ok=True)
    if any(folder.iterdir()):
        raise ValueError(f"{folder} is not empty: the stand-in data goes in a folder of its own")
    (folder / "tiledata.mul").write_bytes(tiledata())
    grey = b"".join(struct.pack("<H", c << 10 | c << 5 | c) for c in range(32))
    hue = grey + bytes(4) + bytes(20)
    (folder / "hues.mul").write_bytes((bytes(4) + hue * 8) * 375)
    (folder / "radarcol.mul").write_bytes(
        b"".join(struct.pack("<H", color(i)) for i in range(0x8000)))
    write_indexed(folder, "art.mul", "artidx.mul", LAND_TILES + STATIC_TILES, art_entries())
    none: List[Tuple[int, bytes]] = []
    for data, index, count in (
        ("texmaps.mul", "texidx.mul", 0x4000), ("multi.mul", "multi.idx", 0x2200),
        ("anim.mul", "anim.idx", 0x10000),
        ("light.mul", "lightidx.mul", 100), ("sound.mul", "soundidx.mul", 0x1000),
    ):  # fmt: skip
        write_indexed(folder, data, index, count, iter(none))
    write_gumps(folder)
    write_indexed(folder, "skills.mul", "skills.idx", 256,
                  ((i, b"\0" + name.encode() + b"\0") for i, name in enumerate(SKILLS)))
    (folder / "fonts.mul").write_bytes(fonts())
    (folder / "Cliloc.enu").write_bytes(cliloc())
    for facet, (width, height) in enumerate(FACETS if maps else ()):
        write_map(folder, facet, width, height)
    return folder


def main() -> None:
    ap = argparse.ArgumentParser(prog="python3 -m testers.stand_in",
                                 description="Make client data to run testers on where there is "
                                 "no install of the game.")
    ap.add_argument("folder", type=Path, help="a new or empty folder")
    ap.add_argument("--no-maps", action="store_true", help="leave the map files out")
    args = ap.parse_args()
    print(make(args.folder, maps=not args.no_maps))


if __name__ == "__main__":
    main()
