# SPDX-License-Identifier: AGPL-3.0-or-later
"""Tests for the tester runner. The end-to-end ones boot a real uo-server (found as the runner
finds it) and play fake clients that never connect, so they need no client data; they are
skipped when no uo-server is built."""

import tempfile
import unittest
from pathlib import Path

from testers.runner import RunOptions, discover, map_override, run_tester, select
from testers.shard import ShardError, TestShard, server_command

SPAWN = (1495, 1629, 10)


class FakeUo:
    def __init__(self, name):
        self.name = name
        self.max_hp = 100
        self.pos = SPAWN


class FakeClient:
    """Stands in for a headless client: 'in the world' at the spawn point at once."""

    def __init__(self, workdir, account, password, *, shard, uo_directory, window):
        self.account = account
        self.shard = shard
        characters = {"sample1": "Sample One"}
        self.uo = FakeUo(characters.get(account, account))
        self.started = self.stopped = False

    def start(self):
        self.started = True

    def wait_in_world(self, timeout, refused=None):
        assert self.started

    def stop(self):
        self.stopped = True


def server_or_skip():
    try:
        return server_command()
    except ShardError as err:
        raise unittest.SkipTest(str(err))


class SelectTest(unittest.TestCase):
    def test_examples_run_only_when_asked_for(self):
        testers = discover()
        names = {t.name for t in testers}
        self.assertTrue({"sample", "sample-broken"} <= names)
        self.assertNotIn("sample", {t.name for t in select(testers, [], [])})
        self.assertEqual([t.name for t in select(testers, ["sample"], [])], ["sample"])
        self.assertEqual({t.name for t in select(testers, [], ["example"])},
                         {"sample", "sample-broken"})
        with self.assertRaises(ValueError):
            select(testers, ["nope"], [])


class CoreTest(unittest.TestCase):
    def test_the_core_set_is_login_walk_and_speak(self):
        core = select(discover(), [], ["core"])
        self.assertEqual([t.name for t in core], ["login", "speak", "walk"])
        for tester in core:
            self.assertTrue(callable(tester.module.run), tester.name)

    def test_the_walk_tester_reads_a_tile(self):
        walk = next(t for t in discover() if t.name == "walk").module

        class Uo:
            def call(self, line):
                return [
                    "Tile (1, 2):",
                    "  land   0x0003 z=10   None",
                    "  static 0x0758 z=12  h=5   Surface, Bridge",
                    "  mobile 0x0190 z=10   serial=0x00000001",
                ]

        land_z, land_flags, statics = walk.tile(Uo(), 1, 2)
        self.assertEqual((land_z, statics), (10, [(12, {"Surface", "Bridge"})]))
        self.assertFalse(walk.bare((land_z, land_flags, statics)))
        self.assertTrue(walk.bare((10, {"None"}, [])))
        self.assertFalse(walk.bare((10, {"Wet"}, [])))


class RafdoniaTest(unittest.TestCase):
    def setUp(self):
        self.tester = next(t for t in discover() if t.name == "portal_loop")

    def test_the_clients_get_the_map_files_of_the_shard(self):
        with tempfile.TemporaryDirectory() as tmp:
            maps, workdir = Path(tmp) / "maps", Path(tmp) / "run"
            maps.mkdir()
            workdir.mkdir()
            names = [f"{kind}{facet}.mul" for facet in (0, 1)
                     for kind in ("map", "staidx", "statics")]
            for folder in (None, maps):
                with self.assertRaisesRegex(ShardError, ", ".join(names)):
                    map_override(self.tester, folder, workdir)
            for name in names:
                (maps / name).touch()
            lines = map_override(self.tester, maps, workdir).read_text().splitlines()
            self.assertEqual(lines[0], f"map0.mul={(maps / 'map0.mul').resolve()}")
            self.assertEqual(len(lines), 6)

    def test_a_shard_on_the_client_data_needs_none(self):
        login = next(t for t in discover() if t.name == "login")
        self.assertIsNone(map_override(login, None, Path("/nowhere")))

    def test_the_tester_finds_portals_and_protocol_errors(self):
        module = self.tester.module
        rows = {
            8: ["Tile (8, 5):", "  item   0x0F6C z=0    h=0   serial=0x4000000C ArticleA"],
            13: ["Tile (13, 5):", "  item   0x0F6C z=0    h=0   serial=0x4000000D ArticleA"],
        }

        class Uo:
            pos = (10, 5, 0)

            def call(self, line):
                return rows.get(int(line.split()[1]), ["  land   0x0203 z=0    None"])

        self.assertEqual(module.portals(Uo()), [(8, 5), (13, 5)])
        client = "| Warning | Dropped packet ID: 1C | bad dynamic len: 2\n| Info | Unhandled joy\n"
        shard = " WARN uo_net::session: bad length\n WARN uo_world::creatures: no place to stand\n"
        self.assertEqual(len(module.protocol_errors(client, "")), 1)
        self.assertEqual(module.protocol_errors("", shard), ["WARN uo_net::session: bad length"])


class RefusalTest(unittest.TestCase):
    LOG = ("INFO uo_world::session: rejected login: too many password checks running "
           "session=SessionId(1) username=speaker\n")

    def test_the_shard_says_why_it_refused_a_login(self):
        with tempfile.TemporaryDirectory() as tmp:
            shard = TestShard(Path(tmp), [], server=["uo-server"])
            self.assertIsNone(shard.refusal("speaker"))
            shard.log.write_text(self.LOG)
            self.assertEqual(shard.refusal("speaker"), "login: too many password checks running")
            self.assertIsNone(shard.refusal("speak"))
            self.assertIsNone(shard.refusal("listener"))


class RunTest(unittest.TestCase):
    def setUp(self):
        self.options = RunOptions(server=server_or_skip(), uo_directory="", data_dir=None,
                                  client_factory=FakeClient)
        self.tmp = tempfile.TemporaryDirectory()
        self.testers = {t.name: t for t in discover()}

    def tearDown(self):
        self.tmp.cleanup()

    def run_one(self, name):
        workdir = Path(self.tmp.name) / name
        workdir.mkdir()
        return run_tester(self.testers[name], workdir, self.options)

    def test_the_sample_passes_and_is_replayed(self):
        verdict = self.run_one("sample")
        self.assertTrue(verdict.passed, verdict.line())
        self.assertTrue(verdict.replayed)
        self.assertIn("Sample One entered at (1495, 1629, 10)", verdict.notes)

    def test_the_broken_copy_fails_with_its_reason_and_is_replayed(self):
        verdict = self.run_one("sample-broken")
        self.assertFalse(verdict.passed)
        self.assertTrue(verdict.replayed)
        self.assertEqual(verdict.reasons, ["the client plays 'Sample One', not 'Somebody Else'"])


if __name__ == "__main__":
    unittest.main()
