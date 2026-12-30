# SPDX-License-Identifier: AGPL-3.0-or-later
"""Tests for the client data made for testers. They read the files as the client and the shard do:
by the layouts of the game's own."""

import struct
import tempfile
import unittest
from pathlib import Path

from testers import __main__ as command
from testers.stand_in import (CONTAINER, FACETS, IMPASSABLE, LAND_TILES, SEA, STATICS, STOCK_STATIC,
                              WET, WINDOW, WINDOWS, make)


class StandInTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        cls.folder = make(Path(cls.temp.name) / "data")

    def read(self, name, at, form):
        with open(self.folder / name, "rb") as data:
            data.seek(at)
            return struct.unpack(form, data.read(struct.calcsize(form)))

    def static_tile(self, tile):
        land = LAND_TILES // 32 * (4 + 32 * 30)
        at = land + (tile // 32 + 1) * 4 + tile * 41
        flags, _, layer, _, _, _, _, height, name = self.read(
            "tiledata.mul", at, "<QBBiHHHB20s")
        return flags, layer, height, name.rstrip(b"\0").decode()

    def test_tiledata_says_of_each_tile_what_the_table_does(self):
        self.assertTrue(self.read("tiledata.mul", 4 + SEA // 32 * 964 + SEA % 32 * 30, "<Q")[0]
                        & (IMPASSABLE | WET))
        for number, tile in STATICS.items():
            self.assertEqual(self.static_tile(number),
                             (tile.flags, tile.layer, tile.height, tile.name), hex(number))
        self.assertTrue(self.static_tile(0x0E75)[0] & CONTAINER, "a backpack holds things")

    def test_every_block_of_the_stock_maps_is_sea_with_a_boulder(self):
        for facet, (width, height) in enumerate(FACETS):
            blocks = width // 8 * (height // 8)
            self.assertEqual((self.folder / f"map{facet}.mul").stat().st_size, blocks * 196)
            for block in (0, blocks // 2, blocks - 1):
                self.assertEqual(self.read(f"map{facet}.mul", block * 196 + 4, "<Hb"), (SEA, 0))
                at, size, _ = self.read(f"staidx{facet}.mul", block * 12, "<IIi")
                self.assertEqual((at, size), (block * 7, 7))
                self.assertEqual(self.read(f"statics{facet}.mul", at, "<H"), (STOCK_STATIC,))

    def test_every_gump_has_a_size(self):
        for number in (0, 0xFFFF, *WINDOWS):
            at, size, sides = self.read("gumpidx.mul", number * 12, "<IIi")
            side = sides >> 16
            self.assertEqual(sides, side << 16 | side)
            self.assertEqual(side == WINDOW, number in WINDOWS)
            # Its last row, by the table in front of the pixels, ends where the gump does.
            last, = self.read("gumpart.mul", at + (side - 1) * 4, "<I")
            self.assertEqual(self.read("gumpart.mul", at + last * 4, "<HH")[1], side)
            self.assertEqual(last * 4 + 4, size)

    def test_it_never_writes_among_other_files(self):
        with self.assertRaises(ValueError):
            make(self.folder)

    def test_an_install_can_have_no_maps(self):
        with tempfile.TemporaryDirectory() as temp:
            names = {path.name for path in make(Path(temp) / "data", maps=False).iterdir()}
        whole = {path.name for path in self.folder.iterdir()}
        self.assertEqual({name.rstrip("012.mul") for name in whole - names},
                         {"map", "staidx", "statics"})
        self.assertEqual(command.main(["--no-maps", "walk"]), 2)

    def test_the_runner_takes_one_source_of_client_data(self):
        self.assertEqual(command.main(["--stand-in", "--uo-directory", "/x", "walk"]), 2)


if __name__ == "__main__":
    unittest.main()
