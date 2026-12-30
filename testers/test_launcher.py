# SPDX-License-Identifier: AGPL-3.0-or-later
"""Tests for the test client launcher. Run from the repo root:

    python3 -m unittest discover -s testers -t . -p 'test_*.py' -v
"""

import tempfile
import unittest
from pathlib import Path
from unittest import mock

from testers import launcher, runner
from testers.launcher import TestClient
from testers.tester import Tester


class LauncherTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        base = Path(self.tmp.name)
        self.data = base / "uo"
        self.data.mkdir()
        self.clients = [
            TestClient(base / name, name, "pw-" + name, shard=("127.0.0.1", 2601),
                       uo_directory=str(self.data))
            for name in ("tester1", "tester2")
        ]

    def tearDown(self):
        self.tmp.cleanup()

    def test_each_client_gets_its_own_directory_account_and_files(self):
        with mock.patch.object(launcher, "godot", return_value="godot"):
            commands = []
            for client in self.clients:
                client.prepare()
                commands.append(client.command())

        for client, command in zip(self.clients, commands):
            self.assertIn("--headless", command[: command.index("--")])
            after = command[command.index("--") + 1:]
            self.assertIn("--agent", after)
            self.assertIn("--scratch-profile", after)
            self.assertEqual(after[after.index("--host") + 1], "127.0.0.1")
            self.assertEqual(after[after.index("--port") + 1], "2601")
            self.assertEqual(after[after.index("--client-data") + 1], str(self.data))
            self.assertEqual(after[after.index("--account") + 1], client.account)
            # The password never goes on the command line, only in the environment.
            self.assertNotIn("--password", command)
            self.assertFalse(any(client.password in arg for arg in command))
            env = client.environment()
            self.assertEqual(env["UO_SHARD_OWNER"], client.account)
            self.assertEqual(env["UO_SHARD_OWNER_PASSWORD"], client.password)
            self.assertEqual(Path(env["XDG_DATA_HOME"]).parent, client.workdir)
            for flag in ("--cmdfile=", "--logfile=", "--statefile=", "--worldfile="):
                arg = next(a for a in after if a.startswith(flag))
                path = Path(arg[len(flag):])
                self.assertEqual(path.parent, client.workdir, flag)
                self.assertFalse(str(path).startswith("/tmp/cuo"), flag)
            self.assertEqual(Path(client.uo.commands.cmd_file).parent, client.workdir)

        self.assertNotEqual(self.clients[0].workdir, self.clients[1].workdir)

    def test_a_window_drops_headless(self):
        client = self.clients[0]
        client.window = True
        with mock.patch.object(launcher, "godot", return_value="godot"):
            command = client.command()
        self.assertNotIn("--headless", command)

    def test_a_refused_login_ends_the_wait_with_the_reason(self):
        client = self.clients[0]
        with mock.patch.object(client, "running", return_value=True):
            with self.assertRaisesRegex(launcher.ClientError, "refused the login: too many"):
                client.wait_in_world(5, refused=lambda: "too many")

    def test_missing_client_data_is_refused(self):
        client = self.clients[0]
        client.uo_directory = str(self.data / "nowhere")
        with self.assertRaises(launcher.ClientError):
            client.prepare()

    def test_only_a_test_client_directory_is_replaced(self):
        client = self.clients[0]
        client.workdir.mkdir()
        keep = client.workdir / "keep.txt"
        keep.write_text("mine")
        with self.assertRaises(launcher.ClientError):
            client.prepare()
        self.assertTrue(keep.is_file())
        keep.unlink()
        client.prepare()  # an empty directory is taken
        (client.workdir / "cuolog").write_text("an earlier run")
        client.prepare()  # and one it made is replaced
        self.assertFalse((client.workdir / "cuolog").exists())

    def test_accounts_are_read_from_a_file(self):
        path = Path(self.tmp.name) / "accounts.txt"
        path.write_text("# test accounts\ntester1:a:b\n\ntester2:pw\n")
        self.assertEqual(launcher.read_accounts(path), [("tester1", "a:b"), ("tester2", "pw")])
        for text in ("tester1\n", "tester1:\n", ":pw\n", "..:pw\n", "a/b:pw\n", "# none\n"):
            path.write_text(text)
            with self.assertRaises(launcher.ClientError) as caught:
                launcher.read_accounts(path)
            self.assertNotIn("pw", str(caught.exception).replace(str(path), ""), text)

    def test_run_all_parallel_preserves_order_and_isolates_workdirs(self):
        import threading
        import time

        base = Path(self.tmp.name) / "runs"
        base.mkdir()
        testers = [
            Tester(folder=base, name=f"t{i}", tags=[], rfcs=[], paths=[], timeout=10.0, clients=[], shard_config="")
            for i in range(4)
        ]
        seen_dirs = []
        lock = threading.Lock()
        barrier = threading.Barrier(3, timeout=5.0)

        def fake_run(tester, workdir, _options):
            with lock:
                seen_dirs.append(workdir)
            if tester.name in ("t0", "t1", "t2"):
                barrier.wait()  # proves at least 3 workers execute concurrently
            time.sleep(0.01 * (3 - int(tester.name[1:])))
            return runner.Verdict(tester.name, passed=(tester.name != "t2"), workdir=str(workdir))

        reported = []
        opts = runner.RunOptions(server=["true"], uo_directory=str(self.data), data_dir=None)
        with mock.patch.object(runner, "run_tester", side_effect=fake_run):
            verdicts = runner.run_all(testers, base, opts, report=reported.append, jobs=3)

        self.assertEqual([v.tester for v in verdicts], ["t0", "t1", "t2", "t3"])
        self.assertEqual([v.passed for v in verdicts], [True, True, False, True])
        self.assertEqual(len(reported), 4)
        self.assertEqual(len(set(seen_dirs)), 4)
        for t in testers:
            self.assertTrue((base / t.name).is_dir())


if __name__ == "__main__":
    unittest.main()
